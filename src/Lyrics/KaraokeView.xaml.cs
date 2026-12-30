using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland;

public partial class KaraokeView : UserControl
{
    const double EdgeFade = 44;
    const double InactiveOpacity = 0.48;

    sealed class Row(int index) : Button
    {
        public int Index { get; set; } = index;
        public readonly TranslateTransform Shift = new();
        public readonly Spring Offset = LyricMotion.ScrollSpring();
        public double Delay;
        public double Top => VisualTreeHelper.GetOffset(this).Y;


    }

    readonly List<Row> _wave = [];
    readonly Spring _offset = LyricMotion.ScrollSpring();
    double ContentHeight => _tops.Length > 0 ? _tops[^1] : Rows.ActualHeight;
    double Limit => Math.Max(0, ContentHeight - Scroll.ActualHeight);
    readonly FrameLoop _loop;
    bool _snapScroll;
    bool _chromeShown, _keyboardChrome;
    readonly System.Windows.Threading.DispatcherTimer _wheelReveal = new() { Interval = TimeSpan.FromMilliseconds(1050) };
    TimeSpan _start;
    TimeSpan? _lineEnd;
    LyricsService.Line[] _lines = [];
    int _current = -1;
    long _manualUntil;
    bool _canSeek, _effects;
    public event Action? Back;
    public event Action<TimeSpan>? Seek;

    bool? _emptyPending;
    internal void RefreshLocale()
    {
        var culture = IslandLocale.Culture();
        Empty.Language=System.Windows.Markup.XmlLanguage.GetLanguage(culture.Name);
        Empty.FlowDirection=culture.TextInfo.IsRightToLeft?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        var title = IslandLocale.T("media.karaoke", "Караоке");
        HeaderBack.Content = title.ToUpper(culture);
        System.Windows.Automation.AutomationProperties.SetName(HeaderBack, title);
        void ActionLabel(Button button, string name, string detail = "")
        {
            System.Windows.Automation.AutomationProperties.SetName(button,name);
            button.ToolTip = detail.Length != 0 ? name + " · " + detail : name;
        }
        string Seconds(string number) => IslandLocale.F("media.seconds","{0} с", number);
        var fine = Seconds(0.1.ToString("0.0",culture));
        var coarse = Seconds(0.5.ToString("0.0",culture));
        var steps = fine + " (Shift: " + coarse + ")";
        ActionLabel(Follow,IslandLocale.T("media.follow","Вернуться к текущей строке"));
        ActionLabel(Later,IslandLocale.T("media.later","Показать текст позже"),steps);
        ActionLabel(Earlier,IslandLocale.T("media.earlier","Показать текст раньше"),steps);
        ActionLabel(OffsetLabel,IslandLocale.T("media.reset","Сбросить сдвиг текста"),Seconds("−5") + " … " + Seconds("+5"));
        if (_emptyPending is bool pending) Empty.Text=EmptyLabel(pending);
    }
    static string EmptyLabel(bool pending) => pending ? IslandLocale.T("media.search", "Ищем текст…") : IslandLocale.T("media.noSync", "Нет синхронного текста");

