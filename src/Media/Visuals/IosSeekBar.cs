using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DynamicIsland;

// Pure WPF visual for the player's existing SeekArea. Mouse capture and the
// playback clock stay owned by the player. The capsule uses the same design
// and lift transition as the karaoke iOS option.
public sealed class IosSeekBar : Grid
{
    const double ThumbWidth = 31;
    static readonly Brush Remaining = Shades.White(.18);
    readonly TranslateTransform _shift = new();
    readonly KaraokeIosThumb _thumb;
    readonly Spring _hoverX = new(0, 420, 37), _hoverStrength = new(0, 300, 30);
    Geometry? _magnifiedBand;
    Brush _played = Brushes.White;
    Color _color = Colors.White;
    double _fraction;

    public IosSeekBar()
    {
        IsHitTestVisible = false;
        UseLayoutRounding = false;
        SnapsToDevicePixels = false;
        _thumb = new KaraokeIosThumb
        {
            Width = ThumbWidth, Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = _shift
        };
        Children.Add(_thumb);
        SizeChanged += (_, _) => { _magnifiedBand = null; PlaceThumb(); };
    }

    internal static double Inset(double width) => Math.Min(width * .5, KaraokeIosThumb.RestWidth * .5);
    internal double ThumbCenter => Inset(ActualWidth) + Math.Max(0, ActualWidth - 2 * Inset(ActualWidth)) * _fraction;
    internal double Lift => _thumb.Grab;
    internal Color Accent => _color;

    internal void Tint(Color color)
    {
        if (_color == color) return;
        _color = color;
        _played = Shades.Frozen(new SolidColorBrush(color));
        InvalidateVisual();
    }

    internal void SetGrabbed(bool grabbed, bool animate = true)
    {
        if (grabbed) ClearMagnifier();
        else _thumb.Stretch(0);
        _thumb.SetGrabbed(grabbed, animate);
    }

    internal void SetPosition(double fraction, double stretch)
    {
        _thumb.Stretch(stretch);
        fraction = Math.Clamp(fraction, 0, 1);
        if (_fraction == fraction) return;
        _fraction = fraction;
        PlaceThumb();
    }

    internal double MagnifierLevel => _hoverStrength.Value;

    internal bool AdvanceMagnifier(double dt, double? pointer, bool animate)
    {
        if (Lift > 0) pointer = null;
        double was = _hoverStrength.Value, oldX = _hoverX.Value;
        if (pointer is { } x)
        {
            _hoverX.Target = Math.Clamp(x, 0, ActualWidth);
            if (was <= .005 || !animate) _hoverX.Snap(_hoverX.Target);
        }
        else _hoverX.Target = _hoverX.Value;

        _hoverStrength.Target = pointer.HasValue ? 1 : 0;
        if (!animate) _hoverStrength.Snap(_hoverStrength.Target);
        bool moving = _hoverX.Advance(dt) | _hoverStrength.Advance(dt);
        if (was != _hoverStrength.Value || (_hoverStrength.Value > .005 && oldX != _hoverX.Value))
        {
            _magnifiedBand = null;
            InvalidateVisual();
        }
        return moving;
    }

    internal void ClearMagnifier()
    {
        if (_hoverStrength.Value == 0 && _hoverStrength.Target == 0) return;
        _hoverStrength.Snap(0);
        _hoverX.Snap(_hoverX.Value);
        _magnifiedBand = null;
        InvalidateVisual();
    }

    Geometry MakeMagnifiedBand(double width, double middle, double radius)
    {
        // Use the same falloff and enlargement as the existing «Лупа».
        // Round both edges as on the ordinary iOS track.
        double Edge(double x) => radius + Math.Max(0, _hoverStrength.Value) * LineBar.MagnifierRise(x - _hoverX.Value) * .5;
        double left = Math.Min(width * .5, Edge(0)), right = width - Math.Min(width * .5, Edge(width));
        double r = width - right;
        var shape = new StreamGeometry();
        using (var outline = shape.Open())
        {
            outline.BeginFigure(new(left, middle - left), true, true);
            for (double x = left + 4; x < right; x += 4)
                outline.LineTo(new(x, middle - Edge(x)), true, false);
            outline.LineTo(new(right, middle - r), true, false);
            outline.ArcTo(new(right, middle + r), new(r, r), 0, false, SweepDirection.Clockwise, true, false);
            for (double x = right - 4; x > left; x -= 4)
                outline.LineTo(new(x, middle + Edge(x)), true, false);
            outline.LineTo(new(left, middle + left), true, false);
            outline.ArcTo(new(left, middle - left), new(left, left), 0, false, SweepDirection.Clockwise, true, false);
        }
        shape.Freeze();
        return shape;
    }

    void PlaceThumb()
    {
        _shift.X = ThumbCenter - ThumbWidth * .5;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        double radius = KaraokeIosThumb.RailHeight * .5;
        double y = ActualHeight * .5 - radius;
        if (_hoverStrength.Value > .005)
        {
            Geometry band = _magnifiedBand ??= MakeMagnifiedBand(ActualWidth, ActualHeight * .5, radius);
            dc.DrawGeometry(Remaining, null, band);
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, ThumbCenter, ActualHeight)));
            dc.DrawGeometry(_played, null, band);
            dc.Pop();
            return;
        }
        dc.DrawRoundedRectangle(Remaining, null, new Rect(0, y, ActualWidth, radius * 2), radius, radius);
        dc.DrawRoundedRectangle(_played, null, new Rect(0, y, ThumbCenter, radius * 2), radius, radius);
    }
}
