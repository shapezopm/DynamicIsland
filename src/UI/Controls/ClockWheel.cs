using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland;

public sealed class ClockWheel : FrameworkElement
{
    const int WheelDelta = 120;
    const double RowHeight = 48, FontSize = 35, LabelRowHeight = 36;
    readonly Spring _position = new(0, 260, 30);
    readonly FrameLoop _loop;
    FormattedText[]? _numbers;
    double _dpi;
    int _wheelRemainder;
    long _lastWheel;
    string[]? _labels;
    int _reportedLabel=-1, _labelStart;
    double _labelDragAt;
    bool _labelDragging;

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
            _labelDragging=false;
            if(IsMouseCaptured)ReleaseMouseCapture();
        };
    }

    public int Count { get; set; } = 60;
    public bool ExposeAutomationRange { get; set; }
    public int LabelRows { get; set; } = 3;
    public double LabelSidePadding { get; set; } = 12;
    internal event EventHandler? LabelAccepted;
    public string Labels
    {
        get => _labels==null ? "" : string.Join('|',_labels);
        set { _labels=string.IsNullOrWhiteSpace(value) ? null : value.Split('|'); if(_labels!=null)Count=_labels.Length; _numbers=null; InvalidateVisual(); }
    }
    public event EventHandler? SelectionChanged;
    bool LabelMode => _labels!=null && _labels.Length>0;

    protected override AutomationPeer? OnCreateAutomationPeer() =>
        ExposeAutomationRange ? new ClockWheelAutomationPeer(this) : base.OnCreateAutomationPeer();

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
        if (!LabelMode && Math.Abs(delta) > Count / 2) delta -= Math.Sign(delta) * Count;
        if (animate && IsVisible && Math.Abs(delta) <= 2) Step(delta);
        else Value = value;
    }

    void RequestStep(int delta)
    {
        if (delta == 0) return;
        if (StepRequested is { } handler) handler(delta);
        else Step(delta);
    }

    int Wrap(int value) => LabelMode ? Math.Clamp(value,0,Count-1) : (value % Count + Count) % Count;

    internal void Step(int delta)
    {
        if (delta == 0) return;
        if(LabelMode && Wrap(Value+delta)==Value)return;
        _position.Target = LabelMode ? Wrap(Value+delta) : _position.Target+delta;
        if (SystemParameters.ClientAreaAnimation) _loop.Start();
        else _position.Snap(Value);
        ReportValue();
    }

    void ReportValue()
    {
        AutomationProperties.SetItemStatus(this, LabelMode ? _labels![Value] : Value.ToString("00", CultureInfo.InvariantCulture));
        if(LabelMode && _reportedLabel!=Value) { _reportedLabel=Value; SelectionChanged?.Invoke(this,EventArgs.Empty); }
        InvalidateVisual();
        if (UIElementAutomationPeer.FromElement(this) is ClockWheelAutomationPeer peer)
            peer.ReportValue(Value);
    }

    sealed class ClockWheelAutomationPeer(ClockWheel wheel) : FrameworkElementAutomationPeer(wheel), IRangeValueProvider
    {
        int _reportedValue = wheel.Value;

        protected override string GetClassNameCore() => nameof(ClockWheel);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Spinner;
        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.RangeValue ? this : base.GetPattern(patternInterface);

        public bool IsReadOnly => false;
        public double Minimum => 0;
        public double Maximum => wheel.Count - 1;
        public double SmallChange => 1;
        public double LargeChange => 1;
        public double Value => wheel.Value;

        public void SetValue(double value)
        {
            if (!IsEnabled()) throw new ElementNotEnabledException();
            if (!(value >= Minimum && value <= Maximum) || value != Math.Truncate(value))
                throw new ArgumentOutOfRangeException(nameof(value));
            wheel.Picked?.Invoke(wheel, EventArgs.Empty);
            wheel.Value = (int)value;
            wheel.LabelAccepted?.Invoke(wheel,EventArgs.Empty);
        }

        public void ReportValue(int value)
        {
            if (_reportedValue == value) return;
            int previous = _reportedValue;
            _reportedValue = value;
            RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, (double)previous, (double)value);
        }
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
        if (Native.IsCtrlDown && !LabelMode) return;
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
        if(LabelMode) { BeginLabelDrag(e.GetPosition(this).Y); CaptureMouse(); }
        e.Handled = true;
    }

    internal void BeginLabelDrag(double y)
    {
        if(!LabelMode)return;
        _labelDragging=true; _labelStart=Value; _labelDragAt=y;
    }
    internal void MoveLabelDrag(double y)
    {
        if(!LabelMode || !_labelDragging)return;
        int target=Wrap(_labelStart+(int)Math.Round((_labelDragAt-y)/LabelRowHeight,MidpointRounding.AwayFromZero));
        RequestStep(target-Value);
    }
    internal void EndLabelDrag(double y)
    {
        if(!LabelMode || !_labelDragging)return;
        _labelDragging=false;
        if(Math.Abs(_labelDragAt-y)<5)
        {
            RequestStep((int)Math.Round((y-ActualHeight/2)/LabelRowHeight,MidpointRounding.AwayFromZero));
            LabelAccepted?.Invoke(this,EventArgs.Empty);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(LabelMode && _labelDragging) { MoveLabelDrag(e.GetPosition(this).Y); e.Handled=true; }
    }
    protected override void OnLostMouseCapture(MouseEventArgs e) { _labelDragging=false; base.OnLostMouseCapture(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if(LabelMode) { EndLabelDrag(e.GetPosition(this).Y); if(IsMouseCaptured)ReleaseMouseCapture(); }
        e.Handled=true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (LabelMode && e.Key is Key.Home or Key.End)
        {
            RequestStep((e.Key==Key.Home ? 0 : Count-1)-Value); e.Handled=true;return;
        }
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
                LabelMode ? _labels![number] : number.ToString("00", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                LabelMode && _labels![number].Any(c=>c is >= '\u0590' and <= '\u08ff') ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, face, LabelMode ? 17 : FontSize, Brushes.White, dpi)).ToArray();
            _dpi = dpi;
        }

        double position = _position.Value, x = ActualWidth / 2;
        if(LabelMode)
        {
            // Existing clock spring, but a finite iOS-style drum with a centered selection and fading adjacent rows.
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(38,255,255,255)),null,
                new Rect(3,ActualHeight/2-LabelRowHeight/2,Math.Max(0,ActualWidth-6),LabelRowHeight),10,10);
            for (int index=0;index<Count;index++)
            {
                double d=index-position, a=Math.Abs(d);
                double fade=LabelRows<=3 ? .57 : 2d/(Math.Clamp(LabelRows,3,11)+1);
                double opacity=Math.Max(0,1-a*fade);
                if(opacity<=0)continue;
                double y=ActualHeight/2+d*LabelRowHeight;
                var text=_numbers[index]; double scale=Math.Min(1,Math.Max(1,ActualWidth-LabelSidePadding)/Math.Max(1,text.Width))*(1-Math.Min(1,a)*.13);
                dc.PushOpacity(opacity);
                dc.PushTransform(new ScaleTransform(scale,scale,x,y));
                // WPF measures RTL runs from their right-leading edge. Keep either script on the same axis.
                double origin=text.FlowDirection==FlowDirection.RightToLeft?x+text.Width/2:x-text.Width/2;
                dc.DrawText(text,new Point(origin,y-text.Height/2));
                dc.Pop();dc.Pop();
            }
            return;
        }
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
