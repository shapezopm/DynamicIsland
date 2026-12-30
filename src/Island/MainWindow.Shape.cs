using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland;

public partial class MainWindow
{
    const double MinPillSize = 24;
    const double MinScale = 0.01;
    const double OffscreenMargin = 30;
    const double PressedScale = 0.93, PressedOpenScale = 0.975, HoverScale = 1.07;
    const double BubbleGap = 7;
    const double BubbleTuckFactor = 1.6;
    const double BubbleVisibleSplit = 0.01, BubbleClickableSplit = 0.75, DetachedBubbleClickableOpacity = 0.3;
    const double RecordBubbleWidth = 78, TimerBubbleWidth = 78, ShelfBubbleWidth = 54;
    const double BubbleOverlap = 11, AlarmBubbleWidth = 86, StopwatchBubbleWidth = 86;
    const double InlineTimerWidth = 64, InlineAlarmWidth = 64, InlineStopwatchWidth = 64;
    const double InlineClockEndInset = 7, InlineClockSegmentGap = 7;
    const double RailEdgePadding = 12;
    const double ShelfBubblePadding = 13, ShelfBubblePaddingWithTimer = 10;
    const double MinViewScale = 0.5, MaxViewScale = 1.15;
    const double CacheScaleTolerance = 0.001;
    static readonly TimeSpan GlassTime = TimeSpan.FromMilliseconds(300);

    readonly Spring _width = new(34), _height = new(34), _radius = new(17);
    readonly Spring _scale = new(1, 320, 20), _offsetY = new(0, 260, 26), _leanX = new(0);
    readonly Spring _userScale = new(Settings.Scale / 100.0, 240, 26), _topGap = new(Settings.Gap, 240, 26);
    readonly Spring _bubbleSplit = new(0), _bubbleScale = new(1, 320, 20), _bubbleBelow = new(0, 300, 30);
    readonly Spring _leftClockSplit = new(0), _leftClockScale = new(1, 320, 20);
    readonly Spring _lyricSnapX = new(0, 200, 28), _lyricSnapY = new(0, 200, 28);
    readonly Spring _bubbleRecord = new(0, 260, 24), _bubbleTimer = new(0, 260, 24), _bubbleShelf = new(0, 260, 24), _shelfBubbleWidth = new(ShelfBubbleWidth, 260, 24);
    readonly Spring _bubbleAlarm = new(0, 260, 24), _bubbleStopwatch = new(0, 260, 24);
    readonly Spring _inlineClockWidth = new(0, 260, 24);
    readonly record struct BubbleHit(Panel Panel, double Left, double Right);
    readonly List<BubbleHit> _bubbleHits = new(6);
    readonly List<BubbleHit> _inlineClockHits = new(3);
    bool _clockRailTransition;
    double _bubbleOutlineOpacity = 1;
    bool _bubbleOutlineDetached;
    readonly FrameLoop _shapeLoop;
    readonly Glass _glass;
    readonly Spring[] _springs;
    Rect _clipRect = Rect.Empty;
    double _clipRadius;
    bool _morphing;
    bool _shapeDirty;
    bool _simplifiedAnimationEffects;
    int _lateShapeFrames;
    readonly DelayedAction _restoreAnimationEffects;

    void ObservePlayerFrame(double elapsed)
    {
        if (!_shapeLoop.Running && MediaBigView.IsVisible) ObserveShapeFrame(elapsed);
    }

    void ObserveShapeFrame(double elapsed)
    {
        bool playerUnderTest = _adaptivePlayerEffects && MediaBigView.IsVisible;
        if (elapsed < (playerUnderTest ? 0.036 : 0.045))
        {
            _lateShapeFrames = 0;
            return;
        }
        if (++_lateShapeFrames < 2 && elapsed < (playerUnderTest ? 0.055 : 0.120) && !_simplifiedAnimationEffects) return;
        _restoreAnimationEffects.Start(TimeSpan.FromMilliseconds(1400));
        if (_simplifiedAnimationEffects) return;

        _simplifiedAnimationEffects = true;
    }

    void RestoreAnimationEffects()
    {
        _lateShapeFrames = 0;
        _simplifiedAnimationEffects = false;
    }

    // Keep the horizontal anchor and both activity rails fixed. Only resize
    // the layered surface vertically, in steps, never on every spring tick.
    readonly DelayedAction _shrinkBuffer;
    internal static double BufferHeight(double pillHeight, double userScale)
    {
        // Keep the surface stable between expanded views. In recovery mode
        // even compact transitions keep the same native window size.
        if (!App.RenderRecovery && pillHeight <= CompactMaxHeight) return 160;
        double scale = App.RenderRecovery ? LargestScale / 100d :
            Math.Clamp(Math.Ceiling(userScale * 10) / 10, 1, LargestScale / 100d);
        return Math.Ceiling(622 * scale + LargestGap);
    }

