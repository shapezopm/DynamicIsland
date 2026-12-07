using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

public sealed class TrackShapeBar : FrameworkElement
{
    internal const int BarCount = 60;
    internal const double UnplayedOpacity = 0.51;
    const float Silence = 0.035f, TypicalLevel = 0.58f, MinimumRange = 0.04f;
    readonly float[] _profile = new float[BarCount];
    readonly GeometryGroup _shape = new();
    readonly RectangleGeometry[] _bars = new RectangleGeometry[BarCount];
    readonly RectangleGeometry _progressClip = new();
    readonly SolidColorBrush _lit = new(Colors.White), _dim = new(Colors.White) { Opacity = UnplayedOpacity };
    readonly double[] _hoverGlow = new double[BarCount], _hoverRelief = new double[BarCount];
    Brush _halo = MakeHalo(Colors.White);
    double _progress;
    bool _hoverActive;

    public TrackShapeBar()
    {
        for (int i = 0; i < _bars.Length; i++)
        {
            _bars[i] = new RectangleGeometry { RadiusX = 0.4, RadiusY = 0.4 };
            _shape.Children.Add(_bars[i]);
        }
    }

    internal void Tint(Color color)
    {
        if (color == _lit.Color) return;
        _lit.Color = _dim.Color = color;
        _halo = MakeHalo(color);
        if (_hoverActive) InvalidateVisual();
    }

    internal void SetProgress(double fraction)
    {
        double progress = double.IsFinite(fraction) ? Math.Clamp(fraction, 0, 1) : 0;
        if (progress == _progress || progress is > 0 and < 1 && Math.Abs(progress - _progress) * ActualWidth < 0.05)
            return;
        _progress = progress;
        ClipProgress();
    }

    internal void Reset()
    {
        ClearHover();
        Array.Clear(_profile);
        SetProgress(0);
        UpdateBars();
    }

    internal void SetProfile(ReadOnlySpan<float> levels)
    {
        if (levels.Length != BarCount) return;
        levels.CopyTo(_profile);
        UpdateBars();
    }

    internal static float[] ShapeLevels(ReadOnlySpan<float> levels)
    {
        var output = new float[BarCount];
        if (levels.Length != BarCount) return output;
        Span<float> audible = stackalloc float[BarCount];
        int count = 0;
        foreach (float level in levels)
            if (level > Silence) audible[count++] = level;
        if (count == 0) return output;

        audible = audible[..count];
        audible.Sort();
        float median = (audible[(count - 1) / 2] + audible[count / 2]) / 2;
        float quietRange = Math.Max(MinimumRange, median - audible[(count - 1) / 10]);
        float loudRange = Math.Max(MinimumRange, audible[(count - 1) * 9 / 10] - median);

        Span<float> contour = stackalloc float[BarCount];
        for (int i = 0; i < levels.Length; i++)
        {
            float difference = levels[i] - median;
            float relative = difference / (difference < 0 ? quietRange : loudRange);
            // A soft knee keeps loud peaks distinct while rounding off the deepest dips.
            float contrast = relative / (0.65f + Math.Abs(relative));
            contour[i] = TypicalLevel + (relative < 0 ? 0.39f : 0.36f) * contrast;
        }
        for (int i = 0; i < output.Length; i++)
        {
            float left = contour[Math.Max(0, i - 1)];
            float right = contour[Math.Min(output.Length - 1, i + 1)];
            output[i] = contour[i] * 0.76f + (left + right) * 0.12f;
        }
        return output;
    }

    internal static float[] ApproximateLevels(TrackSnapshot track)
    {
        byte[] key = Encoding.UTF8.GetBytes(string.Join('\u001f', track.Title, track.Artist, track.Album));
        var random = new Random(BinaryPrimitives.ReadInt32LittleEndian(SHA256.HashData(key)));
        var levels = new float[BarCount];
        const int section = 6;
        float from = random.NextSingle(), to = random.NextSingle();
        for (int i = 0; i < levels.Length; i++)
        {
            float position = (i % section) / (float)section;
            position = position * position * (3 - 2 * position);
            float envelope = from + (to - from) * position;
            levels[i] = 0.29f + 0.42f * envelope + 0.16f * random.NextSingle();
            if (i % section == section - 1)
            {
                from = to;
                to = random.NextSingle();
            }
        }
        return levels;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        UpdateBars();
        ClipProgress();
    }

    void UpdateBars()
    {
        var area = new Rect(RenderSize);
        for (int i = 0; i < BarCount; i++)
            _bars[i].Rect = BarBounds(area, i, BarCount, _profile[i], _hoverRelief[i]);
    }

    void ClipProgress() =>
        _progressClip.Rect = new Rect(0, 0, ActualWidth * _progress, ActualHeight);

    internal void ClearHover()
    {
        if (!_hoverActive) return;
        Array.Clear(_hoverGlow);
        Array.Clear(_hoverRelief);
        _hoverActive = false;
        UpdateBars();
        InvalidateVisual();
    }

