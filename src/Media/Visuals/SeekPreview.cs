using System.Windows;
using System.Windows.Media;


namespace DynamicIsland;

enum SeekPreviewKind { TrackShape, Lines, Wave, WaveSwell, WavePulse, WaveRipples, Magnifier, Lift, Ripple, Glow, Relief, Ios }

// Анимированная иллюстрация режима полосы трека или эффекта под курсором для плиток настроек.
// Кадры идут только пока плитка видна: подписка на Rendering снимается при скрытии.
sealed class SeekPreview : FrameworkElement
{
    const double Thickness = 6, Padding = 14, KnobRadius = 4;
    const double WaveAmplitude = 2.6, StrokePx = 3;
    const double KnobWidth = 3, KnobHeight = 14, KnobCorner = 1.5, KnobGap = 2;
    const double WaveDimOpacity = 0.45;
    const double ProgressSpeed = 0.7, SweepSpeed = 0.9;
    internal const double ProgressSwing = Math.PI / ProgressSpeed;
    internal static double ProgressFraction(double seconds) => 0.5 + 0.35 * Math.Sin(seconds * ProgressSpeed);
    // Пружина «волна ↔ линия»: тот же критически затухающий отклик, что в WaveBar (рост ~0.43 с, спад ~0.35 с).
    const double RiseStiffness = 182, RiseDamping = 27, FallStiffness = 275, FallDamping = 33;
    const double PlayFrames = 2, PauseFrames = 2, PlayCycle = PlayFrames + PauseFrames;
    static readonly Brush Lit = Brushes.White;
    static readonly Brush Dim = Shades.White(0.25);
    static readonly Brush IosDim = Shades.White(0.18);
    static readonly Brush TipBack = Shades.Frozen(new SolidColorBrush(Color.FromArgb(0xF0, 0x24, 0x24, 0x24)));
    static readonly Pen LitPen = Shades.Frozen(new Pen(Brushes.White, StrokePx) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    static readonly Pen DimPen = Shades.Frozen(new Pen(Dim, StrokePx) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    static readonly Pen WaveDimPen = Shades.Frozen(new Pen(Shades.White(WaveDimOpacity), StrokePx) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    static readonly float[] TrackExample =
        [0.29f, 0.43f, 0.62f, 0.55f, 0.76f, 0.65f, 0.48f, 0.35f, 0.45f,
         0.61f, 0.83f, 0.64f, 0.51f, 0.60f, 0.72f, 0.63f, 0.49f, 0.38f];

    double _time;
    PulseTrace? _pulseTrace;
    PulsePreset.Paint? _pulsePaint;

    TimeSpan? _lastFrame;
    readonly Spring _energy = new(0, RiseStiffness, RiseDamping);
    Brush _glowTone = Lit, _glowDim = Shades.White(TrackShapeBar.UnplayedOpacity), _glowHalo = TrackShapeBar.MakeHalo(Colors.White);

    public SeekPreview()
    {
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) =>
        {
            SyncFrames();
        };
        IsEnabledChanged += (_, _) => SyncFrames();
        Unloaded += (_, _) => Unsubscribe();
    }

    public SeekPreviewKind Kind { get; set; }

    internal void Tint(Color color)
    {
        if (_glowTone is SolidColorBrush current && current.Color == color) return;
        _glowTone = Shades.Frozen(new SolidColorBrush(color));
        _glowDim = Shades.Frozen(new SolidColorBrush(color) { Opacity = TrackShapeBar.UnplayedOpacity });
        _glowHalo = TrackShapeBar.MakeHalo(color);
        InvalidateVisual();
    }

    void SyncFrames()
    {
        if (IsVisible && IsEnabled && SystemParameters.ClientAreaAnimation &&
            (Kind != SeekPreviewKind.Ios || !Settings.GameMode && !Settings.Economy)) Subscribe();
        else Unsubscribe();
    }

    void Subscribe()
    {
        _lastFrame = null;
        CompositionTarget.Rendering -= OnFrame;
        CompositionTarget.Rendering += OnFrame;
    }

    void Unsubscribe()
    {
        CompositionTarget.Rendering -= OnFrame;
        _lastFrame = null;
        if (Kind == SeekPreviewKind.Ios && _time != 0)
        {
            _time = 0;
            InvalidateVisual();
        }
    }

    void OnFrame(object? sender, EventArgs e)
    {
        if (Kind == SeekPreviewKind.Ios && (Settings.GameMode || Settings.Economy || !SystemParameters.ClientAreaAnimation))
        {
            Unsubscribe();
            return;
        }

        TimeSpan now = ((RenderingEventArgs)e).RenderingTime;
        double dt = _lastFrame is TimeSpan last ? Math.Clamp((now - last).TotalSeconds, 0, 0.05) : 0;
        _lastFrame = now;
        _time += dt;
        if (Kind == SeekPreviewKind.WavePulse)
            (_pulseTrace ??= new PulseTrace()).Advance(dt);
        if (Kind == SeekPreviewKind.Wave)
        {
            // Демо-цикл: 2 с играет, 2 с пауза.
            bool playing = _time % PlayCycle < PlayFrames;
            _energy.Target = playing ? 1 : 0;
            if (playing) _energy.Tune(RiseStiffness, RiseDamping);
            else _energy.Tune(FallStiffness, FallDamping);
            _energy.Advance(dt);
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double left = Padding, right = w - Padding, middle = h / 2;
        if (right <= left) return;
        // Прогресс плавно ходит туда-обратно; курсор «ездит» по полосе для режимов под курсором.
        double fraction = ProgressFraction(_time);
        double progress = left + (right - left) * fraction;
        double pointer = left + (right - left) * (0.5 + 0.36 * Math.Sin(_time * SweepSpeed + 1.3));
        switch (Kind)
        {
            case SeekPreviewKind.TrackShape:
                TrackShapeBar.Draw(dc, new Rect(left, 4, Math.Max(0, right - left), Math.Max(0, h - 8)), TrackExample, fraction, _glowTone, _glowDim);
                break;
            case SeekPreviewKind.Lines: Plain(dc, left, right, middle, progress); Ticks(dc, left, right, middle); break;
            case SeekPreviewKind.Ios:
                var grip = KaraokeRailPreview.SampleAt(_time % ProgressSwing, ios: true);
                IosRail(dc, left, right, middle, progress, grip.Lift, grip.Stretch);
                break;
            case SeekPreviewKind.Wave: WavePreview(dc, left, right, middle, progress, _energy.Value); break;
            case SeekPreviewKind.WaveSwell: WavePreview(dc, left, right, middle, left + .8 * (right - left), 1); break;
            case SeekPreviewKind.WavePulse: WavePreview(dc, left, right, middle, left + .32 * (right - left), 1); break;
            case SeekPreviewKind.WaveRipples: WavePreview(dc, left, right, middle, left + .29 * (right - left), 1); break;
            case SeekPreviewKind.Magnifier: Bulge(dc, left, right, middle, pointer); break;
            case SeekPreviewKind.Lift: Lift(dc, left, right, middle, pointer); break;
            case SeekPreviewKind.Glow:
                TrackShapeBar.Draw(dc, new Rect(left, 4, Math.Max(0, right - left), Math.Max(0, h - 8)),
                    TrackExample, .48, _glowTone, _glowDim, _glowHalo, .5 + .43 * Math.Sin(_time * 2.4 + .45));
                break;
            case SeekPreviewKind.Relief:
                TrackShapeBar.Draw(dc, new Rect(left, 4, right - left, Math.Max(0, h - 8)),
                    TrackExample, .48, _glowTone, _glowDim, pointer: .52 + .24 * Math.Sin(_time * 1.9), relief: true);
                break;
            default: Ripple(dc, left, right, middle, pointer); break;
        }
    }

    internal static void IosRail(DrawingContext dc, double left, double right, double middle, double progress, double lift, double stretch)
    {
        const double scale = 0.8;
        double thickness = KaraokeIosThumb.RailHeight * scale, radius = thickness / 2;
        dc.DrawRoundedRectangle(IosDim, null, new Rect(left, middle - radius, right - left, thickness), radius, radius);
        if (progress > left)
            dc.DrawRoundedRectangle(Lit, null, new Rect(left, middle - radius, progress - left, thickness), radius, radius);
        KaraokeIosThumb.Draw(dc, progress, middle, lift, scale, stretch);
    }

    static double Gauss(double d, double spread) => Math.Exp(-d * d / (2 * spread * spread));

    static void Plain(DrawingContext dc, double left, double right, double middle, double knob)
    {
        dc.DrawGeometry(Dim, null, Band(left, right, middle, _ => Thickness));
        dc.DrawGeometry(Lit, null, Band(left, knob, middle, _ => Thickness));
        dc.DrawEllipse(Lit, null, new Point(knob, middle), KnobRadius, KnobRadius);
    }

    static void Ticks(DrawingContext dc, double left, double right, double middle)
    {
        for (int i = 1; i < 6; i++)
            dc.DrawEllipse(Dim, null, new Point(left + (right - left) * i / 6, middle - Thickness / 2 - 5), 1.2, 1.2);
    }

    void WavePreview(DrawingContext dc, double left, double right, double middle, double knob, double energy)
    {
        bool pulse = Kind == SeekPreviewKind.WavePulse;
        var preset = PulsePreset.Active;
        var paint = pulse ? _pulsePaint ??= preset.CreatePaint(Colors.White, .76) : null;
        double markerWidth = pulse ? preset.Marker : KnobWidth;
        double restStart = knob + markerWidth / 2 + KnobGap;
        if (paint is not null)
            (_pulseTrace ??= new PulseTrace()).DrawUnplayed(dc, paint, restStart, right, middle, scale: .58);
        else if (Kind == SeekPreviewKind.WaveRipples)
        {
            double pointer = restStart + (right - restStart) * (.5 + .21 * Math.Sin(_time * 1.5));
            WaveBar.DrawRipples(dc, WaveDimPen, restStart, right, middle, pointer, .94, _time * WaveBar.RippleSpeed, .62,
                fullWidth: false);
        }
        else if (restStart < right)
            dc.DrawLine(WaveDimPen, new Point(restStart, middle), new Point(right, middle));

        double waveEnd = knob - markerWidth / 2 - KnobGap;
        if (waveEnd > left)
        {
            double lift = Kind == SeekPreviewKind.WaveSwell ? 1 : 0;
            double x = left + (waveEnd - left) * (.5 + .31 * Math.Sin(_time * 1.25));
            double scale = Math.Clamp((right - left) / 110, .57, 1);
            if (energy > 0)
                dc.DrawGeometry(null, paint?.Played ?? LitPen, WaveBar.WaveShape(left, waveEnd, middle,
                    (pulse ? preset.Amp * .67 : WaveAmplitude) * energy,
                    _time * (pulse ? preset.WaveSpeed : WaveBar.PhaseSpeed), Math.Clamp(x, left, waveEnd), lift, scale,
                    wavelength: pulse ? preset.Wavelength : 32, swell: pulse ? preset.Swell / 100 : 1.4));
            else dc.DrawLine(LitPen, new Point(left, middle), new Point(waveEnd, middle));
        }

        // Маркер — вертикальная скруглённая капсула.
        dc.DrawRoundedRectangle(paint?.Marker ?? Lit, null,
            new Rect(knob - markerWidth / 2, middle - KnobHeight / 2, markerWidth, KnobHeight), KnobCorner, KnobCorner);
    }

    static void Bulge(DrawingContext dc, double left, double right, double middle, double pointer)
    {
        Func<double, double> bulge = x => Thickness + 7 * Gauss(x - pointer, 14);
        dc.DrawGeometry(Dim, null, Band(left, right, middle, bulge));
        dc.DrawGeometry(Lit, null, Band(left, pointer, middle, bulge));
        dc.DrawEllipse(Lit, null, new Point(pointer, middle), KnobRadius, KnobRadius);
    }

    static void Lift(DrawingContext dc, double left, double right, double middle, double pointer)
    {
        Func<double, double> rise = x => Thickness + 9 * Gauss(x - pointer, 5);
        dc.DrawGeometry(Dim, null, Band(left, right, middle, rise));
        dc.DrawGeometry(Lit, null, Band(left, pointer, middle, rise));
        dc.DrawRoundedRectangle(TipBack, null, new Rect(pointer - 16, middle - Thickness / 2 - 18, 32, 11), 4, 4);
    }

    void Ripple(DrawingContext dc, double left, double right, double middle, double pointer)
    {
        const int count = 8;
        double step = (right - left) / count;
        double phase = (_time * LineBar.WaveCyclesPerSecond) % 1;
        double played = left + .56 * (right - left);
        for (int i = 0; i < count; i++)
        {
            double x = left + (i + .5) * step;
            double height = Thickness + 7 * LineBar.RipplePulse(x - pointer, phase, 4 * step);
            var segment = new Rect(left + i * step + .7, middle - height / 2, Math.Max(.2, step - 1.4), height);
            dc.DrawRoundedRectangle(x < played ? Lit : Dim, null, segment, 1.3, 1.3);
        }
    }

    // Полоса переменной толщины между x0 и x1, центрированная по middle.
    static Geometry Band(double x0, double x1, double middle, Func<double, double> thickness)
    {
        var band = new StreamGeometry();
        using (StreamGeometryContext outline = band.Open())
        {
            outline.BeginFigure(new Point(x0, middle - thickness(x0) / 2), true, true);
            for (double x = x0 + 1; x <= x1; x += 1)
                outline.LineTo(new Point(x, middle - thickness(x) / 2), true, false);
            for (double x = x1; x >= x0; x -= 1)
                outline.LineTo(new Point(x, middle + thickness(x) / 2), true, false);
        }
        band.Freeze();
        return band;
    }
}
