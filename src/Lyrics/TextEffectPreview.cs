using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace DynamicIsland;

sealed class TextEffectPreview : FrameworkElement
{
    static readonly string[] Lines = ["Свет живёт", "внутри меня"];
    const double FontSize = 10.5, LineHeight = 13, LineSeconds = 1.2, HoldSeconds = 0.35;
    const int Strength = 2;

    readonly FrameLoop _loop;
    FormattedText[][]? _letters;
    double[][]? _shades;
    double[]? _widths;
    double _dpi, _time;
    Color _accent;
    bool _showPreview;

    public TextEffectPreview()
    {
        _loop = new FrameLoop(Advance);
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => UpdateAnimation();
    }

    public LyricFx Kind { get; set; }

    internal void SetRunning(bool running)
    {
        _showPreview = running && Kind != LyricFx.Off;
        UpdateAnimation();
    }

    void UpdateAnimation()
    {
        if (_showPreview && IsVisible && SystemParameters.ClientAreaAnimation)
            _loop.Start();
        else
        {
            _loop.Stop();
            _time = 0;
        }
        InvalidateVisual();
    }

    bool Advance(double dt)
    {
        _time = (_time + dt) % (Lines.Length * LineSeconds + HoldSeconds);
        InvalidateVisual();
        return true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        Brush plain = Kind == LyricFx.Off ? (Brush)FindResource("Dim") : Brushes.White;
        if (_letters is null || _dpi != dpi)
        {
            var face = new Typeface((FontFamily)GetValue(TextElement.FontFamilyProperty),
                FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            _letters = Lines.Select(line => line.Select(letter => new FormattedText(letter.ToString(),
                CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, FontSize, plain, dpi)).ToArray()).ToArray();
            _widths = _letters.Select(line => line.Sum(letter => letter.WidthIncludingTrailingWhitespace)).ToArray();
            _shades = _letters.Select(line => new double[line.Length]).ToArray();
            _dpi = dpi;
        }

        Color accent = LyricFxPaint.Accent(this);
        if (Kind == LyricFx.Shimmer && Math.Min(accent.R, Math.Min(accent.G, accent.B)) > 195
            && TryFindResource("Indigo") is SolidColorBrush previewTint)
            accent = previewTint.Color;

        bool staticShimmer = _showPreview && Kind == LyricFx.Shimmer && !SystemParameters.ClientAreaAnimation;
        double sweep = staticShimmer ? 0.62 : _time / LineSeconds;
        bool accentChanged = accent != _accent;
        _accent = accent;
        for (int line = 0; line < _letters.Length; line++)
        {
            double top = (h - Lines.Length * LineHeight) / 2 + line * LineHeight;
            double front = sweep - line;
            bool active = (_loop.Running || staticShimmer) && front >= 0 && (front < 1 || Kind == LyricFx.Shimmer);
            FormattedText[] letters = _letters[line];
            double[] shades = _shades![line];
            double left = (w - _widths![line]) / 2;
            for (int i = 0; i < letters.Length; i++)
            {
                LyricFxFrame frame = LyricFxPlan.Sample(Kind, Strength, _time,
                    LyricFxPlan.Letter(front, (i + 0.5) / letters.Length, letters.Length, 1, i), active);
                Point at = new(left + frame.X, top + frame.Y);
                FormattedText letter = letters[i];
                double shade = Math.Max(frame.Shade, frame.Glow * 0.65);
                if (shade != shades[i] || shade > 0 && accentChanged)
                {
                    letter.SetForegroundBrush(shade > 0 ? LyricFxPaint.LetterBrush(accent, shade) : plain);
                    shades[i] = shade;
                }
                dc.DrawText(letter, at);
                left += letter.WidthIncludingTrailingWhitespace;
            }
        }
    }
}