    internal void AdvanceHover(double dt, double? pointer, TrackShapeHover effect)
    {
        double position = effect != TrackShapeHover.None && pointer is { } x && x >= 0 && x < ActualWidth
            ? x / ActualWidth * BarCount : -1;
        if (position < 0 && !_hoverActive) return;

        bool animate = SystemParameters.ClientAreaAnimation;
        bool relief = position >= 0 && effect.HasFlag(TrackShapeHover.Relief);
        int litIndex = position >= 0 && effect.HasFlag(TrackShapeHover.Glow) ? (int)position : -1;
        double rise = animate ? Math.Exp(-dt * 24) : 0;
        double fall = animate ? Math.Exp(-dt * 13) : 0;
        var area = new Rect(RenderSize);
        bool changed = false;
        _hoverActive = false;
        for (int i = 0; i < BarCount; i++)
        {
            changed |= MoveHover(ref _hoverGlow[i], i == litIndex ? 1 : 0, rise, fall);
            if (MoveHover(ref _hoverRelief[i], relief ? ReliefWeight(i + .5 - position) : 0, rise, fall))
            {
                _bars[i].Rect = BarBounds(area, i, BarCount, _profile[i], _hoverRelief[i]);
                changed = true;
            }
            _hoverActive |= _hoverGlow[i] > 0 || _hoverRelief[i] > 0;
        }
        if (changed) InvalidateVisual();
    }

    static bool MoveHover(ref double value, double target, double rise, double fall)
    {
        if (value == target) return false;
        double next = target + (value - target) * (target > value ? rise : fall);
        value = Math.Abs(next - target) < .01 ? target : next;
        return true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        DrawProgress(dc, _shape, _progressClip, _lit, _dim);
        if (!_hoverActive) return;
        for (int i = 0; i < _bars.Length; i++)
        {
            if (_hoverGlow[i] == 0) continue;
            DrawGlow(dc, _bars[i].Rect, _halo, _lit, _hoverGlow[i]);
        }
    }

    internal static Brush MakeHalo(Color color)
    {
        Color Fade(byte alpha) => Color.FromArgb((byte)(color.A * alpha / 255), color.R, color.G, color.B);
        var halo = new RadialGradientBrush();
        halo.GradientStops.Add(new GradientStop(Fade(238), 0));
        halo.GradientStops.Add(new GradientStop(Fade(124), .36));
        halo.GradientStops.Add(new GradientStop(Fade(32), .72));
        halo.GradientStops.Add(new GradientStop(Fade(0), 1));
        return Shades.Frozen(halo);
    }

    static void DrawGlow(DrawingContext dc, Rect bar, Brush halo, Brush tone, double strength)
    {
        dc.PushOpacity(strength);
        dc.DrawEllipse(halo, null, new Point(bar.X + bar.Width / 2, bar.Y + bar.Height / 2),
            Math.Max(7, bar.Width * 3.6), Math.Max(8, bar.Height * .82));
        dc.DrawRoundedRectangle(tone, null, bar, .4, .4);
        dc.Pop();
    }

    internal static void Draw(DrawingContext dc, Rect area, ReadOnlySpan<float> levels, double progress, Brush lit, Brush dim,
        Brush? halo = null, double pointer = 0, bool relief = false)
    {
        if (area.Width <= 0 || area.Height <= 0 || levels.IsEmpty) return;
        var shape = new GeometryGroup();
        for (int i = 0; i < levels.Length; i++)
            shape.Children.Add(new RectangleGeometry(BarBounds(area, i, levels.Length, levels[i],
                relief ? ReliefWeight(i + .5 - pointer * levels.Length) : 0), 0.4, 0.4));
        var clip = new RectangleGeometry(new Rect(area.X, area.Y, area.Width * progress, area.Height));
        DrawProgress(dc, Shades.Frozen(shape), Shades.Frozen(clip), lit, dim);
        if (halo is not null)
        {
            int index = Math.Clamp((int)(pointer * levels.Length), 0, levels.Length - 1);
            DrawGlow(dc, BarBounds(area, index, levels.Length, levels[index]), halo, lit, 1);
        }
    }

    static double ReliefWeight(double distance)
    {
        double amount = Math.Max(0, 1 - Math.Abs(distance) / 3.2);
        return amount * amount * (3 - 2 * amount);
    }

    static Rect BarBounds(Rect area, int index, int count, double level, double relief = 0)
    {
        double step = area.Width / count;
        double width = step * 0.57;
        double minimum = Math.Min(2, area.Height);
        double height = minimum + (Math.Min(26, area.Height) - minimum) * level;
        height = Math.Min(area.Height, height + relief * Math.Min(8, area.Height * .29));
        double x = area.X + (index + 0.5) * step;
        return new Rect(x - width / 2, area.Y + (area.Height - height) / 2, width, height);
    }

    static void DrawProgress(DrawingContext dc, Geometry shape, RectangleGeometry clip, Brush lit, Brush dim)
    {
        dc.DrawGeometry(dim, null, shape);
        dc.PushClip(clip);
        dc.DrawGeometry(lit, null, shape);
        dc.Pop();
    }
}
