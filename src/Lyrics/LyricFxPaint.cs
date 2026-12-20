using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

// Кисти живого текста. Цвет перелива — тот же, что у полосы трека: свой выбор или цвет из обложки.
// Значение задаёт MainWindow.SyncSeekAccent; пока оно не задано, берётся ресурс «Indigo».
static class LyricFxPaint
{
    public static Color? Outline { get; set; }

    public static Color Accent(FrameworkElement owner) =>
        Outline ?? (owner.TryFindResource("Indigo") is SolidColorBrush brush ? brush.Color : Colors.LightSteelBlue);

    public static Color ReadablePlayerAccent(Color accent)
    {
        // Keep the tint legible on the player's dark backdrop, even with a dark album accent.
        const float minimumLuminance = 0.36f;
        float luminance = 0.2126f * accent.ScR + 0.7152f * accent.ScG + 0.0722f * accent.ScB;
        if (luminance >= minimumLuminance) return accent;
        float mix = (minimumLuminance - luminance) / (1 - luminance);
        return Color.FromScRgb(1, accent.ScR + (1 - accent.ScR) * mix,
            accent.ScG + (1 - accent.ScG) * mix, accent.ScB + (1 - accent.ScB) * mix);
    }

    public static Color LetterColor(Color accent, double shade) =>
        shade <= 0 ? Colors.White : Lerp(Colors.White, accent, shade);

    public static Brush LetterBrush(Color accent, double shade) =>
        shade <= 0 ? Brushes.White : new SolidColorBrush(LetterColor(accent, shade));

    static Color Lerp(Color from, Color to, double t) => Color.FromRgb(
        (byte)(from.R + (to.R - from.R) * t),
        (byte)(from.G + (to.G - from.G) * t),
        (byte)(from.B + (to.B - from.B) * t));
}
