using System.Diagnostics;
using DynamicIsland.Discord;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow : Window
{
    enum View { SeasonCard, Smart, Karaoke, Actions, Activity, Activities, Mixer, Idle, Media, Timer, Record, Volume, Charge, Focus, AlarmCompact, StopwatchCompact, Toast, Notice, MediaBig, IdleBig, TimerBig, TimerSet, RecordBig, RecordSet, ClockAlarm, ClockStopwatch, ClockSettings, ClockAlarmAlert, Menu, Settings, Look, Shelf, Weather, Qr, Update, Sources, Lyrics, Loading, LyricsSources, MiniSettings, LyricsSettings, Integrations, BrowserMusic, Headset, SystemToggle, Brightness, LyricsManual, Voice, VoiceBig, Message, Discord, DiscordVoice, DiscordMessages, DiscordPlugin, LyricsDiagnostics, BrowserMusicGuide, Flex, IconPacks, Welcome, Season, Holiday, LanguageSettings }

    enum Panel { None, ClockFace, Smart, Karaoke, Actions, Mixer, Activities, Player, Timer, TimerSet, ClockAlarm, ClockStopwatch, ClockSettings, Record, Menu, Settings, Look, Shelf, Weather, Qr, Update, Sources, Lyrics, LyricsSources, MiniSettings, LyricsSettings, Integrations, BrowserMusic, LyricsManual, Voice, Discord, DiscordVoice, DiscordMessages, DiscordPlugin, LyricsDiagnostics, BrowserMusicGuide, Flex, IconPacks, Welcome, Season, Holiday, LanguageSettings }

    readonly record struct PillShape(double Width, double Height, double Radius);

    const double DiscordAndObsWidth = 342;

    static readonly PillShape ClockShape = new(300, 244, 38);

    static readonly Dictionary<View, PillShape> PillShapes = new()
    {
        [View.Idle] = new(118, 34, 17),
        [View.Media] = new(210, 34, 17),
        [View.Timer] = new(132, 34, 17),
        [View.AlarmCompact] = new(132, 34, 17),
        [View.StopwatchCompact] = new(132, 34, 17),
        [View.Record] = new(132, 34, 17),
        [View.Volume] = new(250, 34, 17),
        [View.Charge] = new(230, 34, 17),
        [View.Headset] = new(320, 64, 29),
        [View.Focus] = new(236, 34, 17),
        [View.SystemToggle] = new(260, 34, 17),
        [View.Brightness] = new(250, 34, 17),
        [View.Toast] = new(340, 68, 30),
        [View.Notice] = new(320, 64, 29),
        [View.MediaBig] = new(380, PlayerHeight, 40),
        [View.IdleBig] = new(320, 124, 38),
        [View.TimerBig] = ClockShape,
        [View.TimerSet] = ClockShape,
        [View.ClockAlarm] = ClockShape,
        [View.ClockStopwatch] = ClockShape,
        [View.ClockSettings] = ClockShape,
        [View.ClockAlarmAlert] = new(268, 106, 32),
        [View.RecordBig] = new(DiscordAndObsWidth, 300, 32),
        [View.RecordSet] = new(DiscordAndObsWidth, 278, 32),
        [View.Karaoke] = new(380,400,36),
        [View.Mixer] = new(364,140,34),
        [View.Activities] = new(360,164,34),
        [View.Activity] = new(242,34,17),
        [View.Welcome] = new(346,250,34),
        [View.SeasonCard] = new(346,218,32),
        [View.Season] = new(346,250,34),
        [View.Menu] = new(300, 368, 34),
        [View.Flex] = new(346, 406, 34),
        [View.Holiday] = new(352, LookHeight, 34),
        [View.Smart] = new(352, 326, 34),
        [View.Actions] = new(320, 218, 34),
        [View.Settings] = new(320, 378, 34),
        [View.MiniSettings] = new(320, 244, 34),
        [View.LanguageSettings] = new(352, 290, 34),
        [View.IconPacks] = new(320, 266, 34),
        [View.Look] = new(352, LookHeight, 34),
        [View.Shelf] = new(380, 144, 34),
        [View.Weather] = new(522, 190, 30),
        [View.Qr] = new(320, 190, 34),
        [View.Update] = new(320, 150, 34),
        [View.Sources] = new(320, 374, 34),
        [View.LyricsSettings] = new(352, 378, 34),
        [View.Integrations] = new(352, 386, 34),
        [View.BrowserMusic] = new(380, 342, 34),
        [View.BrowserMusicGuide] = new(380, 316, 34),
        [View.Lyrics] = new(400, 362, 34),
        [View.LyricsSources] = new(380, 306, 34),
        [View.LyricsManual] = new(380, 248, 34),
        [View.LyricsDiagnostics] = new(400, 388, 34),
        [View.Voice] = new(64, 34, 17),
        [View.VoiceBig] = new(360, 170, 38),
        [View.Message] = new(340, 72, 31),
        [View.Discord] = new(DiscordAndObsWidth, 250, 34),
        [View.DiscordVoice] = new(340, 336, 34),
        [View.DiscordMessages] = new(340, 298, 34),
        [View.DiscordPlugin] = new(342, 218, 34),
        [View.Loading] = new(148, 34, 17),
    };

    readonly record struct MediaSpot(
        double CoverLeft, double CoverTop, double CoverSize,
        double BarsRight, double BarsCenterY, double BarsWidth, double BarsHeight, double BarsOpen)
    {
        public double[] Values => [CoverLeft, CoverTop, CoverSize, BarsRight, BarsCenterY, BarsWidth, BarsHeight, BarsOpen];
    }

    static readonly Dictionary<View, MediaSpot> MediaSpots = new()
    {
        [View.Media] = new(7, 6, 22, 13, 17, 21, 16, 0),
        [View.Toast] = new(12, 12, 44, 20, 34, 23, 20, 0),
        [View.MediaBig] = new(20, 20, 64, 22, 52, 38, 26, 1),
    };

    static readonly View[] MenuPages = [View.Mixer, View.Discord, View.Settings, View.Look, View.TimerSet, View.TimerBig, View.ClockAlarm, View.ClockStopwatch, View.ClockSettings, View.RecordSet, View.RecordBig, View.Shelf, View.Weather, View.Qr];

    static readonly View[] SettingsPages = [View.Actions, View.Flex, View.Update, View.LyricsSettings, View.MiniSettings, View.LanguageSettings];


    const double HostWidth = 620, HostHeight = 592;
    const double CompactMaxHeight = 40;
    const double BarelyVisible = 0.05;
    const double IntroScale = 0.3, IntroOffset = -50;
    const int FullscreenCheckTicks = 5, ClockUpdateTicks = 10, HeadsetReadTicks = 300;
    static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(100);
    static readonly TimeSpan PausedMediaLinger = TimeSpan.FromSeconds(30);
    static readonly TimeSpan CollapseDelay = TimeSpan.FromMilliseconds(550);
    static readonly TimeSpan LongCollapseDelay = TimeSpan.FromSeconds(2.5);
    static readonly TimeSpan AwayDuration = TimeSpan.FromSeconds(5);

    readonly Dictionary<View, FrameworkElement> _views;
    readonly SolidColorBrush _dim, _orange, _green, _red, _indigo;
    readonly AudioService _audio = new();
    readonly MediaService _media;
    readonly LyricsService _lyrics;
    readonly NetworkService _network;
    readonly Updater _updater = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly DispatcherTimer _ticker = new() { Interval = TickInterval };
    SpacePlaybackHook? _spacePlaybackHook;
    readonly DelayedAction _transientTimeout, _collapseTimeout, _awayTimeout;
    readonly View? _forcedView;
    readonly double _forcedTimerSeconds;
    readonly int _forcedHeadsetCharge;

    readonly DiscordService _discord;

    View _view = View.Idle;
    View? _transientView;
    Panel _panel;
    bool _hovered, _pressed, _hiddenByFullscreen, _sentAway;
    IntPtr _hwnd;
    int _ticks;

    public MainWindow()
    {
        _lyrics = new(context: new DispatcherSynchronizationContext(Dispatcher));
        InitializeComponent();
        _iconPackRoot = (DependencyObject)Content;
        IconPackTheme.SetPack(_iconPackRoot, Settings.MiniIconPack);
        _views = new()
        {
            [View.Idle] = IdleView,
            [View.Media] = MediaView,
            [View.Timer] = TimerView,
            [View.AlarmCompact] = AlarmCompactView,
            [View.StopwatchCompact] = StopwatchCompactView,
            [View.Record] = RecordView,
            [View.Volume] = VolumeView,
            [View.Charge] = ChargeView,
            [View.Headset] = HeadsetView,
            [View.Focus] = FocusView,
            [View.SystemToggle] = SystemToggleView,
            [View.Brightness] = BrightnessView,
            [View.Toast] = ToastView,
            [View.Notice] = NoticeView,
            [View.MediaBig] = MediaBigView,
            [View.IdleBig] = IdleBigView,
            [View.TimerBig] = TimerBigView,
            [View.ClockAlarmAlert] = ClockAlarmAlertView,
            [View.RecordBig] = RecordBigView,
            [View.Activity] = ActivityView,
            [View.Voice] = VoiceView,
            [View.VoiceBig] = VoiceBigView,
            [View.Message] = MessageView,
            [View.Loading] = LoadingView,
        };

        _hideAtEdge = new DelayedAction(HideAtEdge);
        LoadPlayerLayout();
        Width *= LargestScale / 100.0;
        _shrinkBuffer = new DelayedAction(ShrinkBuffer);

        _dim = BrushResource("Dim");
        _orange = BrushResource("Orange");
        _green = BrushResource("Green");
        _red = BrushResource("Red");
        _indigo = BrushResource("Indigo");
        _clockStopwatchLoop = new FrameLoop(_ => DrawClockStopwatch());
        InitClockTools();

        _spotSprings = [_coverLeft, _coverTop, _coverSize, _barsRight, _barsCenterY, _barsWidth, _barsHeight, _barsOpen];
        _springs =
        [
            _width, _height, _radius, _scale, _offsetY, _userScale, _topGap, _edgeShown, _edgePull, _bubbleSplit, _bubbleScale, _bubbleBelow,
            _leftClockSplit, _leftClockScale, _bubbleRecord, _bubbleTimer, _bubbleAlarm, _bubbleStopwatch, _inlineClockWidth,
            _bubbleShelf, _shelfBubbleWidth, _callVoiceSplit, _callVoiceScale, _callVoiceLean,
            _shelfScroll, _weatherScroll, _weatherDaysScroll, _weatherPageSpring, _lookScroll, _holidayScroll, _updateNotesScroll, _volumeOvershoot, _brightnessOvershoot, _leanX, _coverScale, _coverSnapX, _coverSnapY, _lyricSnapX, _lyricSnapY, .. _spotSprings,
        ];
        _timerTint = new SolidColorBrush(_orange.Color);
        _recordTint = new SolidColorBrush(_red.Color);
        _lyricBlock = LyricA;

        _forcedView = Enum.TryParse(Argument("--view"), true, out View forced) ? forced : null;
        _forcedTimerSeconds = double.TryParse(Argument("--timer"), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) ? seconds : 0;
        _forcedHeadsetCharge = int.TryParse(Argument("--headset"), out int charge) ? Math.Clamp(charge, 0, 100) : Headset.Unknown;

        _pageIntent.Tick += PrepareHoveredPage;
        _shapeLoop = new FrameLoop(AdvanceShape, longestStep: 0.24, observeFrame: ObserveShapeFrame, presentationSteps: true);
        _restoreAnimationEffects = new DelayedAction(RestoreAnimationEffects);
        _glass = new Glass(this,()=>!_exiting && Root.IsVisible && Root.Opacity>.001);
        Root.IsVisibleChanged += (_,_)=>_glass.SyncFrontVisibility();
        SizeChanged += (_, e) =>
        {
            if ((e.HeightChanged || e.WidthChanged) && _glass.IsOn) _glass.Place();
        };
        _eqLoop = new FrameLoop(AdvanceEq, EqFrameSeconds, observeFrame: _adaptivePlayerEffects ? ObservePlayerFrame : null);
        _seekLoop = new FrameLoop(AdvanceSeek);
        _miniProgressLoop = new FrameLoop(AdvanceMiniProgress);
        MiniProgressLine.Background = _miniProgressBrush;
        SeekArea.MouseEnter += (_, _) => WakeSeek();
        SeekArea.MouseLeave += (_, _) => WakeSeek();
        SeekArea.IsVisibleChanged += (_, _) => { if (!SeekArea.IsVisible) CancelIosSeek(); };
        if (App.RenderRecovery) Height = BufferHeight(0, 1);
        _partLoop = new FrameLoop(AdvanceLyricParting);
        _transientTimeout = new DelayedAction(EndTransient);
        _collapseTimeout = new DelayedAction(Collapse);
        _awayTimeout = new DelayedAction(ReturnFromAway);
        _overshootTimeout = new DelayedAction(ReleaseVolumeOvershoot);
        _brightnessOvershootTimeout = new DelayedAction(ReleaseBrightnessOvershoot);
        _dragLeaveTimeout = new DelayedAction(OnDragLeft);
        _shelfBubbleTimeout = new DelayedAction(HideShelfBubble);

        _media = new MediaService(Dispatcher);
        _media.Changed += OnMediaChanged;
        MiniProgressLine.IsVisibleChanged += (_, _) => UpdateMiniProgress();
        _lyrics.Changed += OnLyricsChanged;
        _network = new NetworkService(Dispatcher);
        _network.Changed += OnNetworkChanged;
        _updater.Changed += RefreshUpdatePage;
        _shelf = new Shelf(Dispatcher);
        _shelf.Changed += SyncShelf;
        _shelf.PictureLoaded += OnShelfPictureLoaded;
        _obs.Changed += OnObsChanged;
        _obs.CommandFailed += error => Notify(Glyph.Record, _red, IslandLocale.T("system.obsError","Ошибка OBS"), error, force: true, warn: true);
        _obs.Saved += OnRecordingSaved;
        _weather.Changed += SyncWeather;

        _discord = new DiscordService(Dispatcher);
        PrepareDiscord();
        PrepareViews();
        ApplyTimerTint();
        ApplyRecordTint();
        TuneDragSprings(false);
        _ticker.Tick += (_, _) => TickSafely();
        Loaded += OnLoaded;
        Closed += (_, _) => {
            if(_view==View.Welcome)StopWelcomeEffects();
            StopSeasonOnClose();
            StopSmartFeatures();
            StopCustomCover();
            _miniProgressLoop.Stop();
            _clipboardShelfCapture?.Dispose(); _spacePlaybackHook?.Dispose();
            StopBrightnessMonitoring();
            _shelfBubbleTimeout.Cancel();
            _pageIntent.Stop();
            _shrinkBuffer.Cancel();
            _weatherLocationSearch?.Cancel();
            _weatherPreload.Cancel();
            _weather.Stop();
            _alarm.Stop();
            _previewLoop?.Stop();
            SystemEvents.DisplaySettingsChanged -= DisplaysChanged;
            SystemEvents.TimeChanged -= OnClockSystemTimeChanged;
            _clockAlarmWake.Dispose();
            _clockStopwatchLoop.Stop();
            ClosePointerLyric();
            _hideAtEdge.Cancel();
            _scanVersion++;
            _activityService.Dispose();
            _audio.Dispose();
            _discord.Dispose();
            StopTrackLikes();
        };
    }

    static void PrepareView(FrameworkElement view)
    {
        PageIconEntrance.MarkManaged(view);
        view.RenderTransformOrigin = new Point(0.5, 0.5);
        var transforms = CreateViewTransforms();
        transforms.Children.Add(new TranslateTransform());
        view.RenderTransform = transforms;
        view.Visibility = Visibility.Collapsed;
        view.Opacity = 0;
    }

    void PrepareViews()
    {
        foreach (var (key,view) in _views) { PrepareView(view); ApplyShellLanguage(view,key); }
        IdleView.Visibility = Visibility.Visible;
        IdleView.Opacity = 1;

        Shared.RenderTransform = CreateViewTransforms();
        ArtSpot.Clip = Squircle.Of(new Rect(0, 0, FullCoverSize, FullCoverSize), CoverRadius);
        LyricBox.CacheMode = _lyricCache;
        Eq.Fill = _accentBrush;
        Eq.Dots = Settings.Dots;
        Eq.Prism = Settings.Prism;
        SeekLines.Accent = _accentBrush;
        PlayerMatrix.Rounding = PillShapes[View.MediaBig].Radius;
        SyncBackdrop();
        foreach (FrameworkElement icon in new FrameworkElement[] { PlayIcon, PauseIcon, TimerPlayIcon, TimerPauseIcon })
        {
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            icon.RenderTransform = new ScaleTransform(1, 1);
        }
    }

    bool IsMediaActive => _media.HasTrack && (_media.Buffering || _media.IsPlaying || DateTime.UtcNow - _lastPlayedAt < PausedMediaLinger);

    // Used only by the separately compiled, registry-isolated real-window probes.
    internal bool IsolatedVisualProbe { get; init; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        // The layered WPF window previously exhausted native D3D resources. A comparison
        // with Glass enabled also found more consistent frame intervals in software mode.
        if (HwndSource.FromHwnd(_hwnd)?.CompositionTarget is { } target)
        {
            target.RenderMode = RenderMode.SoftwareOnly;
            App.Log("island renderer: SoftwareOnly (native D3D resource exhaustion workaround)");
        }
        if(IsolatedVisualProbe) return; // No user clipboard, hotkeys, hooks or other services in QA.
        _clipboardShelfCapture = new ClipboardShelfCapture(_hwnd, file => {
            _shelf.Add([file]);
            ShowShelfBubble(); // Refresh even when the copied file already exists on the shelf.
        });
        Native.HideFromTaskSwitcher(_hwnd);
        Native.EnableTouchpadInputSource(_hwnd);
        HwndSource.FromHwnd(_hwnd).AddHook(OnHorizontalWheel);
        HwndSource.FromHwnd(_hwnd).AddHook(OnRemovableVolumeMessage);
        if (Native.RegisterShellHook(_hwnd)) HwndSource.FromHwnd(_hwnd).AddHook(OnShellMessage);
        try { _spacePlaybackHook = new(CanHandleSpacePlayback, QueueSpacePlayback, QueueStopwatchLap, QueueStopwatchReset, CanNavigateBack, QueueNavigateBack); }
        catch (System.ComponentModel.Win32Exception ex) { App.Log(ex); }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (_view == View.Update) FitUpdatePage();
        ApplyShape();
    }

    static string? Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }

    SolidColorBrush BrushResource(string key) => (SolidColorBrush)FindResource(key);

    IntPtr OnShellMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (Native.IsShellActivation(msg,wParam))
        {
            if (!_sentAway && !HiddenByFullscreen && IsVisible && !_pickingArea)
                Safely(StayOnTop);
            return IntPtr.Zero;
        }
        if (Native.IsBrightnessShellSignal(msg, wParam))
        {
            OnBrightnessShellInput();
            return IntPtr.Zero; // Observe only; leave normal shell processing untouched.
        }
        switch (Native.MediaKeyOf(msg, wParam, lParam))
        {
            case Native.MediaKey.VolumeUp when IsVolumeAtLimit(true):
                OvershootVolume(true);
                break;
            case Native.MediaKey.VolumeDown when IsVolumeAtLimit(false):
                OvershootVolume(false);
                break;
            case Native.MediaKey.NextTrack:
                RememberSkip();
                NextIcon.Play();
                break;
            case Native.MediaKey.PreviousTrack:
                RememberSkip();
                PrevIcon.Play();
                break;
        }
        return IntPtr.Zero;
    }

    async void OnLoaded(object sender, RoutedEventArgs e)
    {
        StartBrowserLikes();
        PreviewMouseLeftButtonDown += StartIslandMove;
        Closed += (_,_) => { CloseLabels(); CloseScreens(); };
        CenterOnScreen();
        SystemEvents.DisplaySettingsChanged += DisplaysChanged;
        SyncActivities();
        SystemEvents.TimeChanged += OnClockSystemTimeChanged;
        UpdateClock();
        StartDiscord();
        UpdateSwitches(false);
        RefreshLookPage();
        RefreshUpdatePage();
        SyncAccent(false);
        SyncShelf();
        SyncRecord();
        SyncWeather();
        SyncGlass(false);
        Safely(WarmSavedWeatherAsync);
        PlayIntro();
        _rehearsal=Environment.GetCommandLineArgs().Contains("--test-guide");
        _guidePending=_rehearsal||Settings.NeedsWelcome;
        _seasonAutoPending=!_rehearsal&&Settings.SeasonAuto;
        _ticker.Start();
        if (Environment.GetCommandLineArgs().Contains("--glass-lab"))
            GlassSession.Open(this, Body);
        if (_forcedTimerSeconds > 0) StartTimer(TimeSpan.FromSeconds(_forcedTimerSeconds));
        _ = CheckStartupUpdateAsync();
        if (_forcedHeadsetCharge >= 0)
            ShowHeadset("AirPods Pro", Enum.TryParse(Argument("--gadget"), true, out Gadget.Model model) ? model : Gadget.Model.Earbuds,
                _forcedHeadsetCharge, _forcedHeadsetCharge <= HeadsetLowPercent);

        try { await _media.StartAsync(); }
        catch (Exception ex) { App.Log(ex); }
        try { await _network.StartAsync(); }
        catch (Exception ex) { App.Log(ex); }
        _obs.Start();
        StartSmartFeatures();
    }

    void CenterOnScreen()
    {
        PlaceDisplays();
        _glass.Place();
    }

    bool _exiting;
    int _rootOpacityRevision;

    // Keep the intended resting value in the dependency property's base value.
    // HoldEnd only masks the base; replacing such a clock with FillBehavior.Stop
    // previously returned the entire WPF front to the XAML startup value of zero.
    void FadeRootVisible(double from,double milliseconds)
    {
        if(_exiting) return;
        int revision=++_rootOpacityRevision;
        Root.BeginAnimation(OpacityProperty,null);
        Root.Opacity=1;
        if(!SystemParameters.ClientAreaAnimation)
        {
            _glass.SyncFrontVisibility();
            return;
        }
        var fade=new DoubleAnimation(Math.Clamp(from,0,1),1,Ms(milliseconds)){FillBehavior=FillBehavior.Stop};
        fade.Completed+=(_,_)=>{
            if(revision==_rootOpacityRevision && !_exiting) _glass.SyncFrontVisibility();
        };
        Root.BeginAnimation(OpacityProperty,fade);
        _glass.SyncFrontVisibility();
    }

    void PlayIntro()
    {
        _scale.Value = IntroScale;
        _offsetY.Value = IntroOffset;
        FadeRootVisible(0,260);
        UpdateView();
        UpdateTargets();
    }

    void Exit()
    {
        if(_exiting) return;
        _exiting=true;
        ++_rootOpacityRevision;
        _trackShapeLookup?.Cancel();
        _media.Changed -= OnMediaChanged;
        _lyrics.Dispose();
        _ticker.Stop();
        SystemEvents.DisplaySettingsChanged -= DisplaysChanged;
        _hideAtEdge.Cancel();
        _scanVersion++;
        _activityService.Dispose();
        _audio.Dispose();
        _spacePlaybackHook?.Dispose();
        StopBrightnessMonitoring();
        _alarm.Stop();
        _pointerLyric?.ShowLine("", 0, 0);
        _restoreAnimationEffects.Cancel();
        _glass.Hide();
        double from=Root.Opacity;
        Root.BeginAnimation(OpacityProperty,null);
        Root.Opacity=0;
        var fade = new DoubleAnimation(from,0,Ms(220)){FillBehavior=FillBehavior.Stop};
        fade.Completed += (_, _) => Application.Current.Shutdown();
        Root.BeginAnimation(OpacityProperty, fade);
        _scale.Target = _bubbleScale.Target = 0.5;
        StartShapeLoop();
    }

    bool CanHandleSpacePlayback()
    {
        if (Native.IsPlaybackModifierDown || _textEntryOpen || _lyricsEditorOpen)
            return false;
        if (ClockAlarmUsesSpace()) return true;
        if (StopwatchShortcutActive() || TimerShortcutActive()) return true;
        if (!_media.HasTrack) return false;
        if (_panel == Panel.Karaoke)
            return _view == View.Karaoke && KaraokePage.IsMouseOver && !_hiddenByFullscreen
                && !_sentAway && Mouse.Captured == null && !_draggingOut && !_pickingFiles;
        if (ShowsVoice && _view == View.Voice && _panel == Panel.None)
            return Island.IsMouseOver || Bubble.IsMouseOver;
        if (CallMediaPrimary && _view == View.Media && _panel == Panel.None)
            return Island.IsMouseOver || Bubble.IsMouseOver || DiscordDetachedVoice.IsMouseOver;
        if (ShowsVoice && _view == View.VoiceBig && _panel == Panel.Voice)
            return Island.IsMouseOver;
        if (_panel == Panel.None && _view is View.Timer or View.AlarmCompact or View.StopwatchCompact)
            return Island.IsMouseOver || InlineClockRail.IsMouseOver || Bubble.IsMouseOver;
        return Island.IsMouseOver
            && _view is View.Media or View.Toast or View.MediaBig or View.Idle or View.IdleBig
            && _panel is Panel.None or Panel.Player;
    }

    void QueueSpacePlayback()
    {
        if (ClockAlarmUsesSpace() && _clockAlert is { } alarm)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (!ReferenceEquals(alarm, _clockAlert) || !ClockAlarmUsesSpace()) return;
                if (Settings.ClockAlarmSpaceAction == 1) SnoozeClockAlarm();
                else EndTransient();
            }, DispatcherPriority.Input);
            return;
        }
        if (StopwatchShortcutActive())
        {
            Dispatcher.InvokeAsync(() =>
            {
                ToggleClockStopwatch();
            }, DispatcherPriority.Input);
            return;
        }
        if (TimerShortcutActive())
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (!_countdown.IsActive) return;
                _countdown.Toggle();
                SyncTimer();
            }, DispatcherPriority.Input);
            return;
        }
        var target = _media.Snapshot;
        Dispatcher.InvokeAsync(() =>
        {
            if (_media.HasTrack && target.SameIdentity(_media.Snapshot)) _media.TogglePlay();
        }, DispatcherPriority.Input);
    }

    static void Safely(Action step) { try { step(); } catch (Exception ex) { App.Log(ex); } }

    void TickSafely()
    {
        try
        {
            OnTick();
        }
        catch (Exception ex)
        {
            App.Log(ex);
        }
    }

    void OnTick()
    {
        UpdateVoiceTime();
        _ticks++;
        if(_hostForActivity && _panel==Panel.None) Safely(ReturnAfterActivityVisit);
        if (Settings.AutoUpdate && _ticks % (60 * ClockUpdateTicks) == 0)
            _ = CheckUpdatesAsync();
        if (_ticks % 3 == 0 && _screens.Count > 0) Safely(RefreshScreens);
        if (_ticks % 5 == 0 && _view == View.Mixer) Safely(RefreshMixer);
        if (Settings.TrackOperations) _ = ScanActivities();
        if (_view == View.Media && _ticks % 3 == 0) UpdateMiniProgress();

        Safely(TaskbarHiddenOpacity.Poll);
        Safely(PollVolume);
        Safely(PollBrightness);
        if (_ticks % HeadsetReadTicks == 1) Safely(() => ReadHeadset(_audio.Device));
        Safely(() => UpdateLyric());
        Safely(UpdatePointerLyric);
        Safely(UpdateTimer);
        Safely(UpdateClockTools);
        Safely(UpdateRecord);
        if (_ticks % FullscreenCheckTicks == 0)
        {
            Safely(CheckFullscreen);
            Safely(PollDoNotDisturb);
            Safely(PollSystemState);
        }
        else if (_fullscreenRevealAllowed) Safely(() => UpdateFullscreenReveal());
        if (_panel==Panel.Season)Safely(PollSeasonInterruption);
        if (_notifications.Count != 0) Safely(() => TryShowNextNotification());
        if (_ticks % ClockUpdateTicks == 0)
        {
            Safely(PollSeasonQueue);
            TickHoliday(DateTime.Now);
            Safely(PollWelcomeQueue);
            _refreshGuideClock?.Invoke();
            Safely(ShowDiscordLinkNotice);
            Safely(UpdateClock);
            if(_customArt!=null) RunCoverFrames();
            Safely(PollPower);
            _ = _weather.RefreshAsync();
            Safely(WarmSavedWeatherAsync);
            Safely(StayOnTop);
            Safely(PollTrackLikes);
            Safely(RefreshIntegrationPlayback);
            if (_view is View.MediaBig or View.Karaoke || _panel == Panel.LyricsSources) Safely(_lyrics.PollApplicationLyrics);
            if (_media.IsPlaying) _lastPlayedAt = DateTime.UtcNow;
            Safely(UpdateView);
        }
    }

    View TargetView()
    {
        if (_showingUpdateFinish) return View.Loading;
        if (_forcedView is null && _transientView == View.Message && _panel == Panel.Player)
            return View.Message;

        View target = _forcedView ?? _panel switch
        {
            Panel.Discord => View.Discord,
            Panel.DiscordVoice => View.DiscordVoice,
            Panel.DiscordMessages => View.DiscordMessages,
            Panel.DiscordPlugin => View.DiscordPlugin,
            Panel.Voice => ShowsVoice ? View.VoiceBig : View.IdleBig,
            Panel.Karaoke => _media.HasTrack ? View.Karaoke : View.IdleBig,
            Panel.Mixer => View.Mixer,
            Panel.Activities => View.Activities,
            Panel.Welcome => View.Welcome,
            Panel.Season => View.Season,
            Panel.Menu => View.Menu,
            Panel.Flex => View.Flex,
            Panel.Actions => View.Actions,
            Panel.Holiday => View.Holiday,
        Panel.Smart => View.Smart,
            Panel.Settings => View.Settings,
            Panel.MiniSettings => View.MiniSettings,
            Panel.LanguageSettings => View.LanguageSettings,
            Panel.IconPacks => View.IconPacks,
            Panel.Look => View.Look,
            Panel.Update => View.Update,
            Panel.LyricsSettings or Panel.Sources => View.LyricsSettings,
            Panel.Integrations => View.Integrations,
            Panel.BrowserMusic => View.BrowserMusic,
            Panel.BrowserMusicGuide => View.BrowserMusicGuide,
            Panel.Shelf => View.Shelf,
            Panel.Weather => View.Weather,
            Panel.Lyrics => View.Lyrics,
            Panel.LyricsSources => View.LyricsSources,
            Panel.LyricsManual => View.LyricsManual,
            Panel.LyricsDiagnostics => View.LyricsDiagnostics,
            Panel.Qr => View.Qr,
            Panel.TimerSet => View.TimerSet,
            Panel.ClockAlarm => View.ClockAlarm,
            Panel.ClockStopwatch => View.ClockStopwatch,
            Panel.ClockSettings => View.ClockSettings,
            Panel.Record => _obs.Recording ? View.RecordBig : View.RecordSet,
            Panel.Timer when _countdown.IsActive => View.TimerBig,
            Panel.ClockFace => View.IdleBig,
            Panel.Timer or Panel.Player => _media.HasTrack || HoldingCallTrack ? View.MediaBig : View.IdleBig,
            _ when FullscreenClock => View.Idle,
            _ => _transientView ?? (UpdateLoading ? View.Loading
                : ClockPill ? View.Idle : CallMediaPrimary ? View.Media : ShowsVoice ? View.Voice : IsMediaActive ? View.Media : HasActivity ? View.Activity : _obs.Recording && !MovedAway(Role.Record) ? View.Record : CompactClockView()),
        };
        if (PrivateMusic && SongPage(target)) return View.MediaBig;
        return target == View.Toast && !_media.HasTrack ? View.Idle : target;
    }

    void UpdateView()
    {
        if (!CallMediaEnabled) _lastCallTrackAt = default;
        else if (_media.HasTrack && _media.IsPlaying) _lastCallTrackAt = DateTime.UtcNow;
        if (_panel is not (Panel.Discord or Panel.DiscordVoice or Panel.DiscordMessages or Panel.DiscordPlugin))
            _discordSettingsFromCall = false;
        View target = TargetView();
        bool changed = target != _view;
        if (changed) MorphTo(target);

        UpdateCallVoiceTarget();
        SyncEq();
        SyncRim();
        SyncCover();
        if (!changed)
        {
            if (_view is View.Voice or View.Media) UpdateTargets();
            return;
        }
        if (target == View.MediaBig)
        {
            StartSeekLoop();
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (_view == View.MediaBig) RefreshTrackHeart(force: _likeTarget is null && _trackLikeLookup is null);
            });
        }
        if (target == View.Media) UpdateLyric(true);
    }

    void MorphTo(View target)
    {
        Page(target);
        View previous = _view;
        PillShape from = ShapeOf(previous);
        _clockRailTransition = _clockRailTransition || IsExpandedClock(previous) || IsExpandedClock(target);
        _view = target;
        ChangeSeasonFace(previous,target);
        SyncHoliday();
        ChangeWelcomeFace(previous,target);
        if(previous==View.LanguageSettings && target!=previous) ReleaseLanguageWheelKeyboard();
        if(target==View.LanguageSettings) EnterLanguageSettings();
        if(target==View.Settings) RefreshLanguageRow();
        if (previous == View.Media || target == View.Media) UpdateMiniProgress();
        if (target == View.Karaoke) UpdateKaraoke();
        if (target == View.Mixer) RefreshMixer();
        if (target == View.Activities) ShowActivities(_activities);
        if (previous is View.LanguageSettings or View.ClockAlarm or View.Qr or View.LyricsManual or View.LyricsDiagnostics && _textEntryOpen)
            SetTextEntry(false);
        if (target == View.ClockAlarm) SetClockAlarmEditor(false, animate: false);
        if (previous == View.ClockStopwatch || target == View.ClockStopwatch) RefreshClockStopwatch();
        if (previous == View.MediaBig)
        {
            ResetPlayerVolume();
            UpdatePlayerArtHover(false, animate: false);
            UpdateTrackHeartHover(false, animate: false);
            SeekTrackShape.ClearHover();
            if (target != View.MediaBig) CancelIosSeek();
        }
        if (target == View.MediaBig) UpdatePlayerLyrics(true);
        else if (_playerLyricsBuild is not null) ClearPlayerLyricsRows();
        PillShape to = ShapeOf(target);
        bool weatherTransition = previous == View.Weather || target == View.Weather;
        bool rootMenuFade = !weatherTransition && (previous == View.Menu || target == View.Menu)
            && MenuDirection(previous, target) == 0;
        double extraMs = rootMenuFade ? RootMenuExtraMs : 0;
        _rootMenuMorphElapsed = rootMenuFade ? 0 : RootMenuMorphSeconds;
        bool growing = to.Width * to.Height >= from.Width * from.Height;
        _width.Tune(growing ? 330 : 260, growing ? 22 : 27);
        _height.Tune(growing ? 220 : 400, growing ? 22 : 33);
        if (weatherTransition)
        {
            _width.Tune(340, 31);
            _height.Tune(300, 31);
        }
        foreach (Spring spring in _spotSprings) spring.Tune(_height.Stiffness, _height.Damping);

        _morphing = true;
        SwitchView(previous, target, extraMs);
        if (target == View.Look) SyncPackName();
        if (previous == View.Look || target == View.Look) SyncLyricFxPreviews();
        SyncClockNavigation(target);
        if (previous is View.ClockAlarm or View.ClockSettings || target is View.ClockAlarm or View.ClockSettings)
            SyncAlarmKeyboard();
        if (target == View.ClockAlarm)
            FocusAlarmControl(ClockAlarmNew.IsEnabled ? ClockAlarmNew : ClockAlarmBack, () => _view == View.ClockAlarm);
        MoveMediaSpot(previous, target, to, extraMs);
        if (target == View.MediaBig) UpdatePlayerArtHover(ArtSpot.IsMouseOver);
        UpdateTargets();
    }

    void MoveMediaSpot(View from, View to, PillShape size, double extraMs)
    {
        bool had = MediaSpots.ContainsKey(from), has = TryGetMediaSpot(to, out MediaSpot spot);
        if (has)
        {
            bool fresh = IsHidden(Shared);
            double[] places = spot.Values;
            for (int i = 0; i < _spotSprings.Length; i++)
            {
                if (fresh) _spotSprings[i].Snap(places[i]);
                _spotSprings[i].Target = places[i];
            }
        }
        ArtSpot.Cursor = to is View.MediaBig or View.Toast ? Cursors.Hand : null;
        if (has == had) return;

        ScaleTransform scale = FadeScaleOf(Shared);
        scale.CenterX = HostWidth / 2;
        scale.CenterY = (has ? size : ShapeOf(from)).Height / 2;
        if (has) FadeIn(Shared, extraMs);
        else FadeOut(Shared, extraMs);
    }

    static int MenuDirection(View from, View to) =>
        IsPageOf(from, to) ? 1 : IsPageOf(to, from) ? -1 : 0;

    static bool IsPageOf(View parent, View page) =>
        parent == View.Look && page is (View.IconPacks or View.Holiday) ||
        parent == View.Discord && page is (View.DiscordVoice or View.DiscordMessages or View.DiscordPlugin) ||
        parent == View.DiscordMessages && page == View.DiscordPlugin ||
        parent == View.LyricsSources && page is (View.LyricsManual or View.LyricsDiagnostics or View.Lyrics) ||
        parent is (View.TimerSet or View.TimerBig) && page == View.ClockSettings ||
        parent == View.Menu && MenuPages.Contains(page) || parent == View.Settings && SettingsPages.Contains(page)
        || parent == View.Menu && page == View.Activities
        || parent == View.Actions && page is View.Integrations or View.Smart
        || parent == View.Integrations && page == View.BrowserMusic
        || parent == View.BrowserMusic && page == View.BrowserMusicGuide;

    PillShape ShapeOf(View view) => view switch
    {
        View.Voice => PillShapes[view] with { Width = _voiceWidth },
        View.VoiceBig => PillShapes[view] with { Height = VoiceBigView.Height },
        View.Loading => PillShapes[view] with { Width = LoadingView.Width },
        View.Idle => PillShapes[view] with { Width = IdleView.Width },
        View.Timer or View.AlarmCompact or View.StopwatchCompact when Settings.ClockActivitiesInline =>
            PillShapes[view] with { Width = CompactClockBaseWidth(view) },
        View.Media => PillShapes[view] with { Width = MediaPillWidth },
        View.MediaBig when _playerHasLyricRoom => PillShapes[view] with { Height = PlayerHeight + PlayerLyricsHeight },
        View.Update => PillShapes[view] with { Height = UpdatePage.Height },
        View.DiscordMessages => PillShapes[view] with { Height = DiscordMessagesPage.Height },
        View.DiscordPlugin => PillShapes[view] with { Height = DiscordPluginPage.Height },
        View.Mixer => PillShapes[view] with { Height = MixerPage.Height },
        View.Activities => PillShapes[view] with { Height = ActivitiesPage.Height },
        View.Flex => PillShapes[view] with { Height = FlexView.Height },
        View.Weather => PillShapes[view] with { Height = WeatherView.Height },
        View.ClockAlarmAlert => PillShapes[view] with { Height = ClockAlarmAlertView.Height },
        View.Qr => PillShapes[view] with { Height = QrTargetHeight },
        View.Look => PillShapes[view] with { Height = LookView.Height },
        // Constant height: the shelf row stays in the menu, dimmed when the shelf is off.
        View.Welcome => new PillShape(_guideWidth,_guideHeight,_peeking ? PillShapes[View.Media].Radius : 34),
        View.Menu => PillShapes[view] with { Height = MenuView.Height },
        View.Smart or View.Actions or View.Settings or View.LyricsSettings or View.Integrations or View.BrowserMusic or View.BrowserMusicGuide
            => PillShapes[view] with { Height = ContentPageHeight((Grid)Page(view)) },
        View.LyricsSources => PillShapes[view] with { Height = LyricsSourcesView.Height },
        View.LyricsManual => PillShapes[view] with { Height = LyricsManualView.Height },
        _ => PillShapes[view],
    };

    static double ContentPageHeight(Grid page)
    {
        if (page.Visibility == Visibility.Visible && page.ActualHeight > 0) return page.ActualHeight;
        var content = (FrameworkElement)page.Children[0];
        content.Measure(new Size(page.Width, double.PositiveInfinity));
        return Math.Ceiling(content.DesiredSize.Height);
    }

    void ContentPage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.HeightChanged && _views?.TryGetValue(_view, out var page) == true && ReferenceEquals(page, sender))
            UpdateTargets();
    }

    internal static bool CanInterrupt(bool ringing, bool gaming, bool force, bool isAlarm) =>
        (!ringing || isAlarm) && (!gaming || force);

    void ShowTransient(View view, double seconds, bool force = false)
    {
        if (!CanInterrupt(_ringing, Settings.GameMode, force, view == View.ClockAlarmAlert || view == View.Notice && NoticeIcon.Kind == Glyph.Bell)) return;
        if (force) _panel = Panel.None;
        else
        {
            if (_activeNotification is { } active && active.View != view) return;
            if (_hiddenByFullscreen || _sentAway) return;
            if (_panel != Panel.None && !(view == View.Message && _panel == Panel.Player)) return;
            if (_transientView == View.Message && view != View.Message) return;
        }
        if (view == View.Message && _panel == Panel.Player) _collapseTimeout.Cancel();
        _transientView = view;
        _transientTimeout.Start(TimeSpan.FromSeconds(seconds));
        UpdateView();
    }

    void EndTransient()
    {
        if (StartNotificationFade()) return;
        _transientTimeout.Cancel();
        bool returnToPlayer = _transientView == View.Message && _panel == Panel.Player;
        if (_notificationLeaving && _activeNotification is { } outgoing) CollapseView(_views[outgoing.View]);
        _transientView = null;
        ClearActiveNotification();
        SilenceAlarm();
        if (TryShowNextNotification()) return;
        UpdateView();
        if (returnToPlayer && !_hovered) _collapseTimeout.Start(CollapseDelay);
    }

    void SelectPanel(Panel panel)
    {
        if (panel != Panel.Weather) CancelWeatherGesture();
        if (panel != Panel.Weather && WeatherSubpageOpen) CloseWeatherSubpages();
        if (panel != Panel.Lyrics && _lyricsEditorOpen) CloseLyricsEditor();
        if (panel != Panel.Shelf) CancelClear();

        _panel = panel;
        if(panel==Panel.None) ReturnAfterActivityVisit();
        if (panel != Panel.None) DismissTrackPreviews();
        _transientView = null;
        _transientTimeout.Cancel();
        ClearActiveNotification();
        SilenceAlarm();
    }

    void ShowPanel(Panel panel)
    {
        if (panel != Panel.Weather) CancelWeatherGesture();
        if (panel != Panel.Weather && WeatherSubpageOpen) CloseWeatherSubpages();
        if (panel != Panel.Lyrics && _lyricsEditorOpen) CloseLyricsEditor();
        if (panel != Panel.Shelf) CancelClear();

        _panel = panel;
        if(panel==Panel.None) ReturnAfterActivityVisit();
        if (panel != Panel.None) DismissTrackPreviews();
        UpdateView();
    }

    void Collapse()
    {
        // The read-only report never holds the island open: leaving it collapses normally, and its keyboard hook is released.
        bool reportOnly = _panel == Panel.LyricsDiagnostics;
        if (_panel is Panel.Welcome or Panel.Season || _view == View.Karaoke || _hovered || _draggingOut || _pickingFiles || WeatherTyping || _lyricsEditorOpen || _textEntryOpen && !reportOnly
            || _weatherGesture.Active || _weatherPan is not null) return;
        if (reportOnly) SetTextEntry(false);
        ShowPanel(Panel.None);
    }

    void ReturnFromAway()
    {
        _sentAway = false;
        UpdateTargets();
    }
}
