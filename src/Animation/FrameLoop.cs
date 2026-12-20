using System.Diagnostics;
using System.Windows.Media;

namespace DynamicIsland;

sealed class FrameLoop
{
    readonly Func<double, bool> _advance;
    readonly double _shortestStep;
    readonly double _longestStep;
    readonly Action<double>? _observeFrame;
    long _last;
    TimeSpan? _renderTime;

    public FrameLoop(Func<double, bool> advance, double shortestStep = 0, double longestStep = 0.05,
        Action<double>? observeFrame = null)
    {
        _advance = advance;
        _shortestStep = shortestStep;
        _longestStep = longestStep;
        _observeFrame = observeFrame;
    }

    public bool Running { get; private set; }

    public void Start()
    {
        if (Running) return;
        Running = true;
        _last = Stopwatch.GetTimestamp();
        _renderTime = null;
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
        if (!AdvanceSafely(elapsed, subsequent)) Stop();
    }

    bool AdvanceSafely(double elapsed, bool subsequent)
    {
        try
        {
            if (subsequent) _observeFrame?.Invoke(elapsed);
            return _advance(Math.Min(elapsed, _longestStep));
        }
        catch (Exception ex)
        {
            App.Log(ex);
            return false;
        }
    }
}
