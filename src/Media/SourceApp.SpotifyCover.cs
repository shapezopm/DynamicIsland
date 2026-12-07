using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland;

static partial class SourceApp
{
    static int _spotifyCoverCapture;

    internal static BitmapSource? ReadSpotifyCover(TrackSnapshot track, CancellationToken token)
    {
        if (DesktopMusicService(track.SourceApp) != "Spotify") return null;
        foreach (var window in Windows(track.SourceApp).Where(IsWindowVisible).Take(4))
        {
            token.ThrowIfCancellationRequested();
            if (IsIconic(window)) continue;
            GetWindowThreadProcessId(window, out uint pid);
            if (!OwnsProcess(track.SourceApp, pid)) continue;
            if (TryReadSpotifyCover(window, track, token) is { } bitmap) return bitmap;
        }
        return null;
    }

    static BitmapSource? TryReadSpotifyCover(IntPtr window, TrackSnapshot track, CancellationToken token)
    {
        var root = AutomationElement.FromHandle(window);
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

    static BitmapSource? CaptureSpotifyArtwork(IntPtr window, Rect screenBounds)
    {
        if (!GetWindowRect(window, out var rect)) return null;
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0 || (long)width * height > 16_000_000) return null;
        var crop = new Int32Rect((int)Math.Round(screenBounds.X - rect.Left) + 2, (int)Math.Round(screenBounds.Y - rect.Top) + 2,
            (int)Math.Round(screenBounds.Width) - 4, (int)Math.Round(screenBounds.Height) - 4);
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
