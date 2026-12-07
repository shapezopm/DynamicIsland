using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

// «Пульс» прокручивает кардиограмму справа налево по непройденной части.
public sealed class WaveBar : FrameworkElement
{
    // Размеры сняты с видео (45 fps) и пересчитаны на бар 260 px: длина волны ≈ 1/8 бара.
    const double WavelengthPx = 32;
    const double FullAmplitudePx = 4;
    const double StrokePx = 3.0;
    const double KnobWidth = 3, KnobHeight = 14, KnobCorner = 1.5, KnobGap = 2;
    internal const double PhaseSpeed = 4.5;
    internal const double RippleSpeed = 5.5;
    const double RippleHeight = 5, RippleRadius = 83, RippleWavelength = 59, RippleFalloff = 1.25, RippleFollowRate = 19;
    const double LiftRate = 4.0, FollowRate = 18.0;
    const double SampleStep = 2;
    const double UnplayedOpacity = 0.45;
    Color _tint = Colors.White;
    Pen _litPen = null!, _dimPen = null!, _rippleGlow = null!;
    Brush _knob = Brushes.White;
    PulsePreset.Paint? _heartPaint;
    static readonly Lazy<PulsePreset.Paint> SignalPaint = new(() => PulsePreset.Active.CreatePaint(Color.FromRgb(222, 222, 222)));

    public WaveBar() => Retint();

    // Цвет полосы: пройденная часть, маркер и (приглушённо) непройденная линия.
    public Color Tint
    {
        get => _tint;
        set
        {
            if (value == _tint) return;
            _tint = value;
            _heartPaint = null;
            Retint();
            InvalidateVisual();
        }
    }