    void ShrinkBuffer()
    {
        if (_morphing || _grab != Grab.None || EdgeZone.IsMouseCaptured) return;
        double height = BufferHeight(Math.Max(_height.Value, _height.Target), Math.Max(_userScale.Value, _userScale.Target));
        if (_dockSide==0 && Height > height) Height = height;
    }

    bool HideComposition => (HiddenByFullscreen || _sentAway || _atEdge) && !_ringing;

    void UpdateTargets()
    {
        PillShape shape = ShapeOf(_view);
        bool compact = shape.Height < CompactMaxHeight;
        bool detachedVoice = _grabSurface == DiscordDetachedVoice;
        double pull = RubberBand(_pull, MaxPull);
        double lean = detachedVoice ? 0 : Math.Sign(_leanDrag) * RubberBand(Math.Abs(_leanDrag), MaxLean);
        bool dragging = !detachedVoice && _grab is (Grab.Pull or Grab.Lean);
        _callVoiceLean.Target = detachedVoice ? Math.Sign(_leanDrag) * RubberBand(Math.Abs(_leanDrag), MaxCallVoiceLean) : 0;
        UpdateBubbleTargets(compact);
        _width.Target = shape.Width + pull * PullWidening + Math.Abs(lean) * LeanStretch;
        _height.Target = shape.Height + pull;
        double buffer = BufferHeight(_height.Target, Math.Max(_userScale.Value, _userScale.Target));
        if (buffer > Height) Height = buffer;
        _radius.Target = shape.Radius + pull * PullRounding;
        _leanX.Target = lean;
        if (TryGetMediaSpot(_view, out MediaSpot spot))
        {
            _coverLeft.Target = spot.CoverLeft;
            _coverTop.Target = spot.CoverTop + pull / 2;
            _barsCenterY.Target = spot.BarsCenterY + pull / 2;
            AimCoverAtWholePixels(spot, shape.Width, _inlineClockWidth.Target);
        }
        if (dragging) TuneDragSprings(true);
        UpdateEdge();
        _offsetY.Target = HideComposition ? Math.Min(_offsetY.Target,-(shape.Height + OffscreenMargin + Settings.Gap * 100.0 / Settings.Scale)) : 0;
        bool inline = Settings.ClockActivitiesInline;
        bool pressShape = _pressed && _pressedCoverView is null || inline && _pressedBubble == InlineClockRail;
        bool hoverShape = !GlassSession.Active && (_hovered || inline && _inlineClockHovered);
        _scale.Target = dragging ? 1 : pressShape ? (compact ? PressedScale : PressedOpenScale) : hoverShape && compact ? HoverScale : 1;
        _bubbleScale.Target = _pressedBubble == Bubble ? PressedScale : _bubbleHovered && !GlassSession.Active ? HoverScale : 1;
        _leftClockScale.Target = !ClockRailOnLeft ? 1
            : _pressedBubble == InlineClockRail ? PressedScale : _inlineClockHovered && !GlassSession.Active ? HoverScale : 1;
        _callVoiceScale.Target = detachedVoice && _grab == Grab.Lean ? 1 : _callVoicePressed ? PressedScale : _callVoiceHovered && !GlassSession.Active ? HoverScale : 1;
        StartShapeLoop();
    }

