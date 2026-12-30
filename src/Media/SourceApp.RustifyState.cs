using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland;

static partial class SourceApp
{
    // Rustify's current footer always calls the heart "Like". Prefer an explicit native state
    // when available. Otherwise recognize both known glyphs positively; missing pink is NOT false.
    static bool? ReadRustifyState(IntPtr window, AutomationElement heart, string action, CancellationToken token)
    {
        if (heart.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle))
            return ((TogglePattern)toggle).Current.ToggleState switch
            { ToggleState.On => true, ToggleState.Off => false, _ => null };
        if (action is "unlike" or "remove from liked songs") return true;
        if (action == "add to liked songs") return false;
        token.ThrowIfCancellationRequested();
        if (action != "like" || IsIconic(window) || heart.Current.IsOffscreen) return null;
        var box = heart.Current.BoundingRectangle;
        if (box.IsEmpty || box.Width is < 16 or > 160 || box.Height is < 16 or > 160 ||
            Math.Abs(box.Width-box.Height) > box.Height*.2) return null;
        if (Interlocked.CompareExchange(ref _spotifyCoverCapture, 1, 0) != 0) return null;
        try
        {
            // Print only the owning player window, not the desktop. Retain no frames or filenames.
            var pixels = CaptureSpotifyArtwork(window, box, inset: 0);
            if (pixels is null || heart.Current.BoundingRectangle != box) return null;
            return ClassifyRustifyHeart(pixels);
        }
        finally { Volatile.Write(ref _spotifyCoverCapture, 0); }
    }

    internal static bool SameRustifyObservation(int[] beforeId, int[] afterId, string beforeAction, string afterAction) =>
        beforeId.Length > 0 && beforeId.SequenceEqual(afterId) && beforeAction == afterAction;

    static bool RustifyToggleStillMatches(AutomationElement heart, bool? liked)
    {
        if (!heart.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle)) return true;
        return ((TogglePattern)toggle).Current.ToggleState switch
        { ToggleState.On => liked == true, ToggleState.Off => liked == false, _ => liked is null };
    }

    internal static bool CanActOnDesktopLike(string service, bool? state) => service is not ("Rustify" or "ARSound") || state.HasValue;

    internal static bool ConfirmRustifyTransition(ref DesktopLike? previous, DesktopLike? observed,
        IntPtr window, bool desired)
    {
        if (observed is not { Service: "Rustify" } || observed.Window != window || observed.Liked != desired)
        { previous=null; return false; }
        bool stable=previous?.Liked == desired && previous.Window == observed.Window && previous.ButtonId.SequenceEqual(observed.ButtonId);
        previous=observed;
        return stable;
    }

    internal static bool? ClassifyRustifyHeart(BitmapSource image)
    {
        int w = image.PixelWidth, h = image.PixelHeight;
        if (w is < 16 or > 160 || h is < 16 or > 160 || Math.Abs(w-h) > h*.2) return null;
        var b = image.Format == PixelFormats.Bgr32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0);
        var bytes = new byte[w*h*4];
        b.CopyPixels(bytes, w*4, 0);
        int pink=0, neutral=0, outside=0, middle=0, tip=0, xMin=w, xMax=-1, yMin=h, yMax=-1;
        for (int y=0;y<h;y++)
        for (int x=0;x<w;x++)
        {
            int i=(y*w+x)*4, blue=bytes[i], g=bytes[i+1], r=bytes[i+2];
            // Anchors measured from Rustify's filled pink and muted gray-lilac glyphs, not its hover background.
            bool on = Math.Abs(r-255)<=32 && Math.Abs(g-131)<=30 && Math.Abs(blue-172)<=30 && r-g>=62;
            bool off = Math.Abs(r-185)<=28 && Math.Abs(g-183)<=28 && Math.Abs(blue-203)<=26 &&
                Math.Abs(r-g)<=12 && blue-g is >= 6 and <= 37;
            if (!on && !off) continue;
            if (x < w*.20 || x > w*.80 || y < h*.20 || y > h*.80) { outside++; continue; }
            if (on) pink++; else neutral++;
            xMin=Math.Min(xMin,x); xMax=Math.Max(xMax,x);
            yMin=Math.Min(yMin,y); yMax=Math.Max(yMax,y);
            if (y >= h*.40 && y <= h*.53) middle++;
            if (y >= h*.62 && y <= h*.72) tip++;
        }
        int count=pink+neutral;
        if (count < w*h*.055 || count > w*h*.23 || outside > count*.06 ||
            xMin < w*.20 || xMin > w*.38 || xMax < w*.61 || xMax > w*.80 ||
            yMin < h*.20 || yMin > h*.40 || yMax < h*.61 || yMax > h*.78 ||
            middle < count*.22 || tip == 0 || tip > middle*.55) return null;
        return pink >= count*.95 ? true : neutral >= count*.95 ? false : null;
    }
}