    public KaraokeView()
    {
        InitializeComponent();
        RefreshLocale();
        _wheelReveal.Tick += (_, _) => { _wheelReveal.Stop(); RefreshChrome(); };
        SeekRail.SizeChanged+=(_,_)=>PaintRail(_fraction);
        Gutter.SizeChanged+=(_,_)=>UpdateThumb();
        Rows.FollowRowMotion = true;
        _loop = new FrameLoop(Step);
        Scroll.SizeChanged += (_, _) => PlaceRows();
        Rows.SizeChanged += (_, _) => RefreshEdges();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { ResetChrome(); CancelRail(); _iosLoop?.Stop(); IosHandle.Stretch(0); if(Gutter.IsMouseCaptured) Gutter.ReleaseMouseCapture(); _loop.Stop(); _manualUntil = 0; }
            else
            {
                _snapScroll = true;
                Dispatcher.InvokeAsync(() => { if (IsVisible) FollowCurrent(); }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
        };
    }

    internal void ReleaseRows()
    {
        ResetChrome();
        _manualUntil = 0;
        UpdateFollow();
        _movingRail=false;
        CancelRail();
        _iosLoop?.Stop();
        IosHandle.Stretch(0);
        if(Gutter.IsMouseCaptured) Gutter.ReleaseMouseCapture();
        _loop.Stop();
        ResetWave();
        _current = -1;
        _lines = [];
        ClearRows();
    }

    // Standalone page fixtures have no MainWindow lyric document. They still use
    // the same estimate, not the start of the next cue as a substitute.
    internal void Update(string name, bool seekable, bool pending, TimeSpan duration,
        TimeSpan at, int current, LyricsService.Line[] lines) =>
        Update(name, seekable, pending, at, current, lines,
            LyricTiming.EndFor(lines, current, new TrackDuration(duration, DurationOrigin.MediaSession), 0));

    internal void Update(string name, bool seekable, bool pending, TimeSpan at,
        int current, LyricsService.Line[] lines, TimeSpan? lineEnd)
    {
        Track.Text = name;
        Empty.SetVisible(lines.Length == 0);
        if(_emptyPending != pending) { _emptyPending=pending; Empty.Text=EmptyLabel(pending); }
        if (!ReferenceEquals(_lines, lines) || _canSeek != seekable || _effects != Settings.LyricEffects)
        {
            _current = -1;
            CancelRail();
            _canSeek = seekable;
            SeekRail.Cursor=seekable ? Cursors.Hand : Cursors.Arrow;
            _effects = Settings.LyricEffects;
            _lines = lines;
            ResetWave();
            ClearRows();
            _manualUntil = 0;
            _snapScroll = true;
            _offset.Snap(0);
            BuildRows();
            PlaceRows();
            if (IsVisible) Scroll.UpdateLayout();
        }

        if (_current != current)
        {
            if (_current >= 0) Highlight(_current, false);
            _current = current;
            if (current >= 0) Highlight(current, true);
            if (_manualUntil == 0 && IsVisible) FollowCurrent(wave: true);
        }
        if (!Gutter.IsMouseCaptured && _manualUntil > 0 && Environment.TickCount64 >= _manualUntil) FollowCurrent();
        UpdateFollow();
        _lineEnd = lineEnd;
        if (current < 0) { _lineProgress = 0; return; }
        _start = lines[current].Time;
        Fill(at);
    }

    KaraokeLyric? Label(int index) => RowAt(index)?.Content as KaraokeLyric;

    int _elapsed=-1, _total=-1;
    internal void UpdateTime(TimeSpan position,TimeSpan duration)
    {
        bool visible=Settings.KaraokeProgress && duration>TimeSpan.Zero;
        if(!visible || !_canSeek || Math.Abs((_duration-duration).TotalSeconds)>1) CancelRail();
        _duration=duration;
        _position=position;
        Timeline.SetVisible(visible);
        if(SeekRail.IsMouseCaptured) return;
        if (!visible) return;
        static string Stamp(int n) => n>=3600 ? $"{n/3600}:{n/60%60:00}:{n%60:00}" : $"{n/60}:{n%60:00}";
        int total=(int)duration.TotalSeconds, elapsed=Math.Clamp((int)position.TotalSeconds,0,total);
        if (_total!=total) Total.Text=Stamp(_total=total);
        if (_elapsed!=elapsed) Elapsed.Text=Stamp(_elapsed=elapsed);
        if(!_movingRail || Math.Abs((position/duration-_fraction)*duration.TotalSeconds)>.4) PaintRail(position/duration);
    }

    bool _movingRail;
    internal void AdvanceRail(TimeSpan position,TimeSpan duration,double dt,bool playing)
    {
        _movingRail=playing && Settings.KaraokeProgress && duration>TimeSpan.Zero && SystemParameters.ClientAreaAnimation;
        if(!_movingRail || SeekRail.IsMouseCaptured) return;
        double target=position/duration;
        double next=_fraction+dt/duration.TotalSeconds;
        double error=target-next;
        PaintRail(Math.Abs(error)*duration.TotalSeconds>.4 ? target : next+error*(1-Math.Exp(-12*dt)));
    }

    internal void Fill(TimeSpan at)
    {
        if (_current < 0) return;
        _lineProgress = LyricTiming.Progress(at, _start, _lineEnd);
        if (Label(_current) is { } line && line.Progress != _lineProgress) line.Progress = _lineProgress;
    }

    void Highlight(int index, bool active)
    {
        if (Label(index) is not { } line) return;
        var duration = Motion.Ms(!IsVisible || _snapScroll ? 0 : LyricMotion.FadeMs);
        LyricMotion.Highlight(line, (ScaleTransform)line.RenderTransform, active, duration, InactiveOpacity, KaraokeLyric.ActiveUnsungOpacity);
    }

    internal void FollowCurrent(bool wave = false)
    {
        _manualUntil = 0;
        UpdateFollow();
        double target = 0;
        if (_current >= 0)
        {
            if (_tops.Length > 0)
                target = (_tops[_current] + _tops[_current + 1] - Scroll.ActualHeight) / 2;
            else if (RowAt(_current) is Row row)
                target = row.Top + (row.ActualHeight - Scroll.ActualHeight) / 2;
        }
        target = Math.Clamp(target, 0, Limit);
        if (_snapScroll)
        {
            _snapScroll = false;
            ResetWave();
            _offset.Snap(target);
            PlaceRows();
            return;
        }

        // Long seeks move the list together so staggered rows can't overlap.
        if (!wave || Math.Abs(target - _offset.Value) >= Scroll.ActualHeight / 2)
            ReleaseWave();
        else if (target != _offset.Target) StartWave(target);
        _offset.Target = target;
        _loop.Start();
    }

    void StartWave(double target)
    {
        ReleaseWave();
        bool up = target > _offset.Value;
        double top = Math.Min(target, _offset.Value);
        double bottom = Math.Max(target, _offset.Value) + Scroll.ActualHeight;
        for (int i = 0; i < Rows.Children.Count; i++)
        {
            if (Rows.Children[i] is not Row row) continue;
            if (row.Top > bottom) break;
            if (row.Top + row.ActualHeight < top) continue;
            double delay = LyricMotion.Delay(row.Index, _current, up);
            if (delay == 0) continue;
            if (!_wave.Contains(row))
            {
                row.Offset.Snap(_offset.Value);
                _wave.Add(row);
            }
            row.Delay = delay;
        }
    }

    void ReleaseWave()
    {
        foreach (var row in _wave) row.Delay = 0;
    }

    void ResetWave()
    {
        foreach (var row in _wave) row.Shift.Y = 0;
        _wave.Clear();
    }

    internal bool Step(double dt)
    {
        bool moving = _offset.Advance(dt);
        foreach (var row in _wave)
        {
            // Continue toward the previous target until the new wave reaches this row.
            double wait = Math.Min(dt, row.Delay);
            if (wait > 0) row.Offset.Advance(wait);
            row.Delay -= wait;
            double elapsed = dt - wait;
            if (elapsed > 0)
            {
                row.Offset.Target = _offset.Target;
                moving |= row.Offset.Advance(elapsed);
            }
            else moving = true;
            row.Shift.Y = _offset.Value - row.Offset.Value;
        }
        if (!moving) ResetWave();
        PlaceRows();
        return moving;
    }

    void PlaceRows()
    {
        double offset = Math.Clamp(_offset.Value, 0, Limit);
        RealizeRows(offset);
        if (ScrollMove.Y != -offset) ScrollMove.Y = -offset;
        RefreshEdges();
    }

    internal void RefreshEdges()
    {
        UpdateThumb();
        double height = Scroll.ActualHeight;
        if (height <= 0) return;
        // Keep text and hover in the same fade, only where more lyrics are hidden.
        double fade = Math.Min(EdgeFade, height / 2);
        EdgeMask.EndPoint = new Point(0, height);
        EdgeMask.GradientStops[1].Offset = Math.Clamp(-ScrollMove.Y, 0, fade) / height;
        EdgeMask.GradientStops[2].Offset = 1 - Math.Clamp(Limit + ScrollMove.Y, 0, fade) / height;
    }

    void Scroll_Wheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        ScrollBy(-Math.Sign(e.Delta) * 90);
    }

