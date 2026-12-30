using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland;

public sealed class Segments : FrameworkElement
{
    const double FontSize = 12;
    const double CellPadding = 7, KnobInset = 2;
    const double TrackRadius = 9, KnobRadius = 7;
    const double RestingText = 0.6;
    const double StretchSpeed = 9, StretchWider = 0.18, StretchFlatter = 0.08;

    readonly Spring _at = new(0, 520, 30);
    readonly Spring _selection = new(1, 520, 36);
    readonly Spring _hoverAt = new(0, 620, 42), _hoverOpacity = new(0, 540, 43);
    readonly Shades _accentShades = new();
    readonly FrameLoop _loop;
    string[] _labels = [];
    CultureInfo? _labelCulture;
    FlowDirection _labelDirection=FlowDirection.LeftToRight;
    internal void SetLabelCulture(WelcomeLanguages.Entry locale)
    {
        if(_labelCulture?.Name.Equals(locale.Tag,StringComparison.OrdinalIgnoreCase)==true)return;
        _labelCulture=IslandLocale.Culture(locale.Tag);
        _labelDirection=locale.Rtl?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        InvalidateMeasure();InvalidateVisual();
    }
    int _picked;

    public Segments()
    {
        _loop = new FrameLoop(Advance);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) return;
            _loop.Stop();
            _at.Snap(_at.Target);
            _selection.Snap(_selection.Target);
            _hoverOpacity.Snap(0);
        };
    }

    public Color? SelectionColor { get; set; }
    public double Radius { get; set; } = TrackRadius;
    public double SelectionRadius { get; set; } = KnobRadius;
    public double TrackOpacity { get; set; } = 0.1;
    public double SelectionOpacity { get; set; } = 0.2;
    public bool ShowLabels { get; set; } = true;
    internal Func<bool> AllowMotion { get; set; } = static () => SystemParameters.ClientAreaAnimation;

    public string Labels
    {
        get => string.Join('|', _labels);
        set
        {
            _labels = value.Split('|');
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public void Set(int picked, bool animate)
    {
        _picked = picked;
        double position = picked >= 0 ? picked : _at.Target;
        double opacity = picked >= 0 ? 1 : 0;
        if (animate && AllowMotion())
        {
            if (_at.Target == position && _selection.Target == opacity) return;
            _at.Target = position;
            _selection.Target = opacity;
            _loop.Start();
        }
        else
        {
            _loop.Stop();
            _hoverAt.Snap(_hoverAt.Target);
            _hoverOpacity.Snap(_hoverOpacity.Target);
            _at.Snap(position);
            _selection.Snap(opacity);
            InvalidateVisual();
        }
    }

    // The pointer's soft highlight and the selected pill have separate springs.
    internal void SetHover(int index)
    {
        bool on = IsVisible && index >= 0 && index < _labels.Length;
        double position = on ? index : _hoverAt.Target;
        double opacity = on ? 1 : 0;
        bool animate = IsVisible && !Settings.GameMode && AllowMotion();
        if (!animate)
        {
            _hoverAt.Snap(position);
            _hoverOpacity.Snap(opacity);
            InvalidateVisual();
            return;
        }
        // On entry, light up under the pointer. Within the track, travel from the last cell.
        if (on && _hoverOpacity.Target == 0 && _hoverOpacity.Value < .025) _hoverAt.Snap(position);
        if (_hoverAt.Target == position && _hoverOpacity.Target == opacity) return;
        _hoverAt.Target = position;
        _hoverOpacity.Target = opacity;
        _loop.Start();
    }

    public int PickUnderPointer()
    {
        Point pointer = Mouse.GetPosition(this);
        bool inside = pointer.X >= 0 && pointer.X < ActualWidth && pointer.Y >= 0 && pointer.Y < ActualHeight;
        if (!inside) return (_picked + 1) % _labels.Length;
        return Math.Clamp((int)((pointer.X - KnobInset) / CellWidth(ActualWidth)), 0, _labels.Length - 1);
    }

    protected override Size MeasureOverride(Size available)
    {
        double widest = _labels.Length == 0 ? 0 : _labels.Max(label => Format(label, Brushes.White).Width);
        double width = Math.Ceiling(widest + CellPadding * 2) * _labels.Length + KnobInset * 2;
        return new Size(Math.Min(width, available.Width), 0);
    }

    double CellWidth(double width) => (width - KnobInset * 2) / Math.Max(_labels.Length, 1);

    bool Advance(double dt)
    {
        bool moving = _at.Advance(dt);
        moving |= _selection.Advance(dt);
        moving |= _hoverAt.Advance(dt) | _hoverOpacity.Advance(dt);
        InvalidateVisual();
        return moving;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0 || _labels.Length == 0) return;

        double cell = CellWidth(w), stretch = Math.Min(1, Math.Abs(_at.Velocity) / StretchSpeed);
        double knobWidth = cell * (1 + StretchWider * stretch), knobHeight = (h - KnobInset * 2) * (1 - StretchFlatter * stretch);
        double cx = KnobInset + cell * (_at.Value + 0.5);

        double selected = Math.Clamp(_selection.Value, 0, 1);
        dc.DrawRoundedRectangle(Shades.White(TrackOpacity), null, new Rect(0, 0, w, h), Radius, Radius);
        double hover = Math.Clamp(_hoverOpacity.Value, 0, 1);
        if (hover > 0 && h > KnobInset * 2 && cell > 2)
        {
            double at = Math.Clamp(_hoverAt.Value, 0, _labels.Length - 1);
            dc.DrawRoundedRectangle(Shades.White(.12 * hover), null,
                new Rect(KnobInset + cell * at + 1, KnobInset, cell - 2, h - KnobInset * 2), SelectionRadius, SelectionRadius);
        }

        if (selected > 0)
        {
            double opacity = SelectionOpacity * selected;
            Brush knob = SelectionColor is { } tint ? _accentShades.Of(tint, opacity) : Shades.White(opacity);
            dc.DrawRoundedRectangle(knob, null,
                new Rect(cx - knobWidth / 2, (h - knobHeight) / 2, knobWidth, knobHeight), SelectionRadius, SelectionRadius);
        }

        if (!ShowLabels || cell<=2) return;
        for (int i = 0; i < _labels.Length; i++)
        {
            double near = (1 - Math.Clamp(Math.Abs(_at.Value - i), 0, 1)) * selected;
            double opacity = RestingText + (1 - RestingText) * near;
            Brush fill = i == _picked && SelectionColor is { } accent
                ? _accentShades.Of(accent, opacity) : Shades.White(opacity);
            FormattedText label = Format(_labels[i], fill);
            label.MaxTextWidth=Math.Max(1,cell-4);
            label.MaxLineCount=1;
            label.Trimming=TextTrimming.CharacterEllipsis;
            double center=KnobInset+cell*(i+0.5);
            // WPF right-aligns an RTL line within MaxTextWidth. Account for the unused
            // line width while keeping the cell's physical order and hit target unchanged.
            double start=_labelDirection==FlowDirection.RightToLeft
                ? center-label.MaxTextWidth+label.Width/2 : center-label.Width/2;
            dc.PushClip(new RectangleGeometry(new Rect(KnobInset+cell*i,0,cell,h)));
            dc.DrawText(label,new Point(start,(h-label.Height)/2));
            dc.Pop();
        }
    }

    FormattedText Format(string text, Brush fill) => new(text, _labelCulture??CultureInfo.CurrentUICulture, _labelDirection,
        new Typeface((FontFamily)GetValue(TextElement.FontFamilyProperty), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal),
        FontSize, fill, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