    void UpdateBubbleTargets(bool compact)
    {
        SyncMiniBubble(MiniWeatherReport());
        bool record = !MovedAway(Role.Record) && _obs.Recording && _view != View.Record;
        bool timer = !MovedAway(Role.Timer) && _countdown.IsActive && _view != View.Timer;
        bool alarm = _nextClockAlarm is not null && _view != View.AlarmCompact;
        bool stopwatch = ClockStopwatchInIsland && _view != View.StopwatchCompact;
        bool shelf = ShowShelfCount || ShowSeparateWeather;
        bool inline = Settings.ClockActivitiesInline;
        bool left = ClockRailOnLeft;
        bool hasClock = timer || alarm || stopwatch;
        if (inline)
        {
            TimerView.Width = CompactClockBaseWidth(View.Timer);
            AlarmCompactView.Width = CompactClockBaseWidth(View.AlarmCompact);
            StopwatchCompactView.Width = CompactClockBaseWidth(View.StopwatchCompact);
        }
        MoveClockSegments(inline || left ? InlineClockBody : BubbleBody);
        _inlineClockWidth.Target = compact && inline ? InlineClockWidth(timer, alarm, stopwatch) : 0;
        bool split = compact && (record || shelf || !inline && !left && hasClock);
        _bubbleSplit.Target = split ? 1 : 0;
        _leftClockSplit.Target = compact && left && hasClock ? 1 : 0;
        if (compact) _bubbleSplit.Tune(140, 17);
        else _bubbleSplit.Tune(300, 30);
        _leftClockSplit.Tune(_bubbleSplit.Stiffness, _bubbleSplit.Damping);
        _callVoiceSplit.Tune(_bubbleSplit.Stiffness, _bubbleSplit.Damping);
        if (!compact) return;

        _bubbleRecord.Target = record ? 1 : 0;
        _bubbleTimer.Target = timer ? 1 : 0;
        _bubbleAlarm.Target = alarm ? 1 : 0;
        _bubbleStopwatch.Target = stopwatch ? 1 : 0;
        _bubbleShelf.Target = shelf ? 1 : 0;
        if (shelf) _shelfBubbleWidth.Target = MeasureShelfBubble();
        _bubbleBelow.Target = !inline && !left && hasClock && Settings.ClockActivityPlacement == 1 ? 1 : 0;
        if (!inline && (left ? _leftClockSplit.Value : _bubbleSplit.Value) < BarelyVisible)
        {
            _bubbleTimer.Snap(_bubbleTimer.Target);
            _bubbleAlarm.Snap(_bubbleAlarm.Target);
            _bubbleStopwatch.Snap(_bubbleStopwatch.Target);
        }
        if (_bubbleSplit.Value < BarelyVisible)
        {
            _bubbleBelow.Snap(_bubbleBelow.Target);
            _bubbleRecord.Snap(_bubbleRecord.Target);
            _bubbleShelf.Snap(_bubbleShelf.Target);
            _shelfBubbleWidth.Snap(_shelfBubbleWidth.Target);
        }
    }

    static double RubberBand(double distance, double limit) => limit * (1 - 1 / (distance * DragFollow / limit + 1));

    void TuneDragSprings(bool tight)
    {
        (double stiffness, double damping) = tight ? (900.0, 60.0) : (300.0, 21.0);
        _width.Tune(stiffness, damping);
        _height.Tune(stiffness, damping);
        foreach (Spring spring in _spotSprings) spring.Tune(stiffness, damping);
        _radius.Tune(tight ? 900 : 300, tight ? 60 : 30);
        _leanX.Tune(tight ? 900 : 230, tight ? 60 : 15);
    }

    bool ShowShelfCount => Settings.ShelfEnabled && _shelf.Items.Count > 0 && !_shelfBubbleHidden;
    bool ShowSeparateWeather => !MovedAway(Role.Weather) && Settings.MiniWeatherSeparate && Settings.MiniComponents.HasFlag(MiniComponent.Weather) && MiniWeatherReport() is not null;

    double MeasureShelfBubble()
    {
        BubbleShelf.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Max(ShelfBubbleWidth, BubbleShelf.DesiredSize.Width - BubbleShelf.Margin.Right + 2 * ShelfBubblePadding);
    }

    void StartShapeLoop()
    {
        _shapeDirty = true;
        _shapeLoop.Start();
    }

