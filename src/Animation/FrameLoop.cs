using System.Diagnostics;
using System.Windows.Media;

namespace DynamicIsland;

sealed class FrameLoop
{
    readonly Func<double, bool> _advance;
    readonly double _shortestStep;
    readonly double _longestStep;
    readonly Action<double>? _observeFrame;
    readonly bool _presentationSteps;
    TimeSpan? _acceptedRenderTime;
    long _last;
    TimeSpan? _renderTime;

    public FrameLoop(Func<double, bool> advance, double shortestStep = 0, double longestStep = 0.05,
        Action<double>? observeFrame = null, bool presentationSteps = false)
    {
        _advance = advance;
        _shortestStep = shortestStep;
        _longestStep = longestStep;
        _observeFrame = observeFrame;
        _presentationSteps = presentationSteps;
    }

    public bool Running { get; private set; }

    public void Start()
    {
        if (Running) return;
        Running = true;
        _last = Stopwatch.GetTimestamp();
        _renderTime = _acceptedRenderTime = null;
        CompositionTarget.Rendering += OnRendering;
    }

    public void Stop()
    {
        if (!Running) return;
        Running = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    void OnRendering(object? sender, EventArgs e)
    {
        bool subsequent = _renderTime.HasValue;
        if (e is RenderingEventArgs frame)
        {
            if (_renderTime == frame.RenderingTime) return;
            _renderTime = frame.RenderingTime;
        }
        long now = Stopwatch.GetTimestamp();
        double elapsed = Stopwatch.GetElapsedTime(_last, now).TotalSeconds;
        double minimum = Settings.GameMode || Settings.Economy ? Math.Max(0.031, _shortestStep) : _shortestStep;
        if (elapsed <= 0 || elapsed < minimum) return;

        _last = now;
        // Sample the shell at the same presentation instant as its WPF content.
        // Backpressure/eco gates still use real elapsed time, not its prediction.
        double step = elapsed;
        if (_presentationSteps)
        {
            var stamp = (e as RenderingEventArgs)?.RenderingTime;
            step = PresentationStep(elapsed, _acceptedRenderTime, stamp);
            _acceptedRenderTime = stamp;
        }
        if (!AdvanceSafely(elapsed, step, subsequent)) Stop();
    }

    internal static double PresentationStep(double elapsed, TimeSpan? previous, TimeSpan? current)
    {
        if (previous is not {} a || current is not {} b) return elapsed;
        double delta = (b - a).TotalSeconds;
        // A reset, wake, or a new display can invalidate the predicted clock.
        return delta > 0 && Math.Abs(delta - elapsed) <= 0.050 ? delta : elapsed;
    }

    bool AdvanceSafely(double elapsed, double step, bool subsequent)
    {
        try
        {
            if (subsequent) _observeFrame?.Invoke(elapsed);
            return _advance(Math.Min(step, _longestStep));
        }
        catch (Exception ex)
        {
            App.Log(ex);
            return false;
        }
    }
}