    internal void ScrollBy(double distance)
    {
        double target = Math.Clamp(_offset.Target + distance, 0, Limit);
        if (target == _offset.Target) return;
        ReleaseWave();
        _manualUntil = Environment.TickCount64 + 5000;
        UpdateFollow();
        _wheelReveal.Stop();
        if (IsVisible) _wheelReveal.Start();
        RefreshChrome();
        _offset.Target = target;
        _loop.Start();
    }

    void Line_Click(object sender, RoutedEventArgs e)
    {
        if (!_canSeek) return;
        _manualUntil = 0;
        UpdateFollow();
        if (((Row)sender).Index == _current) FollowCurrent();
        Seek?.Invoke((TimeSpan)((Button)sender).Tag);
    }

    internal event Action<double>? SeekFraction;
    void SeekRail_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled=true;
        if(!_canSeek || _duration<=TimeSpan.Zero || !SeekRail.IsVisible) return;
        double delta=e.GetPosition(SeekRail).X-_iosPosition.Value;
        _grabOffset=_paintedStyle==KaraokeRailStyle.Ios && Math.Abs(delta)<=KaraokeIosThumb.RestWidth*.5 ? delta : 0;
        if(SeekRail.CaptureMouse()) PreviewRail(e);
    }

    double _fraction, _grabY;
    TimeSpan _duration,_position;
    KaraokeRailStyle? _paintedStyle;
    bool _committingRail;
    double _grabOffset;
    readonly Spring _iosPosition=new(0,400,34);
    FrameLoop? _iosLoop;
    static readonly SolidColorBrush IosRemaining=FrozenRailBrush(46), StandardRemaining=FrozenRailBrush(96);
    static SolidColorBrush FrozenRailBrush(byte alpha)
    {
        var b=new SolidColorBrush(Color.FromArgb(alpha,255,255,255)); b.Freeze(); return b;
    }

    static double Inset(double width) => Math.Min(width*.5,KaraokeIosThumb.RestWidth*.5);
    double InputFraction(double x, double width)
    {
        if(_paintedStyle!=KaraokeRailStyle.Ios) return Math.Clamp(x/width,0,1);
        double inset=Inset(width);
        return Math.Clamp((x-_grabOffset-inset)/Math.Max(1,width-2*inset),0,1);
    }

    void PlaceIos(double x)
    {
        // The entire unplayed track lies under the fill and lens; through the
        // clear lens the real played/unplayed boundary stays visible.
        Played.Width=Math.Clamp(x,0,SeekRail.ActualWidth);
        IosHandleMove.X=x-IosHandle.Width*.5;
    }

    bool StepIos(double dt)
    {
        if(!IsVisible || !Timeline.IsVisible || _paintedStyle!=KaraokeRailStyle.Ios)
        { IosHandle.Stretch(0); return false; }
        bool moving=_iosPosition.Advance(dt);
        PlaceIos(_iosPosition.Value);
        IosHandle.Stretch(moving ? Math.Min(.15,Math.Abs(_iosPosition.Velocity)*.00016) : 0);
        return moving;
    }

    internal void RefreshRailStyle() => PaintRail(_fraction);

    void PaintRail(double fraction)
    {
        double w=SeekRail.ActualWidth;
        _fraction=Math.Clamp(fraction,0,1);
        var style=Settings.KaraokeRailStyle;
        bool md=style==KaraokeRailStyle.Md3, ios=style==KaraokeRailStyle.Ios;
        bool changed=_paintedStyle!=style;
        if (changed)
        {
            _iosLoop?.Stop();
            IosHandle.Stretch(0);
            double h=ios?KaraokeIosThumb.RailHeight:3;
            Played.Height=Remaining.Height=h;
            Canvas.SetTop(Played,(29-h)*.5);
            Canvas.SetTop(Remaining,(29-h)*.5);
            Remaining.Background=ios?IosRemaining:StandardRemaining;
            _paintedStyle=style;
            Handle.SetVisible(md);
            IosHandle.SetVisible(ios);
            IosHandle.SetGrabbed(ios && SeekRail.IsMouseCaptured, animate:false);
        }
        if (ios)
        {
            double inset=Inset(w);
            double target=inset+(w-2*inset)*_fraction;
            RemainingMove.X=0;
            Remaining.Width=w;
            double distance=Math.Abs(_iosPosition.Value-target);
            bool follows=SeekRail.IsMouseCaptured || _iosLoop?.Running==true;
            bool animate=!changed && follows && IsVisible && Timeline.IsVisible && SystemParameters.ClientAreaAnimation &&
                !Settings.Economy && !Settings.GameMode && distance>.15;
            if(animate)
            {
                double far=Math.Clamp((distance/KaraokeIosThumb.LiftWidth-.4)/1.2,0,1);
                _iosPosition.Tune(1400-1000*far,70-32*far);
                _iosPosition.Target=target;
                (_iosLoop??=new FrameLoop(StepIos)).Start();
            }
            else
            {
                _iosLoop?.Stop(); _iosPosition.Snap(target); IosHandle.Stretch(0); PlaceIos(target);
            }
            return;
        }
        double x=md ? Math.Clamp(w*_fraction,1.5,Math.Max(1.5,w-1.5)) : w*_fraction;
        double gap=md?4:0;
        Played.Width=Math.Max(0,x-gap);
        RemainingMove.X=x+gap;
        Remaining.Width=Math.Max(0,w-x-gap);
        if(md) HandleMove.X=x-1.5;

    }

    void UpdateThumb()
    {
        double h=Gutter.ActualHeight;
        bool scrollable=h>0 && Limit>0;
        Gutter.IsHitTestVisible=scrollable;
        GutterTrack.SetVisible(scrollable);
        Thumb.SetVisible(scrollable);
        if(!Gutter.IsHitTestVisible) { if(Gutter.IsMouseCaptured) Gutter.ReleaseMouseCapture(); return; }
        Thumb.Height=Math.Min(h,Math.Max(28,h*Scroll.ActualHeight/ContentHeight));
        ThumbShift.Y=(h-Thumb.Height)*Math.Clamp(-ScrollMove.Y/Limit,0,1);
    }
    void UpdateFollow() => Follow.SetVisible(_manualUntil>0 && _current>=0 && _current<_lines.Length);

    void ResetChrome()
    {
        _wheelReveal.Stop();
        _chromeShown = _keyboardChrome = false;
        HeaderTools.IsHitTestVisible = false;
        Gutter.BeginAnimation(OpacityProperty, null);
        Gutter.Opacity = 0;
    }

    // One animation clock for both the scrollbar and header. Keyboard navigation is
    // independent of pointer hit-testing; a click must not pin the chrome after mouse-out.
    void RefreshChrome()
    {
        bool show = IsVisible && (Gutter.IsMouseOver || Gutter.IsMouseCaptured || HeaderHotspot.IsMouseOver
            || _wheelReveal.IsEnabled || (_keyboardChrome && HeaderTools.IsKeyboardFocusWithin));
        if (show == _chromeShown) return;
        _chromeShown = show;
        HeaderTools.IsHitTestVisible = show;
        Gutter.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(
            Gutter.Opacity,show?1:0,Motion.Ms(SystemParameters.ClientAreaAnimation?(show?135:210):0)));
    }

    void HeaderFocusChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _keyboardChrome = (bool)e.NewValue && InputManager.Current.MostRecentInputDevice is KeyboardDevice;
        RefreshChrome();
    }
    void HeaderKey(object sender, KeyEventArgs e) { _keyboardChrome = true; RefreshChrome(); }
    void HeaderPointer(object sender, MouseButtonEventArgs e) { _keyboardChrome = false; RefreshChrome(); }
    void GutterHover(object sender,MouseEventArgs e) => RefreshChrome();
    void GutterDown(object sender,MouseButtonEventArgs e)
    {
        e.Handled=true;
        double y=e.GetPosition(Gutter).Y-ThumbShift.Y;
        _grabY=y>=0 && y<=Thumb.Height ? y : Thumb.Height/2;
        if(Gutter.CaptureMouse()) { ReleaseWave(); GutterMove(sender,e); }
    }
    void GutterMove(object sender,MouseEventArgs e)
    {
        if(!Gutter.IsMouseCaptured) return;
        e.Handled=true;
        _manualUntil=Environment.TickCount64+5000;
        UpdateFollow();
        double travel=Math.Max(1,Gutter.ActualHeight-Thumb.Height);
        _offset.Snap(Math.Clamp((e.GetPosition(Gutter).Y-_grabY)/travel,0,1)*Limit);
        PlaceRows();
    }
    void GutterUp(object sender,MouseButtonEventArgs e)
    {
        if(!Gutter.IsMouseCaptured) return;
        GutterMove(sender,e);
        Gutter.ReleaseMouseCapture();
    }

    void PreviewRail(MouseEventArgs e) => PreviewRailAt(e.GetPosition(SeekRail).X);

    internal void PreviewRailAt(double x)
    {
        double w=SeekRail.ActualWidth;
        if(!SeekRail.IsMouseCaptured || w<=0) return;
        PaintRail(InputFraction(x,w));
        var at=_duration*_fraction;
        Elapsed.Text=at.TotalHours>=1 ? $"{(int)at.TotalHours}:{at.Minutes:00}:{at.Seconds:00}" : $"{at.Minutes}:{at.Seconds:00}";
        _elapsed=-1;
    }
    void RailMove(object sender,MouseEventArgs e)
    {
        if(!SeekRail.IsMouseCaptured) return;
        e.Handled=true;
        PreviewRail(e);
    }
    void CancelRail()
    {
        if(SeekRail.IsMouseCaptured) SeekRail.ReleaseMouseCapture();
    }
    void RailCaptured(object sender, MouseEventArgs e)
    {
        if(SeekRail.IsMouseCaptured && _paintedStyle==KaraokeRailStyle.Ios)
            IosHandle.SetGrabbed(true);
    }

    void RailLost(object sender,MouseEventArgs e)
    {
        if(SeekRail.IsMouseCaptured) return;
        IosHandle.SetGrabbed(false);
        if(!_committingRail)
        {
            _iosLoop?.Stop(); IosHandle.Stretch(0); _grabOffset=0;
            _movingRail=false;
            UpdateTime(_position,_duration);
        }
    }
    void RailUp(object sender,MouseButtonEventArgs e)
    {
        if(!SeekRail.IsMouseCaptured) return;
        e.Handled=true;
        double x=e.GetPosition(SeekRail).X;
        // A normal release commits once, without flashing the old playback position first.
        PreviewRail(e);
        _committingRail=true;
        try { CancelRail(); }
        finally { _committingRail=false; }
        try { SeekAt(x,SeekRail.ActualWidth); }
        finally { _grabOffset=0; }
    }

    internal void SeekAt(double x,double width)
    {
        if(!_canSeek || width<=0) return;
        SeekFraction?.Invoke(InputFraction(x,width));
        FollowCurrent();
    }

    void Follow_Click(object sender, RoutedEventArgs e)
    {
        if (_keyboardChrome && Follow.IsKeyboardFocused && SyncControls.IsVisible)
            (Later.IsEnabled ? Later : Earlier).Focus();
        FollowCurrent();
    }
    void Back_Click(object sender, RoutedEventArgs e) => Back?.Invoke();
}