    bool AdvanceShape(double dt)
    {
        bool scrollChanged = false;
        bool sceneMoving = false, sceneChanged = false, weatherMoving = false, listMoving = false, weatherChanged = false;

        double morphDt = dt;
        if (_rootMenuMorphElapsed < RootMenuMorphSeconds)
        {
            double before = _rootMenuMorphElapsed / RootMenuMorphSeconds;
            _rootMenuMorphElapsed = Math.Min(_rootMenuMorphElapsed + dt, RootMenuMorphSeconds);
            double after = _rootMenuMorphElapsed / RootMenuMorphSeconds;
            // Delay the contour by the same amount as the menu fade while keeping the existing spring curve.
            morphDt -= (Smooth(after) - Smooth(before)) * RootMenuExtraMs / 1000;
        }
        if (!SystemParameters.ClientAreaAnimation)
        {
            _weatherScroll.Snap(_weatherScroll.Target);
            _weatherDaysScroll.Snap(_weatherDaysScroll.Target);
        }
        foreach (Spring spring in _springs)
        {
            if (spring.Value == spring.Target && spring.Velocity == 0) continue;
            bool weather = ReferenceEquals(spring, _weatherScroll)
                || ReferenceEquals(spring, _weatherDaysScroll)
                || ReferenceEquals(spring, _weatherPageSpring);
            if (weather) weatherChanged = true;
            else if (spring == _lookScroll || spring == _holidayScroll || spring == _updateNotesScroll || spring == _shelfScroll)
                scrollChanged = true;
            else sceneChanged = true;
            bool morphSpring = morphDt != dt && (spring == _width || spring == _height || spring == _radius || _spotSprings.Contains(spring));
            bool active = spring.Advance(morphSpring ? morphDt : dt);
            // A sub-pixel tail should not keep rerasterizing the entire glass outline.
            if (active && (spring == _width || spring == _height || spring == _radius)
                && Math.Abs(spring.Value - spring.Target) < .06 && Math.Abs(spring.Velocity) < .9)
            {
                spring.Snap(spring.Target);
                active = false;
            }
            if (weather) weatherMoving |= active;
            else sceneMoving |= active;
        }
        foreach (var (viewer, spring) in _smoothLists)
        {
            if (!viewer.IsVisible) { spring.Snap(viewer.VerticalOffset); continue; }
            if (!(Math.Abs(spring.Value - spring.Target) < 0.005 && Math.Abs(spring.Velocity) < 0.05))
            {
                listMoving |= spring.Advance(dt);
                viewer.ScrollToVerticalOffset(Math.Clamp(spring.Value, 0, viewer.ScrollableHeight));
            }
        }
        bool moving = sceneMoving || weatherMoving || listMoving;
        bool redrawShape = _shapeDirty || sceneChanged || _morphing;
        _shapeDirty = false;
        if (redrawShape) ApplyShape();
        else
        {
            // Moving page content does not change the outline, shadow or glass.
            if (scrollChanged || _lookLayoutDirty)
            {
                ApplyLookScroll();
                ApplyShelfScroll();
                ApplyUpdateNotesScroll();
            }
            if (weatherChanged || _weatherPageOverlay is not null)
            {
                ApplyWeatherScroll();
                ApplyWeatherPageTransition();
            }
        }
        _lookLayoutDirty = false;
        // ApplyShape may extend the hidden target for a detached activity rail.
        // Keep the existing frame loop alive until that one spring also rests.
        moving |= _offsetY.Value!=_offsetY.Target;
        if (!moving)
        {
            EndMorph();
            if (Height > BufferHeight(_height.Target, _userScale.Target))
                _shrinkBuffer.Schedule(TimeSpan.FromMilliseconds(850));
        }
        return moving || IsLyricSettling;
    }

    void ApplyShape()
    {
        double inlineWidth = Math.Max(0, _inlineClockWidth.Value);
        double contentWidth = Math.Max(_width.Value, MinPillSize);
        double w = contentWidth + inlineWidth, h = Math.Max(_height.Value, MinPillSize);
        double r = Math.Clamp(_radius.Value, 0, Math.Min(w, h) / 2);
        var pill = new Rect((HostWidth - w) / 2, 0, w, h);
        double scale = Math.Max(_scale.Value, MinScale), size = Math.Max(_userScale.Value, MinScale);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;

        if (pill != _clipRect || r != _clipRadius)
        {
            _clipRect = pill;
            _clipRadius = r;
            Pill.Clip = Host.Clip = Shared.Clip = Squircle.Of(pill, r);
        }

        var contentPill = new Rect(pill.Left, pill.Top, contentWidth, h);
        if (_view == View.Qr) UpdateQrReveal(h);
        if (_view is View.Media or View.MediaBig || Shared.IsVisible) FitMediaViews(contentPill.Width, h);
        if (_morphing) FitViews(w, h);
        if (_view==View.Welcome && _peeking) FitGuidePlayer(contentPill.Width,h);
        ShiftCompactClockContent(inlineWidth);
        ApplyShelfScroll();
        if (LoadedPage(View.Weather) && WeatherView.IsVisible) ApplyWeatherScroll();
        ApplyWeatherPageTransition();
        ApplyLookScroll();
        ApplyUpdateNotesScroll();
        if (_volumeOvershoot.Value != 0 || VolStretch.ScaleX != 1) StretchVolumeBar();
        if (_brightnessOvershoot.Value != 0 || BrightStretch.ScaleX != 1) StretchBrightnessBar();

        IslandScale.ScaleX = IslandScale.ScaleY = scale;
        if (Shared.Visibility == Visibility.Visible) PlaceCoverAndBars(contentPill);
        Rect leftClock = PlaceClockRail(pill, r, contentPill.Right, inlineWidth, scale, out double leftClockOpacity);
        Rect voice = PlaceDetachedDiscordVoice(pill, r, scale);
        Rect bubble = PlaceBubble(pill, r, scale, voice);
        double lean = _leanX.Value;
        Rect occupied = Rect.Union(Rect.Union(pill, bubble), Rect.Union(voice, leftClock));
        double tangent = _dockSide>=2?Math.Min(Height,ScreenHeight):Math.Min(Width,ScreenWidth);
        double depth = _dockSide>=2?Math.Min(Width,ScreenWidth):Math.Min(Height,ScreenHeight);
        if (!bubble.IsEmpty || !leftClock.IsEmpty || inlineWidth > 0)
            (size, lean) = FitClockRail(occupied, scale, size, lean, tangent);
        // Keep configured scale intact; only constrain the physical pose if a
        // narrow/portrait display would otherwise clip it.
        size = Math.Max(MinScale,Math.Min(size,Math.Min(tangent/(occupied.Width*scale+2*RailEdgePadding),
            Math.Max(1,depth-_topGap.Value-8)/(occupied.Height*scale))));

        RootSize.ScaleX = RootSize.ScaleY = size;
        // The outermost edge is anchored by ApplyDock, so the complete occupied
        // depth (including a below rail) must travel outside the host. Incorporate
        // actual effective scale/gap for narrow displays and inverted docks.
        // Quantize the target to a whole logical DIP to avoid subpixel churn.
        if (HideComposition)
            _offsetY.Target = -Math.Ceiling(occupied.Height*scale + OffscreenMargin + _topGap.Value/size);
        PlaceEdge();
        RootMove.Y = _offsetY.Value + _topGap.Value / size;
        double pixels = Math.Max(size * dpi, MinScale);
        RootLean.X = Math.Round(lean * pixels) / pixels;
        ApplyDock(occupied,scale,size);
        SharpenLyricCache(dpi);

        Body.SetShape(pill, r, bubble, voice, _bubbleOutlineOpacity, _bubbleOutlineDetached, leftClock, leftClockOpacity, Pill.Clip);
        SyncHoliday();
        CutGlass(dpi);
    }