    void Retint()
    {
        Brush lit = Shades.Frozen(new SolidColorBrush(_tint));
        Brush dim = Shades.Frozen(new SolidColorBrush(Color.FromArgb((byte)(255 * UnplayedOpacity), _tint.R, _tint.G, _tint.B)));
        _litPen = Shades.Frozen(new Pen(lit, StrokePx) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _dimPen = Shades.Frozen(new Pen(dim, StrokePx) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _rippleGlow = RipplePen(lit, StrokePx + 4.76, .07);
        _knob = lit;
    }

    static Pen RipplePen(Brush ink, double width, double opacity)
    {
        Brush brush = ink.Clone();
        brush.Opacity = opacity;
        return Shades.Frozen(new Pen(Shades.Frozen(brush), width)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
    }

    double _fill, _thickness = 10, _phase, _lift, _pointerShown, _pulseVisibility;
    double _pulseFadeFrom, _pulseFadeElapsed;
    double _rippleAmount, _rippleX, _ripplePhase;
    bool _rippleFullWidth;
    PulseTrace? _pulseTrace;
    double _energy = 1;
    bool _waveWasMoving, _usingPulse, _pulseTarget;

    // 0 — ровная линия (пауза), 1 — полная волна (играет). Меняется плавно извне.
    public double Energy
    {
        get => _energy;
        set => _energy = Math.Clamp(value, 0, 1);
    }

    public double Fill
    {
        get => _fill;
        set
        {
            if (value == _fill) return;
            _fill = value;
            InvalidateVisual();
        }
    }

    public double Thickness
    {
        get => _thickness;
        set
        {
            if (value == _thickness) return;
            _thickness = value;
            InvalidateVisual();
        }
    }

    internal void Advance(double dt, double? pointer, bool swell, bool pulse, bool ripples = false,
        bool always = false, bool playing = true)
    {
        var preset = PulsePreset.Active;
        bool usePulse = pulse && preset.Pulse;
        bool modeChanged = usePulse != _usingPulse;
        _usingPulse = usePulse;
        // Фаза замедляется вместе с амплитудой: при паузе волна гаснет на месте, а не «уезжает».
        _phase = (_phase + dt * (usePulse ? preset.WaveSpeed : PhaseSpeed) * _energy) % Math.Tau;
        bool firstHover = _lift == 0;
        double liftTarget = swell && pointer.HasValue ? 1 : 0;
        bool animate = SystemParameters.ClientAreaAnimation;
        double previousLift = _lift, previousPointer = _pointerShown;
        _lift = animate ? Approach(_lift, liftTarget, dt * LiftRate) : liftTarget;
        if (pointer is double x && _lift > 0)
            _pointerShown = Follow(_pointerShown, x, dt, firstHover || !animate);
        bool pulseChanged = AdvancePulse(dt, pointer, usePulse, animate, always, playing);
        bool ripplesChanged = AdvanceRipples(dt, pointer, ripples && !usePulse, animate, always, playing);
        bool moving = Amplitude > 0;
        bool changed = modeChanged || pulseChanged || ripplesChanged || _lift != previousLift || _pointerShown != previousPointer;
        if (moving || _waveWasMoving || changed) InvalidateVisual();
        _waveWasMoving = moving;
    }

    bool AdvanceRipples(double dt, double? pointer, bool enabled, bool animate, bool always, bool playing)
    {
        double old = _rippleAmount, oldX = _rippleX;
        bool oldFullWidth = _rippleFullWidth;
        if (enabled) _rippleFullWidth = always;
        double start = _fill + KnobWidth / 2 + KnobGap;
        double width = ActualWidth - start;
        bool hover = pointer is double x && x >= start && x <= ActualWidth;
        double target = enabled && playing && width >= 6 && (hover || always) ? 1 : 0;
        _rippleAmount = enabled && animate ? Approach(old, target, dt * (target > 0 ? 5 : 4)) : target;
        if (target > 0 && !always && pointer is double position)
            _rippleX = Follow(_rippleX, position, dt, old == 0 || oldFullWidth || !animate, RippleFollowRate);
        bool moving = playing && animate && _rippleAmount > 0 && dt > 0;
        if (moving) _ripplePhase = (_ripplePhase + dt * RippleSpeed) % Math.Tau;
        return old != _rippleAmount || oldX != _rippleX || oldFullWidth != _rippleFullWidth || moving;
    }

    bool AdvancePulse(double dt, double? pointer, bool pulse, bool animate, bool always, bool playing)
    {
        double oldVisibility = _pulseVisibility;
        var preset = PulsePreset.Active;
        double restStart = _fill + preset.Marker / 2 + KnobGap;
        bool active = pulse && playing && ActualWidth - restStart >= 6 &&
            (always || pointer is double x && x >= (preset.Trigger == "unplayed" ? restStart : 0) && x <= ActualWidth);
        if (active != _pulseTarget)
        {
            _pulseTarget = active;
            _pulseFadeFrom = oldVisibility;
            _pulseFadeElapsed = 0;
        }
        double duration = (active ? preset.Reveal : preset.Hide) / 1000;
        double target = active ? 1 : 0;
        if (pulse && animate && duration > 0 && _pulseFadeFrom != target)
        {
            _pulseFadeElapsed = Math.Min(duration, _pulseFadeElapsed + dt);
            double progress = _pulseFadeElapsed / duration;
            double eased = progress * progress * (3 - 2 * progress);
            _pulseVisibility = _pulseFadeFrom + (target - _pulseFadeFrom) * eased;
        }
        else _pulseVisibility = target;
        bool moving = playing && _pulseVisibility > 0 && animate && dt > 0;
        if (_pulseVisibility > 0)
        {
            _pulseTrace ??= new PulseTrace();
            if (moving) _pulseTrace.Advance(dt);
        }
        return oldVisibility != _pulseVisibility || moving;
    }

    static double Follow(double from, double to, double dt, bool snap, double rate = FollowRate) =>
        snap || Math.Abs(to - from) < .02 ? to : from + (to - from) * Math.Min(1, dt * rate);

    static double Approach(double value, double target, double step) =>
        value < target ? Math.Min(target, value + step) : Math.Max(target, value - step);

    // 0..1: множитель амплитуды к концу трека (ставит MainWindow.Seek.cs каждый кадр). Меняет только волну.
    public double Taper { get; set; } = 1;

    double Amplitude => (_usingPulse ? PulsePreset.Active.Amp : FullAmplitudePx) * _energy * Taper;

    internal static Geometry WaveShape(double from, double to, double middle, double amplitude, double phase,
        double pointer, double lift, double scale = 1, double wavelength = WavelengthPx, double swell = 1.4)
    {
        double angle = Math.Tau / (wavelength * scale);
        double spread = 24 * scale;
        double Y(double x)
        {
            double distance = (x - pointer) / spread;
            double boost = lift == 0 ? 0 : swell * lift * Math.Exp(-0.5 * distance * distance);
            return middle + amplitude * (1 + boost) * Math.Sin(x * angle + phase);
        }

        var shape = new StreamGeometry();
        using (StreamGeometryContext outline = shape.Open())
        {
            outline.BeginFigure(new Point(from, Y(from)), false, false);
            for (double x = from + SampleStep * scale; x < to; x += SampleStep * scale)
                outline.LineTo(new Point(x, Y(x)), true, false);
            outline.LineTo(new Point(to, Y(to)), true, false);
        }
        shape.Freeze();
        return shape;
    }

    internal static void DrawRipples(DrawingContext dc, Pen pen, double from, double to, double middle,
        double pointer, double amount, double phase, double scale = 1, Pen? glow = null, bool fullWidth = false)
    {
        if (to <= from) return;
        double radius = RippleRadius * scale;
        double start = fullWidth ? from : Math.Max(from, pointer - radius);
        double stop = fullWidth ? to : Math.Min(to, pointer + radius);
        double wavelength = RippleWavelength * scale;
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(new Point(from, fullWidth
                ? middle + Math.Sin((from - to) * Math.Tau / wavelength + phase) * amount * amount
                    * (3 - 2 * amount) * RippleHeight * scale : middle), false, false);
            if (start > from) path.LineTo(new Point(start, middle), true, false);
            double strength = amount * amount * (3 - 2 * amount);
            for (double x = start + scale; x < stop; x += scale)
            {
                double d = (x - pointer) / radius;
                double envelope = fullWidth ? 1 : Math.Pow(Math.Max(0, 1 - d * d), RippleFalloff);
                double y = Math.Sin((x - (fullWidth ? to : pointer)) * Math.Tau / wavelength + phase);
                path.LineTo(new Point(x, middle + y * strength * RippleHeight * scale * envelope), true, false);
            }
            if (stop > start && stop < to) path.LineTo(new Point(stop, middle), true, false);
            path.LineTo(new Point(to, fullWidth
                ? middle + Math.Sin(phase) * strength * RippleHeight * scale : middle), true, false);
        }
        shape.Freeze();
        if (glow is not null)
        {
            double inset = pen.Thickness / 2;
            dc.PushClip(new RectangleGeometry(new Rect(from - inset, 0, to - from + pen.Thickness, middle * 2)));
            dc.PushOpacity(amount);
            dc.DrawGeometry(null, glow, shape);
            dc.Pop();
            dc.Pop();
        }
        dc.DrawGeometry(null, pen, shape);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        double middle = height / 2;
        double fill = Math.Clamp(_fill, 0, width);
        var preset = PulsePreset.Active;
        var paint = _usingPulse ? _heartPaint ??= preset.CreatePaint(_tint) : null;
        double markerWidth = _usingPulse ? preset.Marker : KnobWidth;
        double knobLeft = fill - markerWidth / 2;
        // Концы штриха круглые и радиусом StrokePx/2 выходят за границу, поэтому концы волны
        // и линии сдвинуты внутрь на этот радиус, иначе кружки на концах обрезаются.
        Pen played = paint?.Played ?? _litPen;
        double inset = played.Thickness / 2;
        double waveEnd = Math.Max(0, knobLeft - KnobGap);

        double restStart = fill + markerWidth / 2 + KnobGap;
        if (paint is not null && _pulseTrace is not null)
            _pulseTrace.DrawUnplayed(dc, SignalPaint.Value, restStart, width - inset, middle, _pulseVisibility);
        else if (_rippleAmount > 0)
        {
            dc.PushOpacity(1 - _rippleAmount * (1 - .35 / UnplayedOpacity));
            DrawRipples(dc, _dimPen, restStart, width - inset, middle, _rippleX, _rippleAmount, _ripplePhase, glow: _rippleGlow, fullWidth: _rippleFullWidth);
            dc.Pop();
        }
        else if (restStart < width - inset)
            dc.DrawLine(_usingPulse ? SignalPaint.Value.Idle : _dimPen, new Point(restStart, middle), new Point(width - inset, middle));

        // Пройденная часть — волна от левого края до маркера, оба конца закруглены штрихом.
        if (waveEnd > inset)
        {
            if (Amplitude > 0) dc.DrawGeometry(null, played, WaveShape(inset, waveEnd, middle, Amplitude, _phase, _pointerShown, _lift,
                wavelength: _usingPulse ? preset.Wavelength : WavelengthPx, swell: _usingPulse ? preset.Swell / 100 : 1.4));
            else dc.DrawLine(played, new Point(inset, middle), new Point(waveEnd, middle));
        }

        // Маркер позиции — вертикальная скруглённая капсула по центру.
        dc.DrawRoundedRectangle(paint?.Marker ?? _knob, null,
            new Rect(knobLeft, middle - KnobHeight / 2, markerWidth, KnobHeight), KnobCorner, KnobCorner);
    }
}
