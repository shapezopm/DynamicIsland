using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland;

public sealed class ClockWheel : FrameworkElement
{
    const int WheelDelta = 120;
    const double RowHeight = 48, FontSize = 35;
    readonly Spring _position = new(0, 260, 30);
    readonly FrameLoop _loop;
    FormattedText[]? _numbers;
    double _dpi;
    int _wheelRemainder;
    long _lastWheel;

    public ClockWheel()
    {
        Focusable = true;
        Cursor = Cursors.Hand;
        ClipToBounds = true;
        _loop = new FrameLoop(Advance);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) return;
            _loop.Stop();
            _position.Snap(Value);
        };
    }

    public int Count { get; set; } = 60;

    public event EventHandler? Picked;
    internal event Action<int>? StepRequested;

    internal int Value
    {
        get => Wrap((int)_position.Target);
        set
        {
            _loop.Stop();
            _position.Snap(Wrap(value));
            ReportValue();
        }
    }

    internal void ShowValue(int value, bool animate)
    {
        int delta = value - Value;
        if (Math.Abs(delta) > Count / 2) delta -= Math.Sign(delta) * Count;
        if (animate && IsVisible && Math.Abs(delta) <= 2) Step(delta);
        else Value = value;
    }

    void RequestStep(int delta)
    {
        if (delta == 0) return;
        if (StepRequested is { } handler) handler(delta);
        else Step(delta);
    }

    int Wrap(int value) => (value % Count + Count) % Count;

    internal void Step(int delta)
    {
        if (delta == 0) return;
        _position.Target += delta;
        if (SystemParameters.ClientAreaAnimation) _loop.Start();
        else _position.Snap(Value);
        ReportValue();
    }

    void ReportValue()
    {
        AutomationProperties.SetItemStatus(this, Value.ToString("00", CultureInfo.InvariantCulture));
        InvalidateVisual();
    }

    bool Advance(double dt)
    {
        bool moving = _position.Advance(dt);
        if (!moving) _position.Snap(Value);
        InvalidateVisual();
        return moving;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Native.IsCtrlDown) return;
        Picked?.Invoke(this, EventArgs.Empty);
        int delta = Native.PhysicalTouchpadWheelDelta(e.Delta);
        long now = Environment.TickCount64;
        if (now - _lastWheel > 350 || Math.Sign(delta) != Math.Sign(_wheelRemainder)) _wheelRemainder = 0;
        _lastWheel = now;
        _wheelRemainder += delta;
        RequestStep(-(_wheelRemainder / WheelDelta));
        _wheelRemainder %= WheelDelta;
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        Picked?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => e.Handled = true;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down)) return;
        Picked?.Invoke(this, EventArgs.Empty);
        RequestStep(e.Key == Key.Up ? -1 : 1);
        e.Handled = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (_numbers is null || _dpi != dpi)
        {
            var font = (FontFamily)FindResource("Display");
            var face = new Typeface(font, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
            _numbers = Enumerable.Range(0, Count).Select(number => new FormattedText(
                number.ToString("00", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, face, FontSize, Brushes.White, dpi)).ToArray();
            _dpi = dpi;
        }

        double position = _position.Value, x = ActualWidth / 2;
        int first = (int)Math.Floor(position);
        for (int index = first; index <= first + 1; index++)
        {
            double distance = index - position;
            double opacity = 1 - Math.Abs(distance);
            if (opacity == 0) continue;
            double y = ActualHeight / 2 + distance * RowHeight;
            var number = _numbers[Wrap(index)];
            dc.PushOpacity(opacity);
            dc.DrawText(number, new Point(x - number.Width / 2, y - number.Height / 2));
            dc.Pop();
        }
    }
}