    void SharpenLyricCache(double dpi)
    {
        double sharp = Math.Max(_userScale.Target, MinScale) * dpi;
        if (Math.Abs(_lyricCache.RenderAtScale - sharp) > CacheScaleTolerance) _lyricCache.RenderAtScale = sharp;
        AimLyricAtWholePixels(dpi);
    }

    bool IsLyricSettling => _lyricSnapX.Value != _lyricSnapX.Target || _lyricSnapY.Value != _lyricSnapY.Target;

    void AimLyricAtWholePixels(double dpi)
    {
        if (_view == View.Media && LyricBox.IsVisible && Root.TransformToAncestor(this) is Transform place)
        {
            Point inIsland = LyricBox.TranslatePoint(new Point(-LyricSnap.X, -LyricSnap.Y), Island);
            Matrix toWindow = place.Value;
            Point unscaled = toWindow.Transform(inIsland + VisualTreeHelper.GetOffset(Island));
            if(toWindow.HasInverse)
            {
                Vector delta=new(Math.Round(unscaled.X*dpi)/dpi-unscaled.X,Math.Round(unscaled.Y*dpi)/dpi-unscaled.Y);
                toWindow.Invert();
                var local=toWindow.Transform(delta);
                _lyricSnapX.Target=local.X;
                _lyricSnapY.Target=local.Y;
            }
        }
        LyricSnap.X = _lyricSnapX.Value;
        LyricSnap.Y = _lyricSnapY.Value;
    }

    void CutGlass(double dpi)
    {
        if (!_glass.IsOn || Body.TransformToAncestor(this) is not Transform place) return;
        Matrix toPixels = place.Value;
        toPixels.Scale(dpi, dpi);
        _glass.Cut(Body.PillInside, Body.BubbleInside, Body.OppositeBubbleInside, Body.ClockRailInside, toPixels);
    }

    void SyncGlass(bool animate)
    {
        if (Settings.GlassEnabled)
        {
            _glass.Show();
            Reshape();
        }
        TimeSpan transition = animate ? GlassTime : TimeSpan.Zero;
        Body.Thin(Settings.GlassEnabled, transition, HideGlassOnceCovered);
    }

    void HideGlassOnceCovered()
    {
        if (Settings.GlassEnabled || GlassSession.NativeGlass || !_glass.IsOn) return;
        _glass.Hide();
        Reshape();
    }

    void Reshape()
    {
        _clipRect = Rect.Empty;
        ApplyShape();
    }

    double VisibleBubbleSplit(double split, double pillHeight) => ShowsVoice
        ? split * Math.Clamp((CompactMaxHeight + 10 - pillHeight) / 10, 0, 1) : split;

    static double BubbleContentOpacity(double split) => Math.Clamp(split * 4 - 3, 0, 1);

