using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland;

static partial class SourceApp
{
    static int _spotifyCoverCapture, _rustifyCoverProbe;
    internal sealed record RustifyArtwork(BitmapSource Image, Color[] Palette, byte[] Hash);

    internal static RustifyArtwork? ReadRustifyArtwork(TrackSnapshot track, CancellationToken token)
    {
        if (Interlocked.Exchange(ref _rustifyCoverProbe, 1) != 0) return null;
        try
        {
            var image = ReadSpotifyCover(track, token);
            if (image is null) return null;
            token.ThrowIfCancellationRequested();
            byte[] pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(pixels, image.PixelWidth * 4, 0);
            return new(image, CoverPalette.Extract(image), SHA256.HashData(pixels));
        }
        finally { Volatile.Write(ref _rustifyCoverProbe, 0); }
    }

    internal static BitmapSource? ReadSpotifyCover(TrackSnapshot track, CancellationToken token)
    {
        if (DesktopMusicService(track.SourceApp) is not ("Spotify" or "Rustify")) return null;
        foreach (var window in Windows(track.SourceApp).Where(IsWindowVisible).Take(4))
        {
            token.ThrowIfCancellationRequested();
            if (IsIconic(window)) continue;
            GetWindowThreadProcessId(window, out uint pid);
            if (!OwnsProcess(track.SourceApp, pid)) continue;
            try
            {
                if (TryReadSpotifyCover(window, track, token) is { } bitmap) return bitmap;
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException) { }
        }
        return null;
    }

    static BitmapSource? TryReadSpotifyCover(IntPtr window, TrackSnapshot track, CancellationToken token)
    {
        var root = AutomationElement.FromHandle(window);
        if (DesktopMusicService(track.SourceApp)=="Rustify")
        {
            if (RustifyFooter(root,track) is not { } footer || footer.Artwork.Current.IsOffscreen) return null;
            var box=footer.Artwork.Current.BoundingRectangle;
            if (box.IsEmpty || box.Width is <24 or >256 || Math.Abs(box.Width-box.Height)>4) return null;
            if (Interlocked.Exchange(ref _spotifyCoverCapture,1)!=0) return null;
            try
            {
                int[] before = footer.Artwork.GetRuntimeId();
                var image=CaptureSpotifyArtwork(window,box);
                token.ThrowIfCancellationRequested();
                return image != null && RustifyFooter(root, track) is { } after &&
                    !after.Artwork.Current.IsOffscreen && after.Artwork.Current.BoundingRectangle == box &&
                    before.AsSpan().SequenceEqual(after.Artwork.GetRuntimeId()) ? image : null;
            }
            finally { Volatile.Write(ref _spotifyCoverCapture,0); }
        }
        var footerNames = new OrCondition(new PropertyCondition(AutomationElement.NameProperty, "Панель «Сейчас играет»"),
            new PropertyCondition(AutomationElement.NameProperty, "Now Playing Bar", PropertyConditionFlags.IgnoreCase));
        var coverButton = new PropertyCondition(AutomationElement.ClassNameProperty, "main-nowPlayingWidget-coverArtContainer");
        foreach (AutomationElement footer in root.FindAll(TreeScope.Descendants, footerNames))
        {
            token.ThrowIfCancellationRequested();
            var playing = MatchingPlayerRegion(footer, track, "Spotify");
            var cover = playing?.FindFirst(TreeScope.Descendants, coverButton);
            if (cover is null || cover.Current.IsOffscreen) continue;
            Rect bounds = cover.Current.BoundingRectangle;
            if (bounds.IsEmpty || bounds.Width is < 24 or > 192 || Math.Abs(bounds.Width - bounds.Height) > 4) continue;
            if (Interlocked.Exchange(ref _spotifyCoverCapture, 1) != 0) return null;
            BitmapSource? bitmap;
            try { bitmap = CaptureSpotifyArtwork(window, bounds); }
            finally { Volatile.Write(ref _spotifyCoverCapture, 0); }
            if (bitmap is not null && MatchingPlayerRegion(footer, track, "Spotify") is not null) return bitmap;
        }
        return null;
    }

    static BitmapSource? CaptureSpotifyArtwork(IntPtr window, Rect screenBounds, int inset = 2)
    {
        if (!GetWindowRect(window, out var rect)) return null;
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0 || (long)width * height > 16_000_000) return null;
        var crop = new Int32Rect((int)Math.Round(screenBounds.X - rect.Left) + inset, (int)Math.Round(screenBounds.Y - rect.Top) + inset,
            (int)Math.Round(screenBounds.Width) - 2*inset, (int)Math.Round(screenBounds.Height) - 2*inset);
        if (crop.X < 0 || crop.Y < 0 || crop.X + crop.Width > width || crop.Y + crop.Height > height) return null;

        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return null;
        IntPtr dc = IntPtr.Zero, bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            dc = CreateCompatibleDC(screen);
            bitmap = CreateCompatibleBitmap(screen, width, height);
            if (dc == IntPtr.Zero || bitmap == IntPtr.Zero) return null;
            previous = SelectObject(dc, bitmap);
            // Ask Spotify to draw its own window, so occluding apps and the desktop cannot enter the crop.
            if (previous == IntPtr.Zero || previous == new IntPtr(-1) || !PrintWindow(window, dc, 2)) return null;
            SelectObject(dc, previous);
            previous = IntPtr.Zero;
            var frame = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, crop, BitmapSizeOptions.FromEmptyOptions());
            var image = new FormatConvertedBitmap(frame, PixelFormats.Bgr32, null, 0);
            int stride = image.PixelWidth * 4;
            byte[] pixels = new byte[stride * image.PixelHeight];
            image.CopyPixels(pixels, stride, 0);
            int min = 255, max = 0;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int light = (pixels[i] + pixels[i + 1] + pixels[i + 2]) / 3;
                min = Math.Min(min, light);
                max = Math.Max(max, light);
            }
            if (max - min < 18) return null;
            var result = BitmapSource.Create(image.PixelWidth, image.PixelHeight, 96, 96, PixelFormats.Bgr32, null, pixels, stride);
            result.Freeze();
            return result;
        }
        finally
        {
            if (previous != IntPtr.Zero && previous != new IntPtr(-1)) SelectObject(dc, previous);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (dc != IntPtr.Zero) DeleteDC(dc);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ArtworkWindowRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out ArtworkWindowRect rect);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
}
