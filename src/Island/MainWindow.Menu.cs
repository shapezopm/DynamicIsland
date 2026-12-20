using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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

    void Actions_Click(object sender,RoutedEventArgs e) => ShowPanel(Panel.Actions);

    void Alerts_Click(object sender,RoutedEventArgs e)
    {
        Settings.Alerts = !Settings.Alerts;
        AlertsSwitch.Set(Settings.Alerts,true);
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
            ActivityCount.Text = _activities.Length > 0 ? _activities.Length.ToString() : Settings.GameMode ? "Пауза" : "";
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
        UpdateFinishText.Text = "Обновление завершено!";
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
        UpdateFinishText.Text = "Перезапускаю остров...";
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

    void RefreshUpdatePage()
    {
        Updater.Stage stage = _updater.State;
        bool loading = UpdateLoading;
        bool found = loading || stage == Updater.Stage.Available
            || stage == Updater.Stage.Checking && _updater.LatestVersion > Updater.CurrentVersion;
        Version version = found ? _updater.LatestVersion! : Updater.CurrentVersion;

        if (LoadedPage(View.Menu)) SettingsUpdateText.SetVisible(found);
        if (LoadedPage(View.Menu)) SettingsUpdateLabel.Foreground = found ? _orange : Brushes.White;
        if (LoadedPage(View.Menu)) SettingsUpdateIcon.Fill = SettingsUpdateChevron.Fill = found ? _orange : _dim;
        if (LoadedPage(View.Settings))
        {
            UpdateRowLabel.Foreground = found ? _orange : Brushes.White;
            UpdateRowIcon.Fill = UpdateRowChevron.Fill = found ? _orange : _dim;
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
            Updater.Stage.Checking => "проверяю…",
            Updater.Stage.Unconfigured or Updater.Stage.Latest => "У вас последняя версия",
            Updater.Stage.Failed => "не получилось",
            _ => found ? "вместо " + Updater.CurrentVersion : "",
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
            Updater.Stage.Available => "Обновить и перезапустить",
            Updater.Stage.Checking => "Проверяю…",
            Updater.Stage.Failed => "Попробовать ещё раз",
            _ => "Проверить ещё раз",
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
        if (LoadedPage(View.Update)) UpdateBytes.Text = $"{_updater.DownloadedBytes >> MegabyteShift} из {_updater.TotalBytes >> MegabyteShift} МБ";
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
        double workHeight = SystemParameters.WorkArea.Height;
        if (PresentationSource.FromVisual(this) is not null)
        {
            Rect workArea = Native.WorkAreaAt(PointToScreen(new Point(ActualWidth / 2, 0)));
            if (!workArea.IsEmpty) workHeight = workArea.Height / VisualTreeHelper.GetDpi(this).DpiScaleY;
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

    void KaraokeStyle_Click(object sender,RoutedEventArgs e)
    {
        int choice=KaraokeStyle.PickUnderPointer();
        Settings.KaraokeMd3=choice<0 ? !Settings.KaraokeMd3 : choice==1;
        KaraokeStyle.Set(Settings.KaraokeMd3?1:0,true);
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

    void SeekStyleRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(SeekStyleTiles);

    void SeekStyleTile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Content: SeekPreview preview }) return;
        Settings.LineBar = preview.Kind == SeekPreviewKind.Lines;
        Settings.SeekWave = preview.Kind == SeekPreviewKind.Wave;
        RefreshLookPage();
        SyncSeekStyle(true);
    }

    void SeekHoverRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(SeekHoverTiles);

    void SeekHoverTile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { Content: SeekPreview preview } tile || !SupportsSeekHover(preview.Kind)) return;
        if (UseTrackShape)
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

    static bool SupportsSeekHover(SeekPreviewKind kind) => UseTrackShape ? kind is SeekPreviewKind.Glow or SeekPreviewKind.Relief
        : Settings.SeekWave ? kind is SeekPreviewKind.WaveSwell or SeekPreviewKind.WavePulse or SeekPreviewKind.WaveRipples
        : kind is SeekPreviewKind.Magnifier or SeekPreviewKind.Lift or SeekPreviewKind.Ripple;

    void RefreshSeekHoverTiles()
    {
        SeekPreviewKind? lineEffect = Settings.SeekHover switch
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
                System.Windows.Automation.AutomationProperties.SetItemStatus(tile, selected ? "Включено" : "Выключено");
            }
            if (selected) labels.Add((string)tile.Tag);
        }
        SeekHoverText.Text = labels.Count == 0 ? "Выключено" : string.Join(" + ", labels);
    }

    void AccentRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(AccentTiles);

    void SeekAccentRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(SeekAccentTiles);

    void CompactTrackAccentRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(CompactTrackAccentTiles);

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
        SlideLookTiles(SeekHoverTiles, SeekHoverChevron);
        SlideLookTiles(AccentTiles, AccentChevron);
        SlideLookTiles(SeekAccentTiles, SeekAccentChevron);
        SlideLookTiles(CompactTrackAccentTiles, CompactTrackAccentChevron);
    }

    void SlideLookTiles(Border tiles, Icon chevron)
    {
        // Высота раскрытия задаётся в XAML через Tag (у строк с цветами она меньше плиток).
        double height = tiles.Tag is string tag ? double.Parse(tag, System.Globalization.CultureInfo.InvariantCulture) : LookTilesHeight;
        SlideSettingsTiles(tiles, chevron, height, () => tiles == _openLookTiles);
    }

    static void SlideSettingsTiles(Border tiles, Icon chevron, double height, Func<bool> isOpen)
    {
        bool open = isOpen();
        if (!open && tiles.Visibility != Visibility.Visible) return;
        // The template can share a frozen transform between instances.
        if (chevron.RenderTransform.IsFrozen)
            chevron.RenderTransform = chevron.RenderTransform.Clone();

        if (!SystemParameters.ClientAreaAnimation)
        {
            tiles.BeginAnimation(HeightProperty, null);
            tiles.Child.BeginAnimation(OpacityProperty, null);
            chevron.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, null);
            tiles.Height = open ? height : 0;
            tiles.Child.Opacity = open ? 1 : 0;
            ((RotateTransform)chevron.RenderTransform).Angle = open ? 90 : 0;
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
        chevron.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open ? 90 : 0, Ms(240)) { EasingFunction = ease });
    }

    double LookOverflow => Math.Max(LookRows.ActualHeight + LookRows.Margin.Top + LookRows.Margin.Bottom - LookView.Height, 0);

    void LookRows_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _appliedLookScroll = double.NaN;
        double reveal = _openLookTiles == null ? 0
            : _openLookTiles.TranslatePoint(new Point(0, _openLookTiles.ActualHeight), LookRows).Y + LookRows.Margin.Top + LookRows.Margin.Bottom - LookView.Height;
        _lookScroll.Target = Math.Clamp(Math.Max(_lookScroll.Target, reveal), 0, LookOverflow);
        _lookLayoutDirty = true;
        _shapeLoop.Start();
    }

    void ScrollLook(int notches)
    {
        _lookScroll.Target = Math.Clamp(_lookScroll.Target + notches * LookWheelStep, 0, LookOverflow);
        StartShapeLoop();
    }

    void ShrinkLookEdges(double scrolled)
    {
        double height = LookView.Height, overflow = LookOverflow, top = LookRows.Margin.Top;
        foreach (FrameworkElement row in LookRows.Children)
        {
            if (row.Visibility == Visibility.Collapsed) continue;
            double middle = VisualTreeHelper.GetOffset(row).Y + top + row.ActualHeight / 2 - scrolled;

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
        if (!LoadedPage(View.Look)) return;
        double scrolled = _lookScroll.Value;
        if (!LookView.IsVisible || _appliedLookScroll == scrolled) return;
        _appliedLookScroll = scrolled;
        LookEdgeTop.Color = EdgeFade(scrolled);
        LookEdgeBottom.Color = EdgeFade(LookOverflow - scrolled);
        ShrinkLookEdges(scrolled);
        if (LookMove.Y == -scrolled) return;

        LookMove.Y = -scrolled;
        if (_view == View.Look && LookRows.IsMouseOver) LookRows.FollowPointer();
    }

    void Accent_Click(object sender, RoutedEventArgs e)
    {
        Settings.Accent = SwatchColor((RadioButton)sender);
        RefreshLookPage();
        SyncAccent();
        SyncRim();
    }

    void SeekAccent_Click(object sender, RoutedEventArgs e)
    {
        Settings.SeekAccent = SwatchColor((RadioButton)sender);
        RefreshLookPage();
        SyncSeekAccent();
    }

    void CompactTrackAccent_Click(object sender, RoutedEventArgs e)
    {
        Settings.CompactTrackAccent = SwatchColor((RadioButton)sender);
        RefreshColorSwatches(CompactTrackAccentStrip, CompactTrackAccentText, Settings.CompactTrackAccent);
        SyncCompactTrackAccent();
    }

    static Color? SwatchColor(RadioButton dot) => dot.Background is SolidColorBrush brush ? brush.Color : null;

    static void RefreshColorSwatches(UniformGrid palette, TextBlock label, Color? selected)
    {
        foreach (RadioButton dot in palette.Children)
        {
            if (SwatchColor(dot) != selected) continue;
            dot.IsChecked = true;
            label.Text = (string)dot.Tag;
            break;
        }
    }

    void RefreshLookPage()
    {
        if (!LoadedPage(View.Look)) return;
        RefreshLyricFxPage();
        SizeText.Text = Settings.Scale + "%";
        GapText.Text = Settings.Gap + " px";
        SizeSlider.Set(Settings.Scale, LookView.IsVisible);
        GapSlider.Set(Settings.Gap, LookView.IsVisible);
        var equalizerTile = (RadioButton)EqualizerStrip.Children[Settings.Prism ? 2 : Settings.Dots ? 1 : 0];
        equalizerTile.IsChecked = true;
        EqualizerText.Text = (string)equalizerTile.Tag;
        SeekPreviewKind seekStyle = Settings.SeekWave ? SeekPreviewKind.Wave : Settings.LineBar ? SeekPreviewKind.Lines : SeekPreviewKind.TrackShape;
        foreach (RadioButton tile in SeekStyleStrip.Children)
        {
            if (tile.Content is not SeekPreview preview || preview.Kind != seekStyle) continue;
            tile.IsChecked = true;
            SeekStyleText.Text = (string)tile.Tag;
            break;
        }
        RefreshSeekHoverTiles();
        KaraokeStyle.Set(Settings.KaraokeMd3?1:0,LookView.IsVisible);
        MiniProgressSwitch.Set(Settings.MiniProgress, LookView.IsVisible);
        int selected = SelectedGlass;
        for (int i = 0; i < GlassStrip.Children.Count; i++)
            ((RadioButton)GlassStrip.Children[i]).IsChecked = i == selected;
        GlassText.Text = selected < 0 ? "Выкл" : (string)((RadioButton)GlassStrip.Children[selected]).Tag;
        ((RadioButton)BackdropStrip.Children[(int)Settings.Backdrop]).IsChecked = true;
        ((RadioButton)LyricChangeStrip.Children[(int)Settings.LyricChange]).IsChecked = true;
        ((RadioButton)HoverStrip.Children[(int)Settings.Hover]).IsChecked = true;
        BackdropText.Text = Settings.Backdrop switch
        {
            Backdrop.Aurora => "Орбита",
            Backdrop.Matrix => "Матрица",
            Backdrop.Stars => "Звёзды",
            Backdrop.MatrixAndStars => "Матрица и звёзды",
            _ => "Свечение",
        };
        LyricChangeText.Text = Settings.LyricChange switch
        {
            LyricChange.Wave => "Волна по буквам",
            LyricChange.Drum => "Барабан по словам",
            _ => "Плавно",
        };
        HoverText.Text = Settings.Hover switch
        {
            Hover.Magnet => "Магнит",
            Hover.Flow => "Перетекание",
            _ => "Диск",
        };
        RefreshColorSwatches(AccentStrip, AccentText, Settings.Accent);
        RefreshColorSwatches(SeekAccentStrip, SeekAccentText, Settings.SeekAccent);
        RefreshColorSwatches(CompactTrackAccentStrip, CompactTrackAccentText, Settings.CompactTrackAccent);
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