    static Rect SideBubbleShape(Rect pill, double radius, double pillScale, double width, double height,
        double sideScale, double split, bool left, out double offset)
    {
        double tuck = Math.Max(radius - height / 2, 0) * BubbleTuckFactor * (1 - Math.Clamp(split, 0, 1)) * pillScale;
        double position = pill.Width * pillScale / 2 + (BubbleGap + width) * split - width - tuck;
        if (left) position = -position - width * sideScale;
        offset = position + width / 2;
        return new Rect(pill.Left + pill.Width / 2 + position / pillScale, 0,
            width * sideScale / pillScale, height * sideScale / pillScale);
    }

    static (double Scale, double Shift) FitClockRail(Rect occupied, double pillScale,
        double requestedScale, double lean, double viewport)
    {
        double size = Math.Max(MinScale, Math.Min(requestedScale, viewport / (occupied.Width * pillScale + 2 * RailEdgePadding)));
        double half = Math.Max(0, viewport / (2 * size) - RailEdgePadding);
        double left = (occupied.Left - HostWidth / 2) * pillScale;
        double right = (occupied.Right - HostWidth / 2) * pillScale;
        double minimum = -half - left;
        return (size, Math.Clamp(lean, minimum, Math.Max(minimum, half - right)));
    }

    static bool IsExpandedClock(View view) =>
        view is View.ClockAlarm or View.TimerBig or View.TimerSet or View.ClockStopwatch or View.ClockSettings;

    static bool ClockRailOnLeft => !Settings.ClockActivitiesInline && Settings.ClockActivityPlacement == 0;

    static double ClockAlarmBubbleWidth => Settings.Clock24Hour ? AlarmBubbleWidth : AlarmBubbleWidth + 24;

    static bool AlarmTimeHasSeconds(string text) => text.IndexOf(':') != text.LastIndexOf(':');

    double TightAlarmWidth => InlineAlarmWidth + (AlarmTimeHasSeconds(BubbleAlarmText.Text) ? 16 : 0)
        + (Settings.Clock24Hour ? 0 : 24);
    double TightStopwatchWidth => InlineStopwatchWidth + (BubbleStopwatchText.Text.Length > 5 ? 20 : 0);

    double CompactClockBaseWidth(View view)
    {
        bool sharesPill = view != View.Timer && !MovedAway(Role.Timer) && _countdown.IsActive
            || view != View.AlarmCompact && _nextClockAlarm is not null
            || view != View.StopwatchCompact && ClockStopwatchInIsland;
        if (!sharesPill) return PillShapes[view].Width;

        return 8 + (view switch
        {
            View.Timer => InlineTimerWidth,
            View.AlarmCompact => TightAlarmWidth,
            _ => TightStopwatchWidth,
        });
    }

    static double InlineSegmentWidth(Grid segment)
    {
        UIElement content = segment.Children[0];
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Ceiling(content.DesiredSize.Width);
    }

    double InlineClockWidth(bool timer, bool alarm, bool stopwatch)
    {
        int count = (timer ? 1 : 0) + (alarm ? 1 : 0) + (stopwatch ? 1 : 0);
        if (count == 0) return 0;
        return (timer ? InlineSegmentWidth(BubbleTimer) : 0)
            + (alarm ? InlineSegmentWidth(BubbleAlarm) : 0)
            + (stopwatch ? InlineSegmentWidth(BubbleStopwatch) : 0)
            + InlineClockSegmentGap * (count - 1) + InlineClockEndInset + InlineClockRail.Padding.Left;
    }

    void MoveClockSegments(Grid host)
    {
        if (BubbleTimer.Parent is not Grid previous || previous == host) return;
        int index = host == BubbleBody ? 1 : 0;
        foreach (FrameworkElement segment in new[] { BubbleTimer, BubbleAlarm, BubbleStopwatch })
        {
            previous.Children.Remove(segment);
            host.Children.Insert(index++, segment);
        }
    }

    void ShiftCompactClockContent(double width)
    {
        foreach (FrameworkElement view in _views.Values)
        {
            if (view.Visibility == Visibility.Visible && view.Height < CompactMaxHeight)
                ((TranslateTransform)((TransformGroup)view.RenderTransform).Children[3]).X = -width / 2;
        }
    }

