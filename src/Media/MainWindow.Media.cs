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
    const string UnknownArtist = "Неизвестный исполнитель";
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
    (string Title, string Artist, string Album, string Source) _lastTrack;
    DateTime _lastPlayedAt = DateTime.MinValue;
    bool _shownPlaying;
    int _skipDirection = 1;
    double _skipAt = -SkipMemorySeconds;
    double _sourceSwitchedAt = -SkipMemorySeconds;
    string _source = "", _sourceName = "";

    Color AccentColor => Settings.Accent ?? _media.Accent;

    bool IsEqVisible => MediaSpots.ContainsKey(_view);

    void OnMediaChanged()
    {
        if (HoldingCallTrack)
        {
            UpdateView();
            return;
        }
        if (_view == View.MediaBig) RefreshSoundCloudHeart();
        string title = _media.HasTrack ? _media.Name : "";
        var identity = (title, _media.Artist, _media.Album, _media.Source);
        bool newTrack = title.Length > 0 && identity != _lastTrack;
        _lastTrack = identity;

        bool asked = _clock.Elapsed.TotalSeconds - _sourceSwitchedAt < SkipMemorySeconds;
        string source = _media.Source;
        if (newTrack || source != _source) SourceApp.Prepare(source, _media.Title, _media.Artist);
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
        if (_media.HasTrack && !CallMediaEnabled && (turned || newTrack && (_media.IsPlaying || skipped)))
            EnqueueNotification(View.Toast, ToastSeconds, () =>
            {
                ToastTitle.Text = title;
                ToastArtist.Text = artistLabel;
            }, "media-toast", () => !CallMediaEnabled && _media.HasTrack
                && (turned || skipped || _media.IsPlaying) && _media.Name == title && _media.Artist == trackArtist && _media.Source == source);
        if (_activeNotification is not { View: View.Toast, IsRelevant: { } relevant } || relevant())
            SyncMediaCover();
        TrackLyrics();
        UpdateView();
        UpdateLyric();
    }

    void SyncMediaCover()
    {
        if (ReferenceEquals(_cover, _media.Art)) return;
        _cover = _media.Art;
        int heading = _clock.Elapsed.TotalSeconds - _skipAt < SkipMemorySeconds ? _skipDirection : 1;
        Art.Show(_cover, heading, immediate: _cover is null);
        SyncAccent();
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

    void RememberSkip(int direction)
    {
        _skipDirection = direction;
        _skipAt = _clock.Elapsed.TotalSeconds;
    }

    void SwitchSource(int direction)
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (now - _sourceSwitchedAt < SourceSwitchCooldown || !_media.SwitchSession(direction)) return;
        _sourceSwitchedAt = now;
        RememberSkip(direction);
    }

    void SyncRim()
    {
        bool music = _media.HasTrack && (_cover != null || Settings.Accent != null) && (IsMediaActive || _view == View.MediaBig);
        Color? tint = Settings.Rim && music ? AccentColor : null;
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

    void SyncAccent(bool animate = true)
    {
        Duration time = animate ? TintTime : Ms(0);
        _accentBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(AccentColor, time));
        Color[] palette = Settings.Accent is { } own ? CoverPalette.Around(own) : _media.Palette;
        Glow.Tint(palette, time);
        PlayerMatrix.Tint(palette, time);
        PlayerLyricWait.Tint(palette, time);
        foreach (RadioButton tile in BackdropStrip.Children) ((BackdropPreview)tile.Content).Tint(palette);
        SyncSeekAccent();
        SyncCompactTrackAccent();
        PublishWeather();
    }

    // Цвет полосы трека: свой выбор или акцент из обложки (как у обводки).
    void SyncSeekAccent()
    {
        Color color = Settings.SeekAccent ?? _media.Accent;
        SoundCloudHeartFill.Color = color;
        bool colorChanged = LyricFxPaint.Outline != color;
        LyricFxPaint.Outline = color;
        LyricA.SetAccent(color);
        LyricB.SetAccent(color);
        if (colorChanged && _playerIndex >= 0 && _playerIndex < _playerRows.Length)
            _playerRows[_playerIndex].Row.InvalidateVisual();
        SeekWave.Tint = color;
        SeekTrackShape.Tint(color);
        SeekPlain.Accent = SeekLines.Accent = new SolidColorBrush(color);
    }

    void SyncBackdrop()
    {
        Backdrop backdrop = Settings.Backdrop;
        Glow.SetVisible(backdrop == Backdrop.Glow);
        PlayerMatrix.SetVisible(backdrop.HasFlag(Backdrop.Matrix));
        PlayerStars.SetVisible(backdrop.HasFlag(Backdrop.Stars));
        PlayerStars.AboveMatrix = backdrop.HasFlag(Backdrop.Matrix);
    }

    void SyncEq()
    {
        _spectrum.Active = IsEqVisible && _media.IsPlaying;
        if (IsEqVisible) _eqLoop.Start();
    }

    bool AdvanceEq(double dt)
    {
        double now = _clock.Elapsed.TotalSeconds;
        bool playing = _media.IsPlaying;
        float[]? bands = _spectrum.Read(_bands) ? _bands : null;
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
        return true;
    }

    void AimCoverAtWholePixels(MediaSpot rest, double restWidth)
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
        double left = (HostWidth - restWidth) / 2 + rest.CoverLeft;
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
        EqMove.Y = _barsCenterY.Value - eqH / 2;
    }

    void Play_Click(object sender, RoutedEventArgs e) => _media.TogglePlay();

    void Prev_Click(object sender, RoutedEventArgs e)
    {
        RememberSkip(-1);
        PrevIcon.Play();
        _media.Previous();
    }

    void Next_Click(object sender, RoutedEventArgs e)
    {
        RememberSkip(1);
        NextIcon.Play();
        _media.Next();
    }

    void Art_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pressed || _view != View.MediaBig) return;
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
        string source = _media.Source, title = _media.Title, artist = _media.Artist;
        try
        {
            // Let WPF render the end of the press before handing focus to another window.
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            await SourceApp.BringToFrontAsync(source, title, artist);
        }
        catch (Exception failure) { App.Log(failure); }
    }
}
