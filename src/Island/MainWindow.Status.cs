using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    const double VolumeTrackWidth = 162;
    const double VolumeOvershoot = 7;
    const double VolumeOvershootSquash = 0.22;
    const double VolumeChangeThreshold = 0.004;
    const float VolumeUnknown = -1, VolumeMax = 0.999f, VolumeMin = 0.001f;
    const double QuietVolumeBelow = 0.34, MidVolumeBelow = 0.67;
    const double VolumeHudSeconds = 1.6, ChargeSeconds = 3, FocusSeconds = 2.2;
    const double ChargeFillWidth = 20;
    const double FullscreenEntryDepth = 18, FullscreenEntryPadding = 22;
    const int HeadsetLowPercent = 20, HeadsetCriticalPercent = 10;
    static string MutedLabel => IslandLocale.T("shell.off", "выкл");
    static readonly TimeSpan OvershootHold = TimeSpan.FromMilliseconds(140);
    static readonly CultureInfo Russian = new("ru-RU");

    readonly Spring _volumeOvershoot = new(0, 420, 18);
    readonly DelayedAction _overshootTimeout;
    float _lastVolume = VolumeUnknown;
    bool _lastMuted, _lastPlugged, _powerKnown;
    int _headsetCharge = Headset.Unknown;
    Guid _headsetId;
    bool? _doNotDisturb;
    IntPtr _fullscreenWindow;
    Rect _fullscreenScreen;
    bool _fullscreenRevealAllowed, _fullscreenExclusive, _revealedInFullscreen;
    bool HiddenByFullscreen => _hiddenByFullscreen && !_revealedInFullscreen;
    bool FullscreenClock => _hiddenByFullscreen && _fullscreenRevealAllowed && !_fullscreenExclusive;

    partial void RefreshSystemLocale()
    {
        if (LoadedPage(View.Discord) || LoadedPage(View.DiscordMessages)) SyncDiscordTexts();
        if (LoadedPage(View.DiscordPlugin)) RefreshDiscordPluginPage();
        if (LoadedPage(View.RecordSet)) SyncRecordSetPage();
        if (LoadedPage(View.Smart)) SyncSmart(false);
        if (LoadedPage(View.Update)) RefreshUpdatePage();
        if (LoadedPage(View.Shelf))
        {
            ShelfHintText.Text = _dragOver ? IslandLocale.T("system.drop","Отпустите, чтобы положить") : IslandLocale.T("system.dragFiles","Перетащите сюда файлы");
            ShelfClearLabel.Text = _confirmClear ? IslandLocale.T("system.sure","Точно?") : IslandLocale.T("system.clear","Очистить");
            foreach (var tile in _tiles.Values) tile.RefreshLocale();
        }
        if (_activitiesPage is { IsVisible:true } acts) acts.Refresh(PrivateFiles ? _activities.Select(RedactTask).ToArray() : _activities);
        _mixerPage?.RefreshLocale();
    }

    void UpdateClock()
    {
        DateTime now = DateTime.Now;
        BigClock.Text = ClockTimeText(TimeOnly.FromDateTime(now));
        BigDate.Text = LocaleWeekDate(now);
        UpdateMiniIsland(now, MiniWeatherReport());
        if (_view == View.ClockSettings && _clockSettingsPage == ClockSettingsPage.Main)
            UpdateClockPreferenceTime(now);
        UpdateClockAlarmWarnings(DateTimeOffset.Now);
    }

    void CheckFullscreen()
    {
        IntPtr window = IntPtr.Zero;
        Rect screen = Rect.Empty;
        bool materialgram = !_pickingArea && MaterialgramWindowMode.MatchesWindow(Native.ForegroundWindow);
        if (materialgram && !_sentAway) StayOnTop();
        bool hidden = !materialgram && Settings.HideFullscreen && !_pickingArea
            && !(Settings.DiscordInGames && ShowsVoice)
            && Native.TryGetForegroundFullscreen(_hwnd, out window, out screen);
        _blockedDisplay = hidden ? screen : Rect.Empty;
        hidden &= _displays.Length == 0 || screen.Contains(Home.Center);
        bool changed = hidden != _hiddenByFullscreen;
        if (!hidden) window = IntPtr.Zero;
        if (window != _fullscreenWindow)
        {
            _fullscreenWindow = window;
            _fullscreenRevealAllowed = hidden && Native.AllowsFullscreenReveal(window);
            changed |= _revealedInFullscreen;
            _revealedInFullscreen = false;
        }
        _fullscreenScreen = screen;
        _hiddenByFullscreen = hidden;
        bool exclusive = hidden && Native.IsExclusiveDirect3DFullscreen();
        changed |= exclusive != _fullscreenExclusive;
        _fullscreenExclusive = exclusive;
        if (changed && hidden) App.Log("hidden by fullscreen: " + Native.DescribeForeground());
        if (changed || hidden) UpdateFullscreenReveal(updateTargets: changed);
    }

    void UpdateFullscreenReveal(bool updateTargets = false)
    {
        bool show = false;
        if (FullscreenClock && !_sentAway
            && Native.ForegroundWindow == _fullscreenWindow)
        {
            PillShape shape = ShapeOf(_revealedInFullscreen ? _view : View.Idle);
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
            var pointer=Native.CursorPosition;
            var bounds=_fullscreenScreen;
            if(_dockSide!=0 && bounds.Contains(pointer))
            {
                if(_dockSide==1) pointer.Y=bounds.Top+Math.Max(0,bounds.Bottom-1-pointer.Y);
                else
                {
                    double depth=_dockSide==2 ? pointer.X-bounds.Left : bounds.Right-1-pointer.X;
                    pointer=new Point(pointer.Y-bounds.Top,Math.Max(0,depth));
                    bounds=new Rect(0,0,bounds.Height,bounds.Width);
                }
            }
            show = InFullscreenRevealArea(bounds,pointer,
                new Size(shape.Width, shape.Height), dpi, Settings.Scale / 100d, Settings.Gap, _revealedInFullscreen);
        }
        if (_revealedInFullscreen != show)
        {
            if (show)
            {
                Native.KeepOnTop(_hwnd);
                _glass.Place();
            }
            else if (FullscreenClock && _panel == Panel.Player) _panel = Panel.None;
            updateTargets = true;
        }
        _revealedInFullscreen = show;
        if (updateTargets)
        {
            UpdateClock();
            UpdateView();
            UpdateTargets();
        }
    }

    internal static bool InFullscreenRevealArea(Rect screen, Point pointer, Size island, double dpi,
        double islandScale, double gap, bool revealed)
    {
        if (screen.IsEmpty || !screen.Contains(pointer)) return false;
        double middle = screen.Left + screen.Width / 2;
        double halfWidth = (island.Width * islandScale / 2 + (revealed ? 52 : FullscreenEntryPadding)) * dpi;
        double depth = (revealed ? island.Height * islandScale + gap + 16 : FullscreenEntryDepth) * dpi;
        return Math.Abs(pointer.X - middle) <= halfWidth && pointer.Y - screen.Top <= depth;
    }

    void PollVolume()
    {
        if (!_audio.TryGetVolume(out float level, out bool muted)) return;
        if (_audio.TryTakeSwitch(out AudioService.Output device))
        {
            _lastVolume = VolumeUnknown;
            SyncDucking(true);
            ReadHeadset(device, Settings.OutputNotice && Settings.Alerts && !PausedNotice("Devices"));
        }
        bool first = _lastVolume < 0;
        if (!first && Math.Abs(level - _lastVolume) < VolumeChangeThreshold && muted == _lastMuted) return;

        _lastVolume = level;
        _lastMuted = muted;

        int percent = (int)Math.Round(level * 100);
        VolIcon.Kind = InfoVolIcon.Kind = muted || percent == 0 ? Glyph.Mute : level < QuietVolumeBelow ? Glyph.Quiet : level < MidVolumeBelow ? Glyph.Mid : Glyph.Loud;
        VolText.Text = percent.ToString();
        InfoVol.Text = VolumeLabel(level, muted);
        VolFill.BeginAnimation(WidthProperty, new DoubleAnimation(muted ? 0 : VolumeTrackWidth * level, Ms(first ? 0 : 140))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });

        if (first) return;
        ShowTransient(View.Volume, VolumeHudSeconds);
        ShowPlayerVolume(level, muted, false);
    }

    static string VolumeLabel(float level, bool muted) => muted ? MutedLabel : (int)Math.Round(level * 100) + "%";

    bool IsVolumeAtLimit(bool up) => _lastVolume >= 0 && (up ? !_lastMuted && _lastVolume >= VolumeMax : _lastVolume <= VolumeMin);

    void OvershootVolume(bool up)
    {
        VolTrack.RenderTransformOrigin = new Point(up ? 0 : 1, 0.5);
        _volumeOvershoot.Target = VolumeOvershoot;
        _overshootTimeout.Start(OvershootHold);
        ShowTransient(View.Volume, VolumeHudSeconds);
        ShowPlayerVolume(_lastVolume, _lastMuted, false);
        StartShapeLoop();
    }

    void ReleaseVolumeOvershoot()
    {
        _volumeOvershoot.Target = 0;
        StartShapeLoop();
    }

    void StretchVolumeBar()
    {
        double push = Math.Max(_volumeOvershoot.Value, -VolumeOvershoot);
        VolStretch.ScaleX = 1 + push / VolumeTrackWidth;
        VolStretch.ScaleY = 1 - push / VolumeOvershoot * VolumeOvershootSquash;
    }

    void ShowPlayerVolume(float level, bool muted, bool app) =>
        ShowPlayerControlFeedback(app ? Glyph.Note : VolIcon.Kind, VolumeLabel(level, muted));

    void ShowPlayerControlFeedback(Glyph glyph, string label)
    {
        if (_view != View.MediaBig) return;
        PlayerVolumeIcon.Kind = glyph;
        PlayerVolumeText.Text = label;

        bool animate = SystemParameters.ClientAreaAnimation;
        double opacity = PlayerVolume.Opacity;
        PlayerVolume.BeginAnimation(OpacityProperty, VolumeCoverFeedback(opacity, 1, 0, animate));
        if (animate)
        {
            VolumeArtworkScale.AnimateScale(VolumeCoverFeedback(VolumeArtworkScale.ScaleX, 1.045, 1, animate));
            double scale = opacity < .01 ? .94 : VolumeReadoutScale.ScaleX;
            VolumeReadoutScale.AnimateScale(VolumeCoverFeedback(scale, 1, .97, animate));
        }
    }

    static DoubleAnimationUsingKeyFrames VolumeCoverFeedback(double from, double shown, double idle, bool animate)
    {
        var animation = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(animate ? from : shown, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        if (animate)
        {
            animation.KeyFrames.Add(new EasingDoubleKeyFrame(shown, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(165)),
                new CubicEase { EasingMode = EasingMode.EaseOut }));
            animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(shown, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(950))));
            animation.KeyFrames.Add(new EasingDoubleKeyFrame(idle, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1290)),
                new SineEase { EasingMode = EasingMode.EaseInOut }));
        }
        else animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(idle, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1000))));
        return animation;
    }

    void ResetPlayerVolume()
    {
        PlayerVolume.BeginAnimation(OpacityProperty, null);
        VolumeArtworkScale.AnimateScale(null);
        VolumeReadoutScale.AnimateScale(null);
    }

    void PlayerArt_HoverChanged(object sender, MouseEventArgs e) =>
        UpdatePlayerArtHover(_view == View.MediaBig && ArtSpot.IsMouseOver);

    void UpdatePlayerArtHover(bool active, bool animate = true)
    {
        SetHoverScale(HoverArtworkScale, active ? 1.035 : 1, animate, active ? 360 : 400);
    }

    static void SetHoverOpacity(UIElement element, double target, bool animate, double milliseconds)
    {
        if (animate && Equals(element.GetAnimationBaseValue(OpacityProperty), target)) return;
        double from = element.Opacity;
        element.BeginAnimation(OpacityProperty, null);
        element.Opacity = target;
        if (animate && SystemParameters.ClientAreaAnimation && from != target)
            element.BeginAnimation(OpacityProperty, HoverTransition(from, target, milliseconds));
    }

    static void SetHoverScale(ScaleTransform scale, double target, bool animate, double milliseconds)
    {
        if (animate && Equals(scale.GetAnimationBaseValue(ScaleTransform.ScaleXProperty), target)) return;
        double from = scale.ScaleX;
        scale.AnimateScale(null);
        scale.ScaleX = scale.ScaleY = target;
        if (animate && SystemParameters.ClientAreaAnimation && from != target)
            scale.AnimateScale(HoverTransition(from, target, milliseconds));
    }

    static DoubleAnimation HoverTransition(double from, double to, double milliseconds) => new(from, to, Ms(milliseconds))
    {
        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        FillBehavior = FillBehavior.Stop,
    };

    void PollPower()
    {
        bool hasBattery = Native.TryGetBattery(out int percent, out bool plugged);
        InfoBatRow.SetVisible(hasBattery);
        if (!hasBattery) return;

        CheckLowBattery(percent, plugged);
        InfoBat.Text = percent + "%";
        InfoBat.Foreground = plugged ? _green : Brushes.White;

        if (_powerKnown && plugged && !_lastPlugged) ShowCharging(percent);
        _powerKnown = true;
        _lastPlugged = plugged;
    }

    void ShowCharging(int percent)
    {
        ChargeText.Text = percent + "%";
        ChargeFill.BeginAnimation(WidthProperty, new DoubleAnimation(0, ChargeFillWidth * percent / 100.0, Ms(700))
        {
            BeginTime = TimeSpan.FromMilliseconds(250),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        ShowTransient(View.Charge, ChargeSeconds);

        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.7 };
        BoltTurn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-35, 0, Ms(520)) { BeginTime = FadeInDelay, EasingFunction = ease });
        BoltSize.AnimateScale(new DoubleAnimation(0.3, 1, Ms(520)) { BeginTime = FadeInDelay, EasingFunction = ease });
    }

    async void ReadHeadset(AudioService.Output? output, bool announce = false)
    {
        int level = output is { } bound ? await Headset.ChargeAsync(bound.Container) : Headset.Unknown;
        if (output != _audio.Device) return;

        AudioService.Output device = output ?? default;
        bool known = level >= 0, low = known && level <= HeadsetLowPercent;
        bool sameHeadset = device.Container == _headsetId;
        int was = sameHeadset ? _headsetCharge : Headset.Unknown;
        if (known || !sameHeadset) _headsetCharge = level;
        _headsetId = device.Container;

        Glyph icon = device.Headphones ? Glyph.Headphones : Glyph.Speaker;
        InfoHeadsetRow.SetVisible(known);
        PlayerHeadset.SetVisible(known);
        InfoHeadsetIcon.Kind = PlayerHeadsetIcon.Kind = icon;
        InfoHeadset.Text = PlayerHeadsetText.Text = level + "%";
        InfoHeadset.Foreground = low ? _red : Brushes.White;
        PlayerHeadsetIcon.Fill = PlayerHeadsetText.Foreground = low ? _red : _dim;
        if (output == null) return;

        string name = device.Name.Length > 0 ? device.Name : IslandLocale.T("system.output","Вывод звука");
        bool Passed(int mark) => was > mark && level <= mark;
        if (announce && known)
            ShowHeadset(name, HeadsetModel(device), level, low);
        else if (announce)
            Notify(icon, Brushes.White, device.Kind.Length > 0 ? device.Kind : IslandLocale.T("system.device","Аудиоустройство"), name,
                open: ChooseAudioDevice, actionLabel: IslandLocale.T("system.choose","Выбрать"), category: "Devices", isRelevant: () => _audio.Device == device);
        else if (known && (Passed(HeadsetLowPercent) || Passed(HeadsetCriticalPercent)))
            ShowHeadset(name, HeadsetModel(device), level, true);
    }

    // Системный флаг «Не беспокоить» иногда на миг меняется сам (например, при скриншоте),
    // поэтому уведомление показываем только когда новое значение держится дольше SettleTime.
    static readonly TimeSpan DoNotDisturbSettleTime = TimeSpan.FromSeconds(2);
    bool? _doNotDisturbCandidate;
    DateTime _doNotDisturbCandidateSince;

    void PollDoNotDisturb()
    {
        if (IsFocusUnsettled || Native.IsDoNotDisturbOn() is not bool quiet) return;
        if (quiet == _doNotDisturb) { _doNotDisturbCandidate = null; return; }
        if (_doNotDisturb is not null)
        {
            if (_doNotDisturbCandidate != quiet)
            {
                _doNotDisturbCandidate = quiet;
                _doNotDisturbCandidateSince = DateTime.UtcNow;
                return;
            }
            if (DateTime.UtcNow - _doNotDisturbCandidateSince < DoNotDisturbSettleTime) return;
        }
        _doNotDisturbCandidate = null;
        if (_doNotDisturb is not null && Native.IsForegroundCoveringScreen(_hwnd))
        {
            // Windows сама включает «Не беспокоить» при полноэкранных окнах (например, Telegram): запоминаем тихо.
            _doNotDisturb = quiet;
            InfoFocus.SetVisible(quiet);
            return;
        }
        bool first = _doNotDisturb == null;
        _doNotDisturb = quiet;
        InfoFocus.SetVisible(quiet);
        if (first) return;

        FocusIcon.Fill = FocusText.Foreground = quiet ? _indigo : _dim;
        FocusText.Text = quiet ? IslandLocale.T("shell.on","Вкл.") : IslandLocale.T("shell.off","Выкл.");
        ShowTransient(View.Focus, FocusSeconds);

        IEasingFunction ease = quiet ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } : new CubicEase { EasingMode = EasingMode.EaseOut };
        var swing = new DoubleAnimation(quiet ? -80 : 0, quiet ? 0 : 24, Ms(quiet ? 620 : 420)) { BeginTime = FadeInDelay, EasingFunction = ease };
        var grow = new DoubleAnimation(quiet ? 0.4 : 1, quiet ? 1 : 0.84, Ms(quiet ? 520 : 420)) { BeginTime = FadeInDelay, EasingFunction = ease };
        FocusTurn.BeginAnimation(RotateTransform.AngleProperty, swing);
        FocusSize.AnimateScale(grow);
    }
}