    Rect PlaceClockRail(Rect pill, double radius, double inlineStart, double inlineWidth, double scale, out double opacity)
    {
        bool inline = Settings.ClockActivitiesInline;
        opacity = inline ? 1 : Math.Clamp(VisibleBubbleSplit(_leftClockSplit.Value, pill.Height), 0, 1);
        bool visible = inline ? inlineWidth > 1 && pill.Height < CompactMaxHeight
            : ClockRailOnLeft && opacity > BubbleVisibleSplit;
        InlineClockRail.SetVisible(visible);
        _inlineClockHits.Clear();
        if (!visible) return Rect.Empty;

        bool interactive = inline || _leftClockSplit.Target > 0 && opacity > DetachedBubbleClickableOpacity
            && !IsExpandedClock(_view);
        double used = 0, presence = 0;
        PlaceClockSegments(ref used, ref presence, interactive ? _inlineClockHits : null, tight: inline);
        InlineClockRail.IsHitTestVisible = _inlineClockHits.Count > 0;
        InlineClockRail.Opacity = opacity;
        if (inline)
        {
            InlineClockRail.Width = inlineWidth;
            InlineClockScale.ScaleX = InlineClockScale.ScaleY = scale;
            InlineClockMove.X = (inlineStart - HostWidth / 2) * scale + inlineWidth / 2;
            return Rect.Empty;
        }

        double width = Math.Max(used, InlineClockRail.Height);
        double railScale = Math.Max(_leftClockScale.Value, MinScale);
        InlineClockRail.Width = width;
        InlineClockScale.ScaleX = InlineClockScale.ScaleY = railScale;
        Rect shape = SideBubbleShape(pill, radius, scale, width, InlineClockRail.Height, railScale, 1, left: true, out double offset);
        InlineClockMove.X = offset;
        return shape;
    }

    Rect PlaceBubble(Rect pill, double r, double scale, Rect voice)
    {
        double split = VisibleBubbleSplit(_bubbleSplit.Value, pill.Height);
        bool clockOnLeft = ClockRailOnLeft;
        double below = clockOnLeft ? 0 : Math.Clamp(_bubbleBelow.Value, 0, 1);
        bool transitioning = _clockRailTransition || IsExpandedClock(_view);
        bool hasDetachedClocks = !Settings.ClockActivitiesInline && !clockOnLeft
            && (_bubbleTimer.Value > BubbleVisibleSplit || _bubbleAlarm.Value > BubbleVisibleSplit || _bubbleStopwatch.Value > BubbleVisibleSplit);
        _bubbleOutlineDetached = transitioning || hasDetachedClocks || clockOnLeft && BubbleWeather.Visibility == Visibility.Visible;
        double bottomFade = Math.Clamp((Bubble.Height * scale + BubbleGap - pill.Height * scale) / BubbleGap, 0, 1);
        double opacity = Math.Clamp(split, 0, 1);
        if (_bubbleOutlineDetached && below > 0.95)
            opacity *= bottomFade;
        _bubbleOutlineOpacity = _bubbleOutlineDetached ? opacity : 1;
        bool apart = (_bubbleOutlineDetached ? opacity : split) > BubbleVisibleSplit;
        Bubble.SetVisible(apart);
        bool interactive = apart && _bubbleSplit.Target > 0 && !IsExpandedClock(_view)
            && (_bubbleOutlineDetached ? opacity > DetachedBubbleClickableOpacity : split > BubbleClickableSplit);
        _bubbleHits.Clear();
        if (!apart)
        {
            Bubble.IsHitTestVisible = false;
            return Rect.Empty;
        }

        double width = 0, presence = 0;
        var hits = interactive ? _bubbleHits : null;
        PlaceBubbleSegment(BubbleRecord, _bubbleRecord, RecordBubbleWidth, Panel.Record, ref width, ref presence, hits);
        if (!Settings.ClockActivitiesInline && !clockOnLeft) PlaceClockSegments(ref width, ref presence, hits);
        double beforeShelf = presence;
        double shelfWidth = _shelfBubbleWidth.Value;
        double shelfStart = PlaceBubbleSegment(BubbleShelfSegment, _bubbleShelf, shelfWidth, Panel.None, ref width, ref presence, null);
        if (interactive && _bubbleShelf.Target > 0 && BubbleShelfSegment.Opacity > 0.5)
        {
            if (ShowSeparateWeather && ShowShelfCount)
            {
                double boundary = Math.Clamp(BubbleWeather.DesiredSize.Width + ShelfBubblePadding - BubbleWeather.Margin.Right / 2, 0, shelfWidth);
                _bubbleHits.Add(new(Panel.Weather, shelfStart, shelfStart + boundary));
                _bubbleHits.Add(new(Panel.Shelf, shelfStart + boundary, shelfStart + shelfWidth));
            }
            else _bubbleHits.Add(new(ShowSeparateWeather ? Panel.Weather : Panel.Shelf, shelfStart, shelfStart + shelfWidth));
        }
        Bubble.IsHitTestVisible = _bubbleHits.Count > 0;
        BubbleShelf.Margin = new Thickness(0, 0, ShelfBubblePadding + (ShelfBubblePaddingWithTimer - ShelfBubblePadding)
            * beforeShelf, 0);

        double wide = Math.Max(width, Bubble.Height);
        Bubble.Width = wide;
        double bubble = Math.Max(_bubbleScale.Value, MinScale);
        BubbleScale.ScaleX = BubbleScale.ScaleY = bubble;
        BubbleBody.Opacity = _bubbleOutlineDetached ? opacity : BubbleContentOpacity(split);
        double separation = _bubbleOutlineDetached ? 1 : split;
        Rect shape = SideBubbleShape(pill, r, scale, wide, Bubble.Height, bubble, separation, left: false, out double offset);
        // The Discord bubble stays on the right, ahead of the activity rail when they share that side.
        double voiceLead = voice.IsEmpty ? 0 : Math.Max(0, voice.Right - pill.Right) * scale * separation;
        double lowerRest = Math.Min(pill.Height, Bubble.Height) * scale + BubbleGap;
        if (transitioning) below = below > 0.95 ? 1 : 0;
        BubbleMove.X = (offset + voiceLead) * (1 - below);
        BubbleMove.Y = lowerRest * below;
        shape.Offset((BubbleMove.X - offset) / scale, BubbleMove.Y / scale);
        return shape;
    }

