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
    TimeSpan _start;
    TimeSpan? _lineEnd;
    LyricsService.Line[] _lines = [];
    int _current = -1;
    long _manualUntil;
    bool _canSeek, _effects;
    public event Action? Back;
    public event Action<TimeSpan>? Seek;

    public KaraokeView()
    {
        InitializeComponent();
        SeekRail.SizeChanged+=(_,_)=>PaintRail(_fraction);
        Gutter.SizeChanged+=(_,_)=>UpdateThumb();
        Rows.FollowRowMotion = true;
        _loop = new FrameLoop(Step);
        Scroll.SizeChanged += (_, _) => PlaceRows();
        Rows.SizeChanged += (_, _) => RefreshEdges();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { CancelRail(); if(Gutter.IsMouseCaptured) Gutter.ReleaseMouseCapture(); _loop.Stop(); _manualUntil = 0; }
            else
            {
                _snapScroll = true;
                Dispatcher.InvokeAsync(() => { if (IsVisible) FollowCurrent(); }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
        };
    }

    internal void ReleaseRows()
    {
        _movingRail=false;
        CancelRail();
        if(Gutter.IsMouseCaptured) Gutter.ReleaseMouseCapture();
        _loop.Stop();
        ResetWave();
        _current = -1;
        _lines = [];
        ClearRows();
    }

    internal void Update(string name, bool seekable, bool pending, TimeSpan duration,
        TimeSpan at, int current, LyricsService.Line[] lines, TimeSpan? lineEnd = null)
    {
        Track.Text = name;
        Empty.SetVisible(lines.Length == 0);
        Empty.Text = pending ? "Ищу текст…" : "Нет синхронного текста";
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
        Hint.Text = "Вернуться к текущей строке";
        Follow.SetVisible(lines.Length>0 && _manualUntil>0);
        if (current < 0) return;
        _start = lines[current].Time;
        // Only the final sung line uses the player outro estimate. Keep other cue intervals intact.
        _lineEnd = lineEnd ?? (current + 1 < lines.Length
            ? lines[current + 1].Time
            : LyricTiming.EndFor(lines, current, new TrackDuration(duration, DurationOrigin.MediaSession), 0));
        if (lineEnd == null && current + 1 < lines.Length && _lineEnd < _start + TimeSpan.FromMilliseconds(300))
            _lineEnd = _start + TimeSpan.FromMilliseconds(300);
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
        LyricMotion.Highlight(line, (ScaleTransform)line.RenderTransform, active, duration, InactiveOpacity, 0.64);
    }

    internal void FollowCurrent(bool wave = false)
    {
        _manualUntil = 0;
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
        _offset.Target = target;
        _loop.Start();
    }

    void Line_Click(object sender, RoutedEventArgs e)
    {
        if (!_canSeek) return;
        _manualUntil = 0;
        if (((Row)sender).Index == _current) FollowCurrent();
        Seek?.Invoke((TimeSpan)((Button)sender).Tag);
    }

    internal event Action<double>? SeekFraction;
    void SeekRail_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled=true;
        if(_canSeek && SeekRail.CaptureMouse()) { PreviewRail(e); }
    }

    double _fraction, _grabY;
    TimeSpan _duration,_position;
    void PaintRail(double fraction)
    {
        double w=SeekRail.ActualWidth;
        _fraction=Math.Clamp(fraction,0,1);
        bool md=Settings.KaraokeMd3;
        double x=md ? Math.Clamp(w*_fraction,1.5,Math.Max(1.5,w-1.5)) : w*_fraction;
        double gap=md?4:0;
        Played.Width=Math.Max(0,x-gap);
        RemainingMove.X=x+gap;
        Remaining.Width=Math.Max(0,w-x-gap);
        Handle.SetVisible(md);
        HandleMove.X=x-1.5;
    }

    void UpdateThumb()
    {
        double h=Gutter.ActualHeight;
        Gutter.IsHitTestVisible=h>0 && Limit>0;
        if(!Gutter.IsHitTestVisible) { if(Gutter.IsMouseCaptured) Gutter.ReleaseMouseCapture(); return; }
        Thumb.Height=Math.Min(h,Math.Max(28,h*Scroll.ActualHeight/ContentHeight));
        ThumbShift.Y=(h-Thumb.Height)*Math.Clamp(-ScrollMove.Y/Limit,0,1);
    }
    void GutterHover(object sender,MouseEventArgs e)
    {
        bool show=Gutter.IsMouseOver || Gutter.IsMouseCaptured;
        Gutter.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(
            Gutter.Opacity,show?1:0,Motion.Ms(SystemParameters.ClientAreaAnimation?(show?135:210):0)));
    }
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

    void PreviewRail(MouseEventArgs e)
    {
        double w=SeekRail.ActualWidth;
        if(w<=0) return;
        PaintRail(e.GetPosition(SeekRail).X/w);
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
    void RailLost(object sender,MouseEventArgs e)
    {
        if(!SeekRail.IsMouseCaptured) UpdateTime(_position,_duration);
    }
    void RailUp(object sender,MouseButtonEventArgs e)
    {
        if(!SeekRail.IsMouseCaptured) return;
        e.Handled=true;
        double x=e.GetPosition(SeekRail).X;
        CancelRail();
        SeekAt(x,SeekRail.ActualWidth);
    }

    internal void SeekAt(double x,double width)
    {
        if(!_canSeek || width<=0) return;
        SeekFraction?.Invoke(Math.Clamp(x/width,0,1));
        FollowCurrent();
    }

    void Follow_Click(object sender, RoutedEventArgs e) => FollowCurrent();
    void Back_Click(object sender, RoutedEventArgs e) => Back?.Invoke();
}
