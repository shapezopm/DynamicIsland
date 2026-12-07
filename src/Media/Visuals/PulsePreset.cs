using System.Text.Json;
using System.Windows.Media;

namespace DynamicIsland;

sealed record PulsePreset(
    double Bpm, double Speed, double Jitter, double Variety, double Accent, double Doubles, double Drift,
    double Height, double Span, double Peak, double P, double Q, double S, double T, double Tail, double Skew,
    double Amp, double Wavelength, double WaveSpeed, double Swell, double PulseSize, double WaveSize,
    double Brightness, double Halo, double Marker, double Fade, string Tint, bool Pulse, uint Seed, string Mode,
    string Effect, string Trigger, double Reveal, double Hide, string HeartShape, string HeartLane, double HeartSize,
    double HeartSpacing, double HeartSpread, double HeartLift, double HeartFloat, double HeartTilt)
{
    const string Resource = "DynamicIsland.PulsePreset.json";
    internal static PulsePreset Active { get; } = Load();
    internal bool ShowsHearts => Effect is "hearts" or "both";
    internal bool ShowsTrace => Effect != "hearts";

    static PulsePreset Load()
    {
        using var stream = typeof(PulsePreset).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException("The built-in pulse preset is missing.");
        using var doc = JsonDocument.Parse(stream);
        return doc.RootElement.GetProperty("settings").Deserialize<PulsePreset>(new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("The built-in pulse preset is invalid.");
    }

    internal Paint CreatePaint(Color color, double scale = 1)
    {
        var ink = Shades.Frozen(new SolidColorBrush(color));
        Pen PenFor(double opacity, double width) =>
            Shades.Frozen(new Pen(Shades.Frozen(new SolidColorBrush(color) { Opacity = opacity }), width * scale)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        var played = Shades.Frozen(new Pen(ink, WaveSize * scale)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        var glow = Halo > 0 ? PenFor(Halo / 100 * .48, PulseSize + Halo / 100 * 12) : null;
        return new Paint(ink, played, PenFor(.45, 2.65), PenFor(Brightness / 100, PulseSize), glow);
    }

    internal sealed record Paint(Brush Marker, Pen Played, Pen Idle, Pen Signal, Pen? Glow)
    {
        internal Pen Stroke(double visibility)
        {
            if (visibility >= 1) return Signal;
            if (visibility <= 0) return Idle;
            var brush = new SolidColorBrush(((SolidColorBrush)Marker).Color)
            {
                Opacity = Idle.Brush.Opacity + (Signal.Brush.Opacity - Idle.Brush.Opacity) * visibility,
            };
            return new Pen(brush, Idle.Thickness + (Signal.Thickness - Idle.Thickness) * visibility)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        }
    }
}