    void PlaceClockSegments(ref double width, ref double presence, List<BubbleHit>? hits, bool tight = false)
    {
        double overlap = tight ? -InlineClockSegmentGap : BubbleOverlap;
        PlaceBubbleSegment(BubbleTimer, _bubbleTimer, tight ? InlineSegmentWidth(BubbleTimer) : TimerBubbleWidth,
            Panel.Timer, ref width, ref presence, hits, overlap);
        PlaceBubbleSegment(BubbleAlarm, _bubbleAlarm, tight ? InlineSegmentWidth(BubbleAlarm) : ClockAlarmBubbleWidth,
            Panel.ClockAlarm, ref width, ref presence, hits, overlap);
        PlaceBubbleSegment(BubbleStopwatch, _bubbleStopwatch, tight ? InlineSegmentWidth(BubbleStopwatch) : StopwatchBubbleWidth,
            Panel.ClockStopwatch, ref width, ref presence, hits, overlap);
    }

    static double PlaceBubbleSegment(FrameworkElement element, Spring spring, double segmentWidth, Panel panel,
        ref double width, ref double presence, List<BubbleHit>? hits, double overlap = BubbleOverlap)
    {
        double amount = Math.Clamp(spring.Value, 0, 1);
        double start = width - overlap * presence * amount;
        element.Opacity = Math.Clamp(amount * 2 - 1, 0, 1);
        element.Width = segmentWidth;
        element.Margin = new Thickness(start, 0, 0, 0);
        width = start + segmentWidth * amount;
        presence += (1 - presence) * amount;
        if (spring.Target > 0 && element.Opacity > 0.5)
            hits?.Add(new(panel, start, start + segmentWidth));
        return start;
    }

    Panel InlineClockPanelAt(double x) => HitBubblePanel(x, _inlineClockHits);

    Panel BubblePanelAt(double x) => HitBubblePanel(x, _bubbleHits);

    static Panel HitBubblePanel(double x, List<BubbleHit> hits)
    {
        Panel selected = Panel.None;
        double closest = double.PositiveInfinity;
        foreach (BubbleHit hit in hits)
        {
            if (x < hit.Left || x >= hit.Right) continue;
            double distance = Math.Abs(x - (hit.Left + hit.Right) / 2);
            if (distance >= closest) continue;
            selected = hit.Panel;
            closest = distance;
        }
        return selected;
    }

    void FitViews(double w, double h)
    {
        foreach (var (kind, view) in _views)
        {
            if (view.Visibility != Visibility.Visible) continue;
            double height = double.IsNaN(view.Height) ? ShapeOf(kind).Height : view.Height;
            FitView(view, Math.Clamp(Math.Min(w / view.Width, h / height), MinViewScale, MaxViewScale), (h - height) / 2);
        }
    }

    static void FitView(FrameworkElement view, double scale, double offsetY)
    {
        ScaleTransform fit = FitScaleOf(view);
        fit.ScaleX = fit.ScaleY = scale;
        OffsetOf(view).Y = offsetY;
    }

    void EndMorph()
    {
        if (!_morphing || _grab == Grab.Pull) return;
        _morphing = false;
        _clockRailTransition = false;
        _rootMenuMorphElapsed = RootMenuMorphSeconds;
        foreach (FrameworkElement view in _views.Values) FitView(view, 1, 0);

    }
}
