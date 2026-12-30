using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    const double UpdatePagePadding = 14, UpdateNotesMaxHeight = 324, UpdateNotesCaptionHeight = 22;
    const int MegabyteShift = 20;
    const double LookHeight = 430, LookTilesHeight = 72, LookWheelStep = 80;
    const double LookEdgeZone = 70, LookEdgeScale = 0.8;
    const int LargestScale = 130, ScaleStep = 5;
    const int LargestGap = 24, GapStep = 2;

    const int PointerLyricOff = 0, FirstPointerLyricShape = 1;

    Border? _openLookTiles;
    readonly Spring _lookScroll = new(0, 260, 30);
    readonly Spring _updateNotesScroll = new(0, 260, 30);
    bool _lookLayoutDirty;
    double _appliedLookScroll = double.NaN;

    void SettingsRow_Click(object sender, RoutedEventArgs e) => ShowPanelAndCheckUpdate(Panel.Settings);

    void LoadingAction_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_view == View.Loading && UpdateLoading) ShowPanel(Panel.Update);
    }

    void UpdateRow_Click(object sender, RoutedEventArgs e)
    {
        RefreshUpdatePage();
        ShowPanel(Panel.Update);
        _ = CheckUpdatesAsync(force: true);
    }

    static string ReleaseRepository => Updater.Repository is { } repository && Updater.IsRepository(repository)
        ? repository : "shapezopm/DynamicIsland";

    void UpdateDownload_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        OpenLink(new Uri($"https://github.com/{ReleaseRepository}/releases/latest"));
    }

    void UpdateBack_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.Settings);

    void LookRow_Click(object sender, RoutedEventArgs e)
    {
        _lookScroll.Snap(0);
        _appliedLookScroll = double.NaN;
        ShowPanel(Panel.Look);
    }

    void MenuBack_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.Menu);

    void MenuTitle_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.Player);

    void Exit_Click(object sender, RoutedEventArgs e) => Exit();

    void ShowPanelAndCheckUpdate(Panel panel)
    {
        ShowPanel(panel);
        _ = CheckUpdatesAsync();
    }

    void Autostart_Click(object sender, RoutedEventArgs e)
    {
        try { Autostart.Set(!Autostart.Enabled); }
        catch (Exception ex) { App.Log(ex); }
        UpdateSwitches(true);
    }

    void Lyrics_Click(object sender, RoutedEventArgs e)
    {
        Settings.Lyrics = !Settings.Lyrics;
        UpdateSwitches(true);
        TrackLyrics();
    }

    async void LyricsRetry_Click(object sender, RoutedEventArgs e)
    {
        try { await _lyrics.RetryAsync(); }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
    }

    void LyricsRow_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.LyricsSettings);
    void LyricsSettingsBack_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.Settings);

    void SourcesRow_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.Sources);



    void LyricEffects_Click(object sender, RoutedEventArgs e)
    {
        Settings.LyricEffects = !Settings.LyricEffects;
        UpdateSwitches(true);
        RebuildPlayerLyrics();
    }

    void UnsyncedLyrics_Click(object sender, RoutedEventArgs e)
    {
        Settings.UnsyncedLyrics = !Settings.UnsyncedLyrics;
        UpdateSwitches(true);
        // The same document may stay current; force the presentation to re-read the setting.
        _playerPresentationResult = null;
        RefreshLyricsPresentation();
        UpdateLyric();
    }

    void LyricParting_Click(object sender, RoutedEventArgs e)
    {
        Settings.LyricParting = !Settings.LyricParting;
        UpdateSwitches(true);
        StirLyrics();
    }

    void KaraokeProgress_Click(object sender,RoutedEventArgs e)
    {
        Settings.KaraokeProgress=!Settings.KaraokeProgress;
        KaraokeProgressSwitch.Set(Settings.KaraokeProgress,true);
    }

    void Smart_Click(object sender, RoutedEventArgs e)
    {
        ShowPanel(Panel.Smart);
        SyncSmart(false);
    }

    void Actions_Click(object sender,RoutedEventArgs e) => ShowPanel(Panel.Actions);

    void Alerts_Click(object sender,RoutedEventArgs e)
    {
        Settings.Alerts = !Settings.Alerts;
        AlertsSwitch.Set(Settings.Alerts,true);
        RefreshSmartShelf();
        if (!Settings.Alerts)
        {
            _notifications.RemoveAll(n => n.View is View.Notice or View.Message);
            _noticeEnd=0;
            RefreshScreens();
        }
    }

    void Rim_Click(object sender, RoutedEventArgs e)
    {
        Settings.Rim = !Settings.Rim;
        UpdateSwitches(true);
        SyncRim();
    }

    void AppVolume_Click(object sender, RoutedEventArgs e)
    {
        Settings.AppVolume = !Settings.AppVolume;
        UpdateSwitches(true);
    }

    void Screens_Click(object sender, RoutedEventArgs e)
    {
        CloseScreenPicker();
        RefreshFlex();
        ShowPanel(Panel.Flex);
    }

    void Fullscreen_Click(object sender, RoutedEventArgs e)
    {
        Settings.HideFullscreen = !Settings.HideFullscreen;
        UpdateSwitches(true);
        CheckFullscreen();
    }

    void UpdateSwitches(bool animate)
    {
        SyncDiscordSwitches(animate);
        if (LoadedPage(View.LyricsSettings))
        {
            LyricsSwitch.Set(Settings.Lyrics, animate);
            LyricEffectsSwitch.Set(Settings.LyricEffects, animate);
            UnsyncedLyricsSwitch.Set(Settings.UnsyncedLyrics, animate);
            PointerLyricSegments.Set(Settings.PointerLyric ? FirstPointerLyricShape + (int)Settings.PointerLyricShape : PointerLyricOff, animate);
            LyricPartingSwitch.Set(Settings.LyricParting, animate);
        }
        if (LoadedPage(View.Look)) RimSwitch.Set(Settings.Rim, animate);
        if (LoadedPage(View.Actions))
        {
            AlertsSwitch.Set(Settings.Alerts,animate);
            ((Toggle)ActionsView.FindName("AutoUpdateSwitch")).Set(Settings.AutoUpdate,animate);
            ((Toggle)ActionsView.FindName("OperationsSwitch")).Set(Settings.Activities,animate);
            KaraokeProgressSwitch.Set(Settings.KaraokeProgress,animate);
            AppVolumeSwitch.Set(Settings.AppVolume, animate);
        }
        if (LoadedPage(View.Settings))
        {
            WeatherSwitch.Set(Settings.Weather, animate);
            ShelfSwitch.Set(Settings.ShelfEnabled, animate);
        }
        if (LoadedPage(View.Menu))
        {
            ((Button)MenuView.FindName("OperationsRow")).SetVisible(Settings.Activities);
            ActivityCount.Text = _activities.Length > 0 ? _activities.Length.ToString() : Settings.GameMode ? IslandLocale.T("system.pause","Пауза") : "";
            ShelfMenuRow.Visibility = Settings.ShelfEnabled ? Visibility.Visible : Visibility.Collapsed;
            MenuRows.Measure(new Size(MenuView.Width, double.PositiveInfinity));
            MenuView.Height = Math.Ceiling(MenuRows.DesiredSize.Height);
        }
        if (LoadedPage(View.Actions)) FullscreenSwitch.Set(Settings.HideFullscreen, animate);
        if (LoadedPage(View.Settings)) AutostartSwitch.Set(Autostart.Enabled, animate);
    }

    bool UpdateLoading => _updater.State == Updater.Stage.Loading;

    async Task CheckUpdatesAsync(bool force = false)
    {
        await _updater.CheckAsync(force);
        if (IsLoaded && Settings.AutoUpdate && _updater.State == Updater.Stage.Available)
            await InstallUpdateAsync();
    }

    bool _showingUpdateFinish;

    async Task InstallUpdateAsync()
    {
        if (await _updater.InstallAsync(ShowUpdateFinishAsync)) Exit();
        else if (_showingUpdateFinish) ResetUpdateFinish();
    }

    static void SlideUpdate(UIElement element, bool enter, int delay = 0)
    {
        var offset = new TranslateTransform();
        element.RenderTransform = offset;
        var ease = new CubicEase { EasingMode = enter ? EasingMode.EaseOut : EasingMode.EaseIn };
        var wait = TimeSpan.FromMilliseconds(delay);
        var run = TimeSpan.FromMilliseconds(enter ? 310 : 165);
        offset.BeginAnimation(TranslateTransform.YProperty, Delayed(enter ? 9 : 0, enter ? 0 : -7, wait, run, ease));
        element.BeginAnimation(OpacityProperty, Delayed(enter ? 0 : 1, enter ? 1 : 0, wait, run, ease));
    }

    void UpdateLoad_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true) SlideUpdate((UIElement)sender, true);
    }

    async Task ShowUpdateFinishAsync()
    {
        _showingUpdateFinish = true;
        LoadingView.Width = 254;
        LoadingAction.SetVisible(false);
        LoadingText.Text = "100%";
        UpdateFinishText.Margin = new Thickness(0,0,50,0);
        UpdateFinishText.Text = IslandLocale.T("system.updDone","Обновление завершено!");
        UpdateFinishText.SetVisible(true);
        ShowPanel(Panel.None);
        UpdateTargets();
        SlideUpdate(UpdateFinishText, true, 95);
        SlideUpdate(LoadingText, true, 155);
        await Task.Delay(1820);
        SlideUpdate(UpdateFinishText, false);
        SlideUpdate(LoadingText, false);
        await Task.Delay(180);
        LoadingText.SetVisible(false);
        UpdateFinishText.Margin = default;
        UpdateFinishText.Text = IslandLocale.T("system.restarting","Перезапускаю остров...");
        SlideUpdate(UpdateFinishText, true);
        await Task.Delay(1330);
        SlideUpdate(UpdateFinishText, false);
        await Task.Delay(170);
    }

    void ResetUpdateFinish()
    {
        _showingUpdateFinish = false;
        LoadingView.Width = PillShapes[View.Loading].Width;
        UpdateFinishText.SetVisible(false);
        LoadingText.BeginAnimation(OpacityProperty, null);
        LoadingText.ClearValue(RenderTransformProperty);
        LoadingAction.SetVisible(true);
        LoadingText.SetVisible(true);
        UpdateView();
        UpdateTargets();
    }

    void AutoUpdate_Click(object sender, RoutedEventArgs e)
    {
        Settings.AutoUpdate = !Settings.AutoUpdate;
        UpdateSwitches(true);
        if (Settings.AutoUpdate) _ = CheckUpdatesAsync(force: _updater.State != Updater.Stage.Available);
    }

    async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_updater.State == Updater.Stage.Available)
        {
            await InstallUpdateAsync();
        }
        else await CheckUpdatesAsync(force: true);
    }

    void SetUpdateRowInk(DynamicIsland.Icon glyph, DynamicIsland.Icon chevron, bool hasUpdate)
    {
        if (hasUpdate) glyph.Fill = chevron.Fill = _orange;
        else
        {
            glyph.ClearValue(DynamicIsland.Icon.FillProperty);
            chevron.ClearValue(DynamicIsland.Icon.FillProperty);
        }
    }

    void RefreshUpdatePage()
    {
        Updater.Stage stage = _updater.State;
        bool loading = UpdateLoading;
        bool found = loading || stage == Updater.Stage.Available
            || stage == Updater.Stage.Checking && _updater.LatestVersion > Updater.CurrentVersion;
        Version version = found ? _updater.LatestVersion! : Updater.CurrentVersion;

        if (LoadedPage(View.Menu))
        {
            bool gift=Settings.SeasonAvailable && SeasonAssetPresent;
            UpdateMenuBadgeLocale(found);
            SettingsUpdateText.SetVisible(found || gift);
            SettingsUpdateLabel.Foreground = found || gift ? _orange : Brushes.White;
            SetUpdateRowInk(SettingsUpdateIcon, SettingsUpdateChevron, found || gift);
        }
        if (LoadedPage(View.Settings))
        {
            UpdateRowLabel.Foreground = found ? _orange : Brushes.White;
            SetUpdateRowInk(UpdateRowIcon, UpdateRowChevron, found);
            UpdateText.Foreground = found ? _orange : _dim;
            UpdateText.Text = loading ? _updater.Percent + "%" : "v" + version;
        }

        if (!LoadedPage(View.Update))
        {
            if (loading) ShowUpdateProgress();
            if (IsLoaded && (_view == View.Loading) != loading) UpdateView();
            return;
        }
        UpdateVersion.Text = version.ToString();
        UpdateFrom.Text = stage switch
        {
            Updater.Stage.Checking => IslandLocale.T("system.checking","проверяю…"),
            Updater.Stage.Unconfigured or Updater.Stage.Latest => IslandLocale.T("system.latest","У вас последняя версия"),
            Updater.Stage.Failed => IslandLocale.T("system.failed","не получилось"),
            _ => found ? IslandLocale.F("system.instead","вместо {0}",Updater.CurrentVersion) : "",
        };
        string notes = _updater.NotesFor(version);
        UpdateNotes.SetVisible(notes.Length > 0);
        if (UpdateNotesText.Text != notes) _updateNotesScroll.Snap(0);
        UpdateNotesText.Text = notes;

        UpdateActions.SetVisible(stage != Updater.Stage.Unconfigured);
        UpdateButton.SetVisible(!loading);
        UpdateButton.IsEnabled = stage != Updater.Stage.Checking;
        UpdateLoad.SetVisible(loading);
        UpdateButton.Content = stage switch
        {
            Updater.Stage.Available => IslandLocale.T("system.updateRestart","Обновить и перезапустить"),
            Updater.Stage.Checking => IslandLocale.T("system.checking","Проверяю…"),
            Updater.Stage.Failed => IslandLocale.T("welcome.retry","Попробовать ещё раз"),
            _ => IslandLocale.T("system.checkAgain","Проверить ещё раз"),
        };
        if (found) UpdateButton.Background = _orange;
        else UpdateButton.ClearValue(BackgroundProperty);
        UpdateButton.Foreground = found ? Brushes.Black : Brushes.White;

        if (loading) ShowUpdateProgress();
        FitUpdatePage();
        if (IsLoaded && (_view == View.Loading) != loading) UpdateView();
    }

    void ShowUpdateProgress()
    {
        int percent = _updater.Percent;
        if (LoadedPage(View.Update)) UpdateBytes.Text = IslandLocale.F("system.sizeProgress","{0} из {1} МБ",_updater.DownloadedBytes >> MegabyteShift,_updater.TotalBytes >> MegabyteShift);
        LoadingText.Text = percent + "%";
        void Fill(Ring ring)
        {
            double target = percent / 100.0;
            if (ring.Progress == target) return;
            var fill = new DoubleAnimation(target, Ms(260)) { EasingFunction = new QuadraticEase() };
            ring.BeginAnimation(Ring.ProgressProperty, fill);
            if (!ring.IsVisible || ring.RenderTransform is not ScaleTransform scale || scale.HasAnimatedProperties) return;
            if (scale.IsFrozen) ring.RenderTransform = scale = scale.Clone();
            var pulse = new DoubleAnimation(1, 1.075, Ms(320))
            {
                AutoReverse = true, FillBehavior = FillBehavior.Stop,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            pulse.Completed += (_, _) =>
            {
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            };
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
            pulse.From = -1;
            pulse.To = -1.075;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        }
        if (LoadedPage(View.Update)) Fill(UpdateRing);
        Fill(LoadingRing);
    }

    void FitUpdatePage()
    {
        double workHeight = _dockSide>=2?SystemParameters.WorkArea.Width:SystemParameters.WorkArea.Height;
        if (PresentationSource.FromVisual(this) is not null)
        {
            Rect workArea = Native.WorkAreaAt(PointToScreen(new Point(ActualWidth / 2, 0)));
            if (!workArea.IsEmpty) workHeight = (_dockSide>=2?workArea.Width:workArea.Height) / VisualTreeHelper.GetDpi(this).DpiScaleY;
        }
        double halfScreen = workHeight / (2 * Settings.Scale / 100.0);
        UpdateNotesBox.MaxHeight = Math.Clamp(halfScreen - UpdateNotesCaptionHeight, 0, UpdateNotesMaxHeight);
        UpdateBody.Measure(new Size(UpdatePage.Width, double.PositiveInfinity));
        double height = Math.Ceiling(UpdateBody.DesiredSize.Height) + UpdatePagePadding;
        if (height == UpdatePage.Height) return;

        UpdatePage.Height = height;
        if (_view == View.Update) UpdateTargets();
    }

    double UpdateNotesOverflow => Math.Max(UpdateNotesText.ActualHeight - UpdateNotesBox.ActualHeight, 0);

    void ScrollUpdateNotes(int notches)
    {
        _updateNotesScroll.Target = Math.Clamp(_updateNotesScroll.Target + notches * LookWheelStep, 0, UpdateNotesOverflow);
        StartShapeLoop();
    }

    void ApplyUpdateNotesScroll()
    {
        if (!LoadedPage(View.Update) || !UpdatePage.IsVisible) return;
        double scrolled = Math.Clamp(_updateNotesScroll.Value, 0, UpdateNotesOverflow);
        UpdateNotesMove.Y = -scrolled;
        UpdateNotesEdgeTop.Color = EdgeFade(scrolled);
        UpdateNotesEdgeBottom.Color = EdgeFade(UpdateNotesOverflow - scrolled);
    }

    void SizeSlider_Changed(object? sender, EventArgs e) => SetScale((int)SizeSlider.Value);

    void GapSlider_Changed(object? sender, EventArgs e) => SetGap((int)GapSlider.Value);

    void SetScale(int percent)
    {
        int was = Settings.Scale;
        Settings.Scale = percent;
        if (Settings.Scale != was) ApplyLook();
    }

    void SetGap(int px)
    {
        int was = Settings.Gap;
        Settings.Gap = px;
        if (Settings.Gap != was)
        {
            ApplyLook();
        }
    }

    void EqualizerTile_Click(object sender, RoutedEventArgs e)
    {
        int selection = EqualizerStrip.Children.IndexOf((UIElement)sender);
        Eq.Dots = Settings.Dots = selection == 1;
        Eq.Prism = Settings.Prism = selection == 2;
        foreach (RadioButton tile in GlassStrip.Children)
            if (tile.Content is GlassPreview preview) preview.InvalidateVisual();
        RefreshLookPage();
    }

    void KaraokeStyleRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(KaraokeStyleTiles);

    void KaraokeStyleTile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Content: KaraokeRailPreview preview }) return;
        Settings.KaraokeRailStyle = preview.Kind;
        RefreshKaraokeStyleTiles(animate: true);
        _karaokePage?.RefreshRailStyle();
    }

    void RefreshKaraokeStyleTiles(bool animate = false)
    {
        foreach (RadioButton tile in KaraokeStyleStrip.Children)
        {
            bool selected = tile.Content is KaraokeRailPreview preview && preview.Kind == Settings.KaraokeRailStyle;
            tile.IsChecked = selected;
            if (selected) SetRailStyleCaption(KaraokeStyleText, SettingTileLabel(tile), animate);
        }
    }

    void MiniProgress_Click(object sender, RoutedEventArgs e)
    {
        Settings.MiniProgress = !Settings.MiniProgress;
        MiniProgressSwitch.Set(Settings.MiniProgress,true);
        UpdateMiniProgress();
    }

    void GlassRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(GlassTiles);

    static int SelectedGlass => GlassSession.Active ? 2 : !Settings.Glass ? -1 :
        Settings.TransparentGlass ? 2 : Settings.LiquidGlass ? 1 : 0;

    void GlassTile_Click(object sender, RoutedEventArgs e)
    {
        int choice = GlassStrip.Children.IndexOf((UIElement)sender);
        if (choice == SelectedGlass) choice = -1;
        GlassSession.Stop();
        Settings.Glass = choice >= 0;
        Settings.LiquidGlass = choice == 1;
        Settings.TransparentGlass = choice == 2;
        Body.InvalidateVisual();
        RefreshLookPage();
        SyncGlass(true);
        UpdateTargets();
    }

    void SeekStyleRow_Click(object sender, RoutedEventArgs e)
    {
        RefreshSeekStyleTiles();
        ToggleLookTiles(SeekStyleTiles);
    }

    void RefreshSeekStyleTiles(bool animate = false)
    {
        SeekPreviewKind kind = Settings.SeekIos ? SeekPreviewKind.Ios : Settings.SeekWave ? SeekPreviewKind.Wave :
            Settings.LineBar ? SeekPreviewKind.Lines : SeekPreviewKind.TrackShape;
        foreach (RadioButton tile in SeekStyleStrip.Children)
        {
            bool selected = tile.Content is SeekPreview preview && preview.Kind == kind;
            tile.IsChecked = selected;
            if (selected) SetRailStyleCaption(SeekStyleText, SettingTileLabel(tile), animate);
        }
    }

    static void SetRailStyleCaption(TextBlock caption, string value, bool animate)
    {
        bool same = caption.Text == value;
        bool motion = !same && animate && caption.IsVisible && caption.Text.Length > 0 &&
            SystemParameters.ClientAreaAnimation && !Settings.GameMode && !Settings.Economy;
        SetSettingsValue(caption, value);
        if (same) return;
        caption.BeginAnimation(OpacityProperty, motion ? new DoubleAnimation(0.65, 1, Ms(170))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        } : null);
    }

    void SeekStyleTile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Content: SeekPreview preview }) return;
        Settings.LineBar = preview.Kind == SeekPreviewKind.Lines;
        Settings.SeekWave = preview.Kind == SeekPreviewKind.Wave;
        Settings.SeekIos = preview.Kind == SeekPreviewKind.Ios;
        RefreshSeekStyleTiles(animate: true);
        RefreshLookPage();
        SyncSeekStyle(true);
    }

    void SeekHoverRow_Click(object sender, RoutedEventArgs e)
    {
        ToggleLookTiles(SeekHoverTiles);
    }

    void SeekHoverTile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { Content: SeekPreview preview } tile || !SupportsSeekHover(preview.Kind)) return;
        if (Settings.SeekIos)
        {
            Settings.SeekIosMagnifier = tile.IsChecked == true;
            if (!Settings.SeekIosMagnifier) SeekIosBar.ClearMagnifier();
        }
        else if (UseTrackShape)
        {
            TrackShapeHover effect = preview.Kind switch
            {
                SeekPreviewKind.Glow => TrackShapeHover.Glow,
                SeekPreviewKind.Relief => TrackShapeHover.Relief,
                _ => TrackShapeHover.None,
            };
            Settings.SeekTrackHover = tile.IsChecked == true ? Settings.SeekTrackHover | effect : Settings.SeekTrackHover & ~effect;
        }
        else if (Settings.SeekWave)
        {
            if (preview.Kind == SeekPreviewKind.WaveSwell) Settings.SeekHoverOn = tile.IsChecked == true;
            else
            {
                bool pulse = preview.Kind == SeekPreviewKind.WavePulse;
                bool active = pulse ? Settings.SeekWavePulse : Settings.SeekWaveRipples;
                Settings.SeekWavePulse = pulse && !active;
                Settings.SeekWaveRipples = !pulse && !active;
            }
        }
        else Settings.SeekHover = tile.IsChecked == false ? SeekHover.None : preview.Kind switch
        {
            SeekPreviewKind.Lift => SeekHover.Lift,
            SeekPreviewKind.Ripple => SeekHover.Wave,
            _ => SeekHover.Magnifier,
        };
        RefreshLookPage();
    }

    static bool SupportsSeekHover(SeekPreviewKind kind) => Settings.SeekIos
        ? kind == SeekPreviewKind.Magnifier
        : UseTrackShape ? kind is SeekPreviewKind.Glow or SeekPreviewKind.Relief
        : Settings.SeekWave ? kind is SeekPreviewKind.WaveSwell or SeekPreviewKind.WavePulse or SeekPreviewKind.WaveRipples
        : kind is SeekPreviewKind.Magnifier or SeekPreviewKind.Lift or SeekPreviewKind.Ripple;

    void RefreshSeekHoverTiles()
    {
        SeekPreviewKind? lineEffect = (Settings.SeekIos
            ? Settings.SeekIosMagnifier ? SeekHover.Magnifier : SeekHover.None
            : Settings.SeekHover) switch
        {
            SeekHover.Lift => SeekPreviewKind.Lift,
            SeekHover.Wave => SeekPreviewKind.Ripple,
            SeekHover.Magnifier => SeekPreviewKind.Magnifier,
            _ => null,
        };
        var labels = new List<string>(2);
        foreach (ToggleButton tile in SeekHoverStrip.Children)
        {
            if (tile.Content is not SeekPreview preview) continue;
            bool supported = SupportsSeekHover(preview.Kind);
            tile.SetVisible(supported);
            bool selected = supported && (preview.Kind switch
            {
                SeekPreviewKind.WaveSwell => Settings.SeekHoverOn,
                SeekPreviewKind.WavePulse => Settings.SeekWavePulse,
                SeekPreviewKind.WaveRipples => Settings.SeekWaveRipples,
                SeekPreviewKind.Glow => Settings.SeekTrackHover.HasFlag(TrackShapeHover.Glow),
                SeekPreviewKind.Relief => Settings.SeekTrackHover.HasFlag(TrackShapeHover.Relief),
                _ => preview.Kind == lineEffect,
            });
            tile.IsChecked = selected;
            if (preview.Kind is SeekPreviewKind.WavePulse or SeekPreviewKind.WaveRipples)
            {
                System.Windows.Automation.AutomationProperties.SetItemStatus(tile, selected ? IslandLocale.T("shell.on", "Вкл") : IslandLocale.T("shell.off", "Выкл"));
            }
            if (selected) labels.Add(SettingTileLabel(tile));
        }
        SetSettingsValue(SeekHoverText, labels.Count == 0 ? IslandLocale.T("shell.off", "Выкл") : string.Join(" + ", labels));
    }

    void AccentRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(AccentTiles);



    void EqualizerRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(EqualizerTiles);

    void BackdropRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(BackdropTiles);

    void LyricChangeRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(LyricChangeTiles);

    void HoverRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(HoverTiles);

    void BackdropTile_Click(object sender, RoutedEventArgs e)
    {
        Settings.Backdrop = (Backdrop)BackdropStrip.Children.IndexOf((UIElement)sender);
        RefreshLookPage();
        SyncBackdrop();
    }

    void LyricChangeTile_Click(object sender, RoutedEventArgs e)
    {
        Settings.LyricChange = (LyricChange)LyricChangeStrip.Children.IndexOf((UIElement)sender);
        RefreshLookPage();
    }

    void HoverTile_Click(object sender, RoutedEventArgs e)
    {
        Settings.Hover = (Hover)HoverStrip.Children.IndexOf((UIElement)sender);
        RefreshLookPage();
    }

    void ToggleLookTiles(Border tiles)
    {
        _openLookTiles = tiles == _openLookTiles ? null : tiles;
        _appliedLookScroll = double.NaN;
        SlideLookTiles(GlassTiles, GlassChevron);
        SlideLookTiles(EqualizerTiles, EqualizerChevron);
        SlideLookTiles(BackdropTiles, BackdropChevron);
        SlideLookTiles(LyricChangeTiles, LyricChangeChevron);
        SlideLookTiles(LyricFxTiles, LyricFxChevron);
        SyncLyricFxPreviews();
        SlideLookTiles(HoverTiles, HoverChevron);
        SlideLookTiles(SeekStyleTiles, SeekStyleChevron);
        SlideLookTiles(KaraokeStyleTiles, KaraokeStyleChevron);
        SlideLookTiles(SeekHoverTiles, SeekHoverChevron);
        SlideLookTiles(AccentTiles, AccentChevron);
    }

    void SlideLookTiles(Border tiles, Icon chevron) =>
        SlideRowTiles(tiles, chevron, () => tiles == _openLookTiles);

    static void SlideRowTiles(Border tiles, Icon chevron, Func<bool> isOpen)
    {
        // Высота раскрытия задаётся в XAML через Tag (у строк с цветами она меньше плиток).
        double height = tiles.Tag is string tag ? double.Parse(tag, System.Globalization.CultureInfo.InvariantCulture) : LookTilesHeight;
        SlideSettingsTiles(tiles, chevron, height, isOpen);
    }

    static void SlideSettingsTiles(Border tiles, Icon chevron, double height, Func<bool> isOpen, double openAngle = 90, bool animate = true)
    {
        bool open = isOpen();
        if (!open && tiles.Visibility != Visibility.Visible) return;
        // The template can share a frozen transform between instances.
        if (chevron.RenderTransform.IsFrozen)
            chevron.RenderTransform = chevron.RenderTransform.Clone();

        if (!animate || !SystemParameters.ClientAreaAnimation)
        {
            tiles.BeginAnimation(HeightProperty, null);
            tiles.Child.BeginAnimation(OpacityProperty, null);
            chevron.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, null);
            tiles.Height = open ? height : 0;
            tiles.Child.Opacity = open ? 1 : 0;
            ((RotateTransform)chevron.RenderTransform).Angle = open ? openAngle : 0;
            tiles.SetVisible(open);
            return;
        }

        tiles.Visibility = Visibility.Visible;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var slide = new DoubleAnimation(open ? height : 0, Ms(open ? 320 : 240)) { EasingFunction = ease };
        if (!open)
            slide.Completed += (_, _) =>
            {
                if (isOpen() || tiles.Height > 0) return;
                tiles.Visibility = Visibility.Collapsed;
            };
        tiles.BeginAnimation(HeightProperty, slide);
        tiles.Child.BeginAnimation(OpacityProperty, new DoubleAnimation(open ? 1 : 0, Ms(open ? 260 : 160)));
        chevron.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open ? openAngle : 0, Ms(240)) { EasingFunction = ease });
    }

    static double SettingsOverflow(RowList rows, double height) =>
        Math.Max(rows.ActualHeight + rows.Margin.Top + rows.Margin.Bottom - height, 0);

    double LookOverflow => SettingsOverflow(LookRows, LookView.Height);

    void LookRows_SizeChanged(object sender, SizeChangedEventArgs e) =>
        SettingsRowsChanged(LookRows, LookView.Height, _openLookTiles, _lookScroll, ref _appliedLookScroll);

    void SettingsRowsChanged(RowList rows, double height, Border? open, Spring scroll, ref double applied)
    {
        applied = double.NaN;
        double reveal = open == null ? 0
            : open.TranslatePoint(new Point(0, open.ActualHeight), rows).Y + rows.Margin.Top + rows.Margin.Bottom - height;
        scroll.Target = Math.Clamp(Math.Max(scroll.Target, reveal), 0, SettingsOverflow(rows, height));
        _lookLayoutDirty = true;
        _shapeLoop.Start();
    }

    void ScrollLook(int notches) => ScrollSettingsRows(_lookScroll, LookOverflow, notches);

    void ScrollSettingsRows(Spring scroll, double overflow, int notches)
    {
        scroll.Target = Math.Clamp(scroll.Target + notches * LookWheelStep, 0, overflow);
        StartShapeLoop();
    }

    static void ShrinkLookEdges(RowList rows, double top, double height, double scrolled, double overflow)
    {
        foreach (FrameworkElement row in rows.Children)
        {
            if (row.Visibility == Visibility.Collapsed) continue;
            double y = VisualTreeHelper.GetOffset(row).Y + top;
            if (row is Border { Child: RowList nested })
            {
                ShrinkLookEdges(nested, y + VisualTreeHelper.GetOffset(nested).Y, height, scrolled, overflow);
                continue;
            }
            double middle = y + row.ActualHeight / 2 - scrolled;

            if (row.RenderTransform is not ScaleTransform size)
            {
                row.RenderTransform = size = new ScaleTransform();
                row.RenderTransformOrigin = new Point(0.5, 0.5);
            }
            double next = ScrollEdgeScale(middle, height, scrolled, overflow);
            if (next != size.ScaleX) size.ScaleX = size.ScaleY = next;
        }
    }

    static double ScrollEdgeScale(double middle, double viewport, double offset, double overflow)
    {
        double shrink = Math.Max(ScrollEdgeStrength(middle, offset),
            ScrollEdgeStrength(viewport - middle, overflow - offset));
        return 1 - (1 - LookEdgeScale) * shrink;
    }

    static double ScrollEdgeStrength(double distance, double traveled) =>
        Math.Clamp(traveled / LookEdgeZone, 0, 1) * Smooth(1 - Math.Clamp(distance / LookEdgeZone, 0, 1));

    static double Smooth(double t) => t * t * (3 - 2 * t);

    void ApplyLookScroll()
    {
        if (LoadedPage(View.Look) && LookView.IsVisible && _appliedLookScroll != _lookScroll.Value)
        {
            _appliedLookScroll = _lookScroll.Value;
            ApplySettingsRows(View.Look, LookRows, LookView.Height, _appliedLookScroll,
                LookMove, LookEdgeTop, LookEdgeBottom);
        }
        ApplyHolidayScroll();
    }

    void ApplySettingsRows(View page, RowList rows, double height, double scrolled,
        TranslateTransform move, GradientStop top, GradientStop bottom)
    {
        double overflow = SettingsOverflow(rows, height);
        top.Color = EdgeFade(scrolled);
        bottom.Color = EdgeFade(overflow - scrolled);
        ShrinkLookEdges(rows, rows.Margin.Top, height, scrolled, overflow);
        if (move.Y == -scrolled) return;
        move.Y = -scrolled;
        if (_view == page && rows.IsMouseOver) rows.FollowPointer();
    }

    int _colorTarget;

    Segments ColorTarget => (Segments)LookView.FindName("ColorTarget");
    static int ColorTargetIndex(object sender) => ((Button)sender).Tag switch { "1" => 1, "2" => 2, "3" => 3, _ => 0 };

    void ColorTarget_MouseEnter(object sender, MouseEventArgs e) => ColorTarget.SetHover(ColorTargetIndex(sender));
    void ColorTarget_MouseLeave(object sender, MouseEventArgs e) => ColorTarget.SetHover(-1);

    void ColorTarget_Click(object sender, RoutedEventArgs e)
    {
        _colorTarget = ColorTargetIndex(sender);
        RefreshColors(true);
    }

    void Accent_Click(object sender, RoutedEventArgs e)
    {
        Settings.Accent = SwatchColor((RadioButton)sender);
        SyncAccent();
        RefreshColors(true);
    }

    void SeekAccent_Click(object sender, RoutedEventArgs e)
    {
        Settings.SeekAccent = SwatchColor((RadioButton)sender);
        SyncSeekAccent();
        RefreshColors(true);
    }

    void CompactTrackAccent_Click(object sender, RoutedEventArgs e)
    {
        Settings.CompactTrackAccent = SwatchColor((RadioButton)sender);
        SyncCompactTrackAccent();
        RefreshColors(true);
    }

    void MiniProgressAccent_Click(object sender, RoutedEventArgs e)
    {
        Settings.MiniProgressAccent = SwatchColor((RadioButton)sender);
        SyncMiniProgressTint();
        RefreshColors(true);
    }

    static Color? SwatchColor(RadioButton dot) => dot.Background is SolidColorBrush brush ? brush.Color : null;

    void RefreshColors(bool animate)
    {
        ColorTarget.Set(_colorTarget, animate && !Settings.GameMode);
        string Update(UniformGrid strip, int index, Color? color)
        {
            strip.Visibility = index == _colorTarget ? Visibility.Visible : Visibility.Collapsed;
            string label = IslandLocale.T("settings.accentCustom", "Свой цвет");
            foreach (RadioButton dot in strip.Children)
            {
                bool match = SwatchColor(dot) == color;
                dot.IsChecked = match;
                if (match) label = SettingTileLabel(dot);
            }
            return label;
        }
        string rim = Update(AccentStrip, 0, Settings.Accent);
        string bar = Update(SeekAccentStrip, 1, Settings.SeekAccent);
        string text = Update(CompactTrackAccentStrip, 2, Settings.CompactTrackAccent);
        string progress = Update((UniformGrid)LookView.FindName("MiniProgressAccentStrip"), 3, Settings.MiniProgressAccent);
        string outlineLabel = IslandLocale.T("xaml.outline", "Обводка");
        string barLabel = IslandLocale.T("xaml.bar", "Полоса");
        string trackLabel = IslandLocale.T("settings.accentTrackArtist", "Трек и артист");
        string progressLabel = IslandLocale.T("xaml.miniIslandProgress", "Прогресс в мини-острове");
        SetSettingsValue(AccentText, rim == bar && bar == text && text == progress ? rim :
            _colorTarget switch { 1 => $"{barLabel} · {bar}", 2 => $"{trackLabel} · {text}", 3 => $"{progressLabel} · {progress}", _ => $"{outlineLabel} · {rim}" });
        AccentText.ToolTip = $"{outlineLabel} — {rim}\n{barLabel} — {bar}\n{trackLabel} — {text}\n{progressLabel} — {progress}";
    }

    void RefreshLookPage()
    {
        if (!LoadedPage(View.Look)) return;
        SyncPackName();
        RefreshLyricFxPage();
        SyncCoverControls();
        SizeText.Text = Settings.Scale + "%";
        GapText.Text = Settings.Gap + " px";
        SizeSlider.Set(Settings.Scale, LookView.IsVisible);
        GapSlider.Set(Settings.Gap, LookView.IsVisible);
        var equalizerTile = (RadioButton)EqualizerStrip.Children[Settings.Prism ? 2 : Settings.Dots ? 1 : 0];
        equalizerTile.IsChecked = true;
        SetSettingsValue(EqualizerText, SettingTileLabel(equalizerTile));
        RefreshSeekStyleTiles();
        RefreshSeekHoverTiles();
        RefreshKaraokeStyleTiles();
        MiniProgressSwitch.Set(Settings.MiniProgress, LookView.IsVisible);
        int selected = SelectedGlass;
        for (int i = 0; i < GlassStrip.Children.Count; i++)
            ((RadioButton)GlassStrip.Children[i]).IsChecked = i == selected;
        SetSettingsValue(GlassText, selected < 0 ? IslandLocale.T("shell.off", "Выкл") : SettingTileLabel((RadioButton)GlassStrip.Children[selected]));
        ((RadioButton)BackdropStrip.Children[(int)Settings.Backdrop]).IsChecked = true;
        ((RadioButton)LyricChangeStrip.Children[(int)Settings.LyricChange]).IsChecked = true;
        ((RadioButton)HoverStrip.Children[(int)Settings.Hover]).IsChecked = true;
        SetSettingsValue(BackdropText, Settings.Backdrop switch
        {
            Backdrop.Aurora => IslandLocale.T("welcome.orbit", "Орбита"),
            Backdrop.Matrix => IslandLocale.T("welcome.matrix", "Матрица"),
            Backdrop.Stars => IslandLocale.T("welcome.stars", "Звёзды"),
            Backdrop.MatrixAndStars => IslandLocale.T("settings.matrixStars", "Матрица и звёзды"),
            _ => IslandLocale.T("welcome.glow", "Свечение"),
        });
        SetSettingsValue(LyricChangeText, Settings.LyricChange switch
        {
            LyricChange.Wave => IslandLocale.T("settings.lyricWave", "Волна по буквам"),
            LyricChange.Drum => IslandLocale.T("settings.lyricDrum", "Барабан по словам"),
            _ => IslandLocale.T("welcome.smooth", "Плавно"),
        });
        SetSettingsValue(HoverText, SettingTileLabel((RadioButton)HoverStrip.Children[(int)Settings.Hover]));
        RefreshColors(LookView.IsVisible);
    }

    void ApplyLook()
    {
        RefreshLookPage();
        SyncSeekAccent();
        _userScale.Target = Settings.Scale / 100.0;
        _topGap.Target = Settings.Gap;
        UpdateTargets();
    }
}
