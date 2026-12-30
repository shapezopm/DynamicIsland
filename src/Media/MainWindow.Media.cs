using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    const double FullCoverSize = 64, CoverRadius = 16;
    const double PausedCoverScale = 0.85;
    const double SkipMemorySeconds = 3;
    const double SourceSwitchCooldown = 0.25;
    const double EqFrameSeconds = 0.012;
    const double ReducedBackdropFrameSeconds = 1.0 / 30;
    const double ToastSeconds = 3.2;
    const double PeakFallback = 0.4;
    const double IconBlur = 6;
    static string UnknownArtist => IslandLocale.T("media.unknown", "Неизвестный исполнитель");
    static readonly Duration TintTime = Ms(450);

    readonly SpectrumService _spectrum = new();
    readonly float[] _bands = new float[SpectrumService.Bands];
    readonly SpectrumLevels _backdropLevels = new();
    readonly SolidColorBrush _accentBrush = new(Colors.White);
    readonly Spring _coverLeft = new(0), _coverTop = new(0), _coverSize = new(FullCoverSize);
    readonly Spring _barsRight = new(0), _barsCenterY = new(0), _barsWidth = new(1), _barsHeight = new(1), _barsOpen = new(0);
    readonly Spring _coverScale = new(1);
    readonly Spring _coverSnapX = new(0, 200, 28), _coverSnapY = new(0, 200, 28);
    readonly Spring[] _spotSprings;
    readonly FrameLoop _eqLoop;
    readonly bool _adaptivePlayerEffects = Environment.GetCommandLineArgs().Contains("--adaptive-player-effects");
    double _backdropElapsed;
    ImageSource? _cover;
    Color? _rimColor;
    Color[]? _appliedTrackPalette;
    (string Title, string Artist, string Album, string Source) _lastTrack;
    DateTime _lastPlayedAt = DateTime.MinValue;
    bool _shownPlaying;
    double _skipAt = -SkipMemorySeconds;
    double _sourceSwitchedAt = -SkipMemorySeconds;
    string _source = "", _sourceName = "";

    Color AccentColor => Settings.Accent ?? _media.Accent;

    bool IsEqVisible => !Settings.GameMode && MediaSpots.ContainsKey(_view) && !ShowingActivityRing && !_atEdge;

    partial void RefreshMediaLocale()
    {
        _playerPresentationResult=null;
        if(_playerPresentation != null) RefreshLyricsPresentation();
        _karaokePage?.RefreshLocale();
        if(_view==View.Karaoke && _karaokePage!=null) UpdateKaraoke();
        RefreshPreviewSample();
        RefreshIntegrationRowText();
        if (LoadedPage(View.BrowserMusic)) RefreshBrowserLikesStatus();
        if (LoadedPage(View.BrowserMusicGuide) && BrowserGuideError.Visibility==Visibility.Visible)
            BrowserGuideError.Text=(BrowserGuideError.Tag as string)=="media.extensionFolder"
                ? IslandLocale.F("media.openFail","Не удалось открыть: {0}",IslandLocale.T("media.extensionFolder","Папка расширения"))
                : IslandLocale.T("media.copyFailed","Не удалось скопировать. Попробуйте ещё раз.");
        if (_lyricsEditorOpen)
        {
            LyricsEditorBack.Content = _lyricsEditorRaw ? IslandLocale.T("media.rawLyrics","Оригинал текста") : IslandLocale.T("settings.lyrics","Текст песни");
            SyncLyricsEditorNote();
        }
        if(_panel==Panel.LyricsSources && LoadedPage(View.LyricsSources)) RefreshLyricsSourcePanel();
        if (_media.HasTrack && !PrivateMusic && !HoldingCallTrack && LoadedPage(View.MediaBig))
        {
            if(!_likeBusy){
                if(_likeTarget is {} target) SetTrackHeart(target,false);
                else if(_likeSnapshot!=null) ShowPendingHeart();
            }
            if (_trackLikeFeedbackUntil>0) TrackHeartFeedback.Text=_trackLikeFeedback.Failure;
            if (string.IsNullOrWhiteSpace(_media.Artist)) ArtistBig.Text = _sourceName.Length == 0 ? UnknownArtist : _sourceName+" · "+UnknownArtist;
            if (string.IsNullOrWhiteSpace(_media.Title)) TitleBig.Text = _media.Name;
        }
    }

    void PlayerSource_ToolTipOpening(object sender, ToolTipEventArgs e)
    {
        if (PrivateMusic || !_media.HasTrack) { e.Handled = true; return; }
        string name = SourceApp.Name(_media.Source);
        string timing = _media.PositionQuality switch
        {
            PositionQuality.MediaSession => IslandLocale.T("media.sourceWindows", "Время из медиасессии Windows"),
            PositionQuality.PlayerBar => IslandLocale.T("media.sourcePlayer", "Время из плеера"),
            PositionQuality.Estimated => IslandLocale.T("media.timeEst", "Время приблизительное"),
            _ => IslandLocale.T("media.timeMissing", "Приложение не передало позицию")
        };
        PlayerTrackHeader.ToolTip = string.IsNullOrWhiteSpace(name) ? timing : name + "\n" + timing;
    }

    void OnMediaChanged()
    {
        SyncDucking();
        if (!_seekLoop.Running) WakeSeek();
        RefreshIntegrationPlayback();
        UpdateMiniProgress();
        if (HoldingCallTrack)
        {
            UpdateView();
            return;
        }
        if (_view == View.MediaBig || _browserLikes?.Connected == true)
            RefreshTrackHeart();
        string title = _media.HasTrack ? _media.Name : "";
        var identity = (title, _media.Artist, _media.Album, _media.Source);
        bool newTrack = title.Length > 0 && identity != _lastTrack;
        _lastTrack = identity;

        bool asked = _clock.Elapsed.TotalSeconds - _sourceSwitchedAt < SkipMemorySeconds;
        string source = _media.Source;
        if ((newTrack || source != _source) && _view is View.MediaBig or View.Toast)
            SourceApp.Prepare(source, _media.Title, _media.Artist);
        bool turned = source != _source && asked;
        if (source != _source) _sourceName = asked ? SourceApp.Name(source) : "";
        else if (newTrack && !asked) _sourceName = "";
        _source = source;
        SyncTrackShape();

        string trackArtist = _media.Artist;
        string artist = string.IsNullOrWhiteSpace(trackArtist) ? UnknownArtist : LyricsArtistAliases.Canonicalize(trackArtist);
        string artistLabel = _sourceName.Length > 0 ? _sourceName + " · " + artist : artist;
        TitleBig.Text = title;
        ArtistBig.Text = artistLabel;

        if (_media.IsPlaying != _shownPlaying)
        {
            _shownPlaying = _media.IsPlaying;
            SwapIcons(_shownPlaying ? PlayIcon : PauseIcon, _shownPlaying ? PauseIcon : PlayIcon, MediaBigView.IsVisible);
        }
        if (_media.IsPlaying || turned) _lastPlayedAt = DateTime.UtcNow;

        bool skipped = newTrack && _clock.Elapsed.TotalSeconds - _skipAt < SkipMemorySeconds;
        if (!ClockPill && _media.HasTrack && !CallMediaEnabled && (turned || newTrack && (_media.IsPlaying || skipped)))
            EnqueueNotification(View.Toast, ToastSeconds, () =>
            {
                ToastTitle.Text = title;
                ToastArtist.Text = artistLabel;
            }, "media-toast", () => !CallMediaEnabled && _media.HasTrack
                && (turned || skipped || _media.IsPlaying) && _media.Name == title && _media.Artist == trackArtist && _media.Source == source);
        if (_activeNotification is not { View: View.Toast, IsRelevant: { } relevant } || relevant())
            SyncMediaCover();
        SyncTrackAccent();
        SyncRim();
        TrackLyrics();
        UpdateView();
        UpdateLyric();
    }

    void SyncMediaCover()
    {
        EnsureCustomCover();
        var next = _media.HasTrack && _customArt!=null && (Settings.ReplaceCover || _media.Art==null)
            ? _customArt.Frames[0] : _media.Art;
        if (ReferenceEquals(_cover,next)) { RunCoverFrames(); return; }
        _frameIndex=0;
        _coverTimer.Stop();
        _cover = next;
        Art.Show(_cover);
        RunCoverFrames();
    }

    static void SwapIcons(FrameworkElement leave, FrameworkElement enter, bool animate)
    {
        Duration quick = Ms(animate ? 150 : 0), slow = Ms(animate ? 360 : 0);

        leave.RenderTransform.AnimateScale(new DoubleAnimation(0.5, quick) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
        leave.BeginAnimation(OpacityProperty, new DoubleAnimation(0, quick));

        enter.RenderTransform.AnimateScale(new DoubleAnimation(0.5, 1, slow) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 } });
        enter.BeginAnimation(OpacityProperty, new DoubleAnimation(1, Ms(animate ? 200 : 0)));

        leave.Effect = enter.Effect = null;
        if (!animate) return;

        leave.AnimateBlur(0, IconBlur, quick);
        enter.AnimateBlur(IconBlur, 0, Ms(240));
    }

    void RememberSkip() => _skipAt = _clock.Elapsed.TotalSeconds;

    void SwitchSource(int direction)
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (now - _sourceSwitchedAt < SourceSwitchCooldown || !_media.SwitchSession(direction)) return;
        _sourceSwitchedAt = now;
        RememberSkip();
    }

    void SyncRim()
    {
        bool music = _media.HasTrack && (_media.Art != null || Settings.Accent != null) && (IsMediaActive || _view == View.MediaBig);
        bool obs = _view is View.Record or View.RecordSet or View.RecordBig;
        Color? tint = Settings.Rim && (music || obs) ? AccentColor : null;
        if (tint == _rimColor) return;
        _rimColor = tint;
        Body.Tint(tint, TintTime);
    }

    void SyncCover()
    {
        bool player = _view == View.MediaBig;
        double to = player && !_media.IsPlaying ? PausedCoverScale : 1;
        if (to == _coverScale.Target) return;
        bool lively = player && to == 1;
        _coverScale.Tune(lively ? 260 : 240, lively ? 13 : 25);
        if (IsHidden(Shared)) _coverScale.Snap(to);
        else _coverScale.Target = to;
        StartShapeLoop();
    }

    void SyncTrackAccent()
    {
        // The displayed cover may stay the same (for example a custom GIF) as the song changes.
        // Follow the current track's palette independently of the displayed image.
        Color[] palette = _media.Palette;
        if (_appliedTrackPalette is { } applied &&
            (ReferenceEquals(applied, palette) || applied.AsSpan().SequenceEqual(palette))) return;
        SyncAccent();
    }

    void SyncAccent(bool animate = true)
    {
        _appliedTrackPalette = _media.Palette;
        Duration time = animate ? TintTime : Ms(0);
        _accentBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(AccentColor, time));
        Color[] palette = Settings.Accent is { } own ? CoverPalette.Around(own) : _media.Palette;
        Glow.Tint(palette, time);
        Aurora.Tint(palette);
        Body.Refract(AccentColor);
        PlayerMatrix.Tint(palette, time);
        PlayerLyricWait.Tint(palette, time);
        if (LoadedPage(View.Look)) foreach (RadioButton tile in BackdropStrip.Children) ((BackdropPreview)tile.Content).Tint(palette);
        SyncSeekAccent();
        SyncCompactTrackAccent();
        SyncMiniProgressTint();
        SyncRim();
        PublishWeather();
    }

    // Цвет полосы трека: свой выбор или акцент из обложки (как у обводки).
    void SyncSeekAccent()
    {
        Color color = Settings.SeekAccent ?? _media.Accent;
        SoundCloudHeartFill.Color = color;
        if (LoadedPage(View.Look))
        {
            SeekGlowPreview.Tint(color);
            SeekReliefPreview.Tint(color);
        }
        bool colorChanged = LyricFxPaint.Outline != color;
        LyricFxPaint.Outline = color;
        LyricA.SetAccent(color);
        LyricB.SetAccent(color);
        _karaokePage?.SetSynchronizedTextColor(color);
        if (colorChanged && _playerRows.TryGetValue(_playerIndex, out var currentLine))
            currentLine.Row.InvalidateVisual();
        SeekWave.Tint = color;
        SeekIosBar.Tint(color);
        SeekTrackShape.Tint(color);
        SeekPlain.Accent = SeekLines.Accent = new SolidColorBrush(color);
    }

    void SyncBackdrop()
    {
        Backdrop backdrop = Settings.Backdrop;
        Glow.SetVisible(!Settings.GameMode && backdrop == Backdrop.Glow);
        Aurora.SetVisible(!Settings.GameMode && backdrop == Backdrop.Aurora);
        PlayerMatrix.SetVisible(!Settings.GameMode && backdrop.HasFlag(Backdrop.Matrix));
        PlayerStars.SetVisible(!Settings.GameMode && backdrop.HasFlag(Backdrop.Stars));
        PlayerStars.AboveMatrix = backdrop.HasFlag(Backdrop.Matrix);
    }

    void SyncEq()
    {
        _spectrum.Active = IsEqVisible && _media.IsPlaying && !Settings.Economy;
        Eq.SetVisible(!Settings.GameMode && !ShowingActivityRing);
        if (Settings.GameMode) _eqLoop.Stop();
        if (IsEqVisible) _eqLoop.Start();
    }

    bool AdvanceEq(double dt)
    {
        double now = _clock.Elapsed.TotalSeconds;
        bool playing = _media.IsPlaying;
        float[]? bands = !Settings.Economy && _spectrum.Read(_bands) ? _bands : null;
        float peak = bands == null ? _audio.Peak() : -1;
        double level = bands == null ? peak < 0 ? PeakFallback : peak : 0;

        bool moving = Eq.Tick(bands, level, playing, now, dt);
        if (!MediaBigView.IsVisible)
        {
            _backdropElapsed = 0;
            return IsEqVisible && (playing || moving);
        }

        _backdropElapsed += dt;
        if (_adaptivePlayerEffects && _simplifiedAnimationEffects && _backdropElapsed < ReducedBackdropFrameSeconds)
            return IsEqVisible;

        double backdropDt = _backdropElapsed;
        _backdropElapsed = 0;
        Backdrop backdrop = Settings.Backdrop;
        if (backdrop == Backdrop.Aurora)
        {
            _backdropLevels.Follow(bands,Eq,playing,backdropDt);
            Aurora.Pulse(backdropDt,_backdropLevels.Average(5),playing);
            return IsEqVisible && (playing || moving);
        }
        if (backdrop != Backdrop.Glow) _backdropLevels.Follow(bands, Eq, playing, backdropDt);
        moving |= backdrop == Backdrop.Glow ? Glow.Tick(Eq, now, backdropDt) : AdvanceBackdrop(backdrop, playing, now, backdropDt);
        return IsEqVisible && (playing || moving);
    }

    bool AdvanceBackdrop(Backdrop backdrop, bool playing, double now, double dt)
    {
        bool moving = backdrop.HasFlag(Backdrop.Matrix) && PlayerMatrix.Tick(_backdropLevels);
        if (backdrop.HasFlag(Backdrop.Stars)) moving |= PlayerStars.Tick(_backdropLevels, playing, now, dt);
        return moving;
    }

    void FitMediaViews(double w, double h)
    {
        double compactContent = Math.Clamp((w - CallMediaMiniWidth) / 32, 0, 1);
        Eq.Opacity = LyricBox.Opacity = compactContent;
        if (_view == View.Media)
        {
            MediaView.Width = w;
            CentreLyrics();
        }
        if (_view != View.MediaBig) return;

        MediaBigView.Height = Math.Max(h, PlayerHeight);
        PlayerLyricBox.Opacity = Math.Clamp((h - PlayerHeight) / PlayerLyricsHeight * 2 - 1, 0, 1);
    }

    bool TryGetMediaSpot(View view, out MediaSpot spot)
    {
        if (!MediaSpots.TryGetValue(view, out spot)) return false;
        if (view == View.Media && CallMediaMini) spot = spot with { CoverLeft = 6 };
        if (view == View.MediaBig)
        {
            Point cover = PlayerLayoutOffset("cover"), bars = PlayerLayoutOffset("equalizer");
            spot = spot with
            {
                CoverLeft = spot.CoverLeft + cover.X, CoverTop = spot.CoverTop + cover.Y,
                BarsRight = spot.BarsRight - bars.X, BarsCenterY = spot.BarsCenterY + bars.Y,
            };
        }
        return true;
    }

    void AimCoverAtWholePixels(MediaSpot rest, double restWidth, double inlineWidth)
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
        double left = (HostWidth - restWidth - inlineWidth) / 2 + rest.CoverLeft;
        _coverSnapX.Target = Math.Round(left * dpi) / dpi - left;
        _coverSnapY.Target = Math.Round(rest.CoverTop * dpi) / dpi - rest.CoverTop;
    }

    void PlaceCoverAndBars(Rect pill)
    {
        double art = Math.Max(_coverSize.Value, 1), back = art * (1 - _coverScale.Value) / 2;
        ArtSize.ScaleX = ArtSize.ScaleY = Math.Max(art * _coverScale.Value, 1) / FullCoverSize;
        ArtMove.X = pill.Left + _coverLeft.Value + _coverSnapX.Value + back;
        ArtMove.Y = _coverTop.Value + _coverSnapY.Value + back;

        double eqW = Math.Max(_barsWidth.Value, 1), eqH = Math.Max(_barsHeight.Value, 1);
        Eq.Width = eqW;
        Eq.Height = eqH;
        Eq.Open = _barsOpen.Value;
        EqMove.X = pill.Right - _barsRight.Value - eqW;
        Eq.SetVisible(!Settings.GameMode && !ShowingActivityRing);
        ActivityHit.SetVisible(ShowingActivityRing);
        ActivityMove.X = EqMove.X - 4;
        ActivityMove.Y = _barsCenterY.Value - 14;
        EqMove.Y = _barsCenterY.Value - eqH / 2;
    }

    void Play_Click(object sender, RoutedEventArgs e) => _media.TogglePlay();

    void Prev_Click(object sender, RoutedEventArgs e)
    {
        RememberSkip();
        PrevIcon.Play();
        _media.Previous();
    }

    void Next_Click(object sender, RoutedEventArgs e)
    {
        RememberSkip();
        NextIcon.Play();
        _media.Next();
    }

    internal static bool IsPlayerCoverNavigation(bool pressed, bool mediaBig, bool beganOnCover, bool arsound) =>
        pressed && mediaBig && (!arsound || beganOnCover);

    void Art_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        // ARSound likes must not be reinterpreted as a cover press.
        // For this source require a genuine MediaBig cover gesture before activating its window.
        if (!IsPlayerCoverNavigation(_pressed, _view == View.MediaBig, _pressedCoverView == View.MediaBig,
            SourceApp.DesktopMusicService(_media.Source) == "ARSound")) return;
        _pressed = false;
        e.Handled = true;
        if (EndCoverPress() != View.MediaBig) UpdateTargets();
        _ = OpenMediaSourceAsync();
    }

    View? EndCoverPress()
    {
        View? pressed = _pressedCoverView;
        if (pressed is null) return null;
        _pressedCoverView = null;
        ArtPress.Opacity = 0;
        return pressed;
    }

    async Task OpenMediaSourceAsync()
    {
        var track = _media.Snapshot;
        bool playing = _media.IsPlaying;
        try
        {
            // Let WPF render the end of the press before handing focus to another window.
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            if (!track.SameIdentity(_media.Snapshot)) return;
            var known = track.SameIdentity(_likeSnapshot) ? _likeTarget?.Browser : null;
            bool browser = known is not null || SourceApp.IsBrowserSource(track.SourceApp);
            if (browser && _browserLikes is { Connected: true } bridge)
            {
                Task showWindow = SourceApp.ShowBrowserWindowAsync(track.SourceApp);
                Task findWithWindows = SourceApp.BringToFrontAsync(track.SourceApp, track.Title, track.Artist, tabOnly: true);
                Task<bool> findWithExtension = bridge.FocusMediaTabAsync(track, playing, known, CancellationToken.None);
                await Task.WhenAll(showWindow, findWithWindows, findWithExtension);
                App.Log($"media navigation: extension tab confirmed={await findWithExtension}, known={known is not null}");
                return;
            }
            if (track.SameIdentity(_media.Snapshot))
                await SourceApp.BringToFrontAsync(track.SourceApp, track.Title, track.Artist);
        }
        catch (Exception failure) { App.Log(failure); }
    }
}
