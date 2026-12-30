using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DynamicIsland;

// A finite sample uses the same WPF frame clock as the Island. It never advances
// playback: revealing the cards plays once, and entering a card replays it.
sealed class KaraokeRailPreview : FrameworkElement
{
    const double Rest = .50;
    static readonly Brush Unplayed = Shades.White(.30);
    readonly FrameLoop _frames;
    RadioButton? _owner;
    double _elapsed;
    internal (double Fraction, double Lift, double Stretch) Sample { get; private set; } = (Rest, 0, 0);
    internal bool IsPreviewAnimating => _frames.Running;
    public KaraokeRailStyle Kind { get; set; }
    bool CanAnimate => IsVisible && IsEnabled && SystemParameters.ClientAreaAnimation &&
        !Settings.Economy && !Settings.GameMode;

    public KaraokeRailPreview()
    {
        IsHitTestVisible = false;
        _frames = new FrameLoop(Advance);
        Loaded += (_, _) =>
        {
            _owner = Parent as RadioButton ?? LogicalTreeHelper.GetParent(this) as RadioButton;
            if (_owner != null)
            {
                _owner.MouseEnter += Replay;
                _owner.GotKeyboardFocus += Replay;
            }
            Start();
        };
        Unloaded += (_, _) =>
        {
            if (_owner != null)
            {
                _owner.MouseEnter -= Replay;
                _owner.GotKeyboardFocus -= Replay;
                _owner = null;
            }
            Stop();
        };
        IsVisibleChanged += (_, _) => Sync();
        IsEnabledChanged += (_, _) => Sync();
    }

    void Replay(object sender, RoutedEventArgs e) => Start();
    void Sync()
    {
        if (CanAnimate && IsLoaded) Start();
        else Stop();
    }

    void Start()
    {
        if (!CanAnimate || _frames.Running) return;
        _elapsed = 0;
        _frames.Start();
    }

    void Stop()
    {
        _frames.Stop();
        Update((Rest, 0, 0));
    }

    bool Advance(double dt)
    {
        if (!CanAnimate)
        {
            Stop();
            return false;
        }

        _elapsed = Math.Min(SeekPreview.ProgressSwing, _elapsed + dt);
        Update(SampleAt(_elapsed, Kind == KaraokeRailStyle.Ios));
        return _elapsed < SeekPreview.ProgressSwing;
    }

    // One finite half-wave, with the same progress function and tempo as «Полоса трека».
    // The iOS lens rises over that same motion, then releases naturally before rest.
    internal static (double Fraction, double Lift, double Stretch) SampleAt(double seconds, bool ios)
    {
        double t = Math.Clamp(seconds, 0, SeekPreview.ProgressSwing);
        double fraction = t >= SeekPreview.ProgressSwing ? Rest : SeekPreview.ProgressFraction(t);
        if (!ios) return (fraction, 0, 0);
        double lift = Ease(t, .45, .95) * (1 - Ease(t, 2.45, 3.20));
        double flex = .10 * lift * Math.Sin(Math.PI * Math.Clamp((t - .45) / 2.75, 0, 1));
        return (fraction, lift, flex);
    }

    static double Ease(double time, double start, double end)
    {
        double x = Math.Clamp((time - start) / (end - start), 0, 1);
        return x * x * (3 - 2 * x);
    }

    void Update((double Fraction, double Lift, double Stretch) sample)
    {
        if (Sample == sample) return;
        Sample = sample;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        const double inset = 12;
        const double thickness = 3;
        double width = ActualWidth - 2 * inset;
        if (width <= 0 || ActualHeight <= 0) return;

        double center = ActualHeight / 2;
        double stop = inset + width * Sample.Fraction;
        double edge = inset + width;
        void Line(double x, double right, Brush brush)
        {
            if (right <= x) return;
            double radius = thickness / 2;
            dc.DrawRoundedRectangle(brush, null, new Rect(x, center - radius, right - x, thickness), radius, radius);
        }

        if (Kind == KaraokeRailStyle.Md3)
        {
            Line(inset, stop - 4, Brushes.White);
            Line(stop + 4, edge, Unplayed);
            dc.DrawRoundedRectangle(Brushes.White, null, new Rect(stop - 1.5, center - 7.5, 3, 15), 1.5, 1.5);
            return;
        }

        if (Kind == KaraokeRailStyle.Ios)
        {
            SeekPreview.IosRail(dc, inset, edge, center, stop, Sample.Lift, Sample.Stretch);
            return;
        }

        Line(inset, edge, Unplayed);
        Line(inset, stop, Brushes.White);
    }
}
