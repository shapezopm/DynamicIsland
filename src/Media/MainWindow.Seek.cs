using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    enum SeekDisplay { TrackShape, Plain, Lines, Wave, Ios }

    const double SeekTrackWidth = 260;
    const double SeekHeight = 6, SeekDragHeight = 12, MinSeekHeight = 2;
    const double SeekSettledFraction = 0.02;
    // За сколько секунд до конца волна плавно становится ровной. Затрагивает только волну.
    const double SeekEndFadeSeconds = 10;
    const double SeekHoldSeconds = 1;
    const int NoSeconds = -1;
    const string NoTime = "–:––";

    readonly Spring _seekFill = new(0, 170, 26), _seekHeight = new(SeekHeight, 420, 26);
    // Волна: при play растёт из линии (~0.43 с до полной амплитуды), при паузе выравнивается (~0.35 с).
    // Оба режима — критическое затухание: ω = √k, c = 2ω.
    const double EnergyRiseStiffness = 182, EnergyRiseDamping = 27;
    const double EnergyFallStiffness = 275, EnergyFallDamping = 33;
    readonly Spring _seekEnergy = new(0, EnergyRiseStiffness, EnergyRiseDamping);
    readonly FrameLoop _seekLoop;
    bool _scrubbing;
    double _scrubFraction, _scrubHeldUntil, _iosGrabOffset;
    (int At, int Total, bool Estimated) _seekLabel = (NoSeconds, NoSeconds, false);
    LyricsService.Line[] _seekLinesFrom = [];
    TimeSpan _seekLinesSpan;
    int _seekLinesAdvanceMs;
    SeekDisplay _seekDisplay;
    TrackSnapshot? _trackShapeTrack;
    CancellationTokenSource? _trackShapeLookup;
    bool _trackShapeLookupStarted;
    TimeSpan? _soundCloudWaveformDuration;
    static bool UseTrackShape => !Settings.SeekIos && !Settings.LineBar && !Settings.SeekWave;

    double _seekRestAt;
    void WakeSeek()
    {
        if (_view != View.MediaBig) return;
        _seekRestAt = _clock.Elapsed.TotalSeconds + 1.2;
        if (!_seekLoop.Running) _seekLoop.Start();
    }

    void StartSeekLoop()
    {
        _seekFill.Value = _seekFill.Velocity = 0;
        SyncSeekStyle(false);
        _seekLoop.Start();
    }

    void SyncTrackShape()
    {
        TrackSnapshot track = _media.Snapshot;
        bool sameTrack = track.SameIdentity(_trackShapeTrack);
        _trackShapeTrack = track;
        if (!sameTrack || _soundCloudWaveformDuration is { } duration
            && !SoundCloudWaveform.MatchesDuration(track.Duration, duration))
        {
            _trackShapeLookup?.Cancel();
            _trackShapeLookupStarted = false;
            _soundCloudWaveformDuration = null;
            SeekTrackShape.Reset();
        }
        StartTrackShapeLookup();
    }

    void StartTrackShapeLookup()
    {
        if (!UseTrackShape || _trackShapeLookupStarted || _trackShapeTrack is not { Title.Length: > 0 } track) return;
        _trackShapeLookupStarted = true;
        SeekTrackShape.SetProfile(TrackShapeBar.ApproximateLevels(track));
        if (track.SourceApp.Length == 0) return;
        var lookup = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        _trackShapeLookup = lookup;
        _ = LoadTrackShapeAsync(track, lookup);
    }

    async Task LoadTrackShapeAsync(TrackSnapshot track, CancellationTokenSource lookup)
    {
        try
        {
            SoundCloudWaveform.Profile? profile = await SoundCloudWaveform.LoadAsync(track, lookup.Token);
            if (profile is null || lookup.IsCancellationRequested || _trackShapeTrack is not { } current
                || !track.SameIdentity(current) || !SoundCloudWaveform.MatchesDuration(current.Duration, profile.Duration)) return;
            _soundCloudWaveformDuration = profile.Duration;
            SeekTrackShape.SetProfile(TrackShapeBar.ShapeLevels(profile.Levels));
            App.Log("Loaded complete SoundCloud waveform.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or System.Text.Json.JsonException) { }
        finally
        {
            if (ReferenceEquals(_trackShapeLookup, lookup)) _trackShapeLookup = null;
            lookup.Dispose();
        }
    }

    bool AdvanceSeek(double dt)
    {
        if (_view == View.Karaoke)
        {
            if (HiddenByFullscreen || _sentAway) return false;
            KaraokePage.AdvanceRail(_media.Position,_media.Duration,dt,_media.IsPlaying);
            if (!_media.IsPlaying) return false;
            KaraokePage.Fill(LyricTime);
            return true;
        }
        if (_view != View.MediaBig && !_scrubbing) return false;
        bool ios = _seekDisplay == SeekDisplay.Ios;
        if (ios && (HiddenByFullscreen || _sentAway || !SeekArea.IsVisible))
        {
            CancelIosSeek();
            return false;
        }
        if (ios && _scrubbing && !_media.Seekable) CancelIosSeek();

        double now = _clock.Elapsed.TotalSeconds;
        TimeSpan duration = _media.Duration;
        bool known = duration.TotalSeconds >= 1;
        bool counted = CanCountPosition(known, _media.PositionQuality);
        double played = _media.Progress;
        if (!_scrubbing && now < _scrubHeldUntil && Math.Abs(played - _scrubFraction) < SeekSettledFraction) _scrubHeldUntil = 0;
        bool preview = _scrubbing || now < _scrubHeldUntil;
        double shown = preview ? _scrubFraction : played;

        double track = SeekArea.ActualWidth > 0 ? SeekArea.ActualWidth : SeekTrackWidth;
        _seekFill.Target = track * shown;
        bool moving;
        if (ios)
        {
            bool animated = SystemParameters.ClientAreaAnimation && !Settings.GameMode && !Settings.Economy;
            if (_scrubbing && animated)
            {
                double far = Math.Clamp((Math.Abs(_seekFill.Target - _seekFill.Value) / KaraokeIosThumb.LiftWidth - .4) / 1.2, 0, 1);
                _seekFill.Tune(1400 - 1000 * far, 70 - 32 * far);
            }
            if (!animated) _seekFill.Snap(_seekFill.Target);
            moving = _seekFill.Advance(dt);
            SeekIosBar.SetPosition(_seekFill.Value / track,
                _scrubbing && moving ? Math.Min(.15, Math.Abs(_seekFill.Velocity) * .00016) : 0);
            bool hover = Settings.SeekIosMagnifier && _media.Seekable && !_scrubbing &&
                !SeekArea.IsMouseCaptured && SeekArea.IsMouseOver;
            moving |= SeekIosBar.AdvanceMagnifier(dt, hover ? Mouse.GetPosition(SeekArea).X : null, animated);
        }
        else
        {
            _seekHeight.Target = _scrubbing ? SeekDragHeight : SeekHeight;
            _seekEnergy.Target = _media.IsPlaying ? 1 : 0;
            if (_seekEnergy.Target > _seekEnergy.Value) _seekEnergy.Tune(EnergyRiseStiffness, EnergyRiseDamping);
            else _seekEnergy.Tune(EnergyFallStiffness, EnergyFallDamping);
            moving = _seekFill.Advance(dt) | _seekHeight.Advance(dt) | _seekEnergy.Advance(dt);
        }

        if (_seekDisplay == SeekDisplay.TrackShape)
        {
            SeekTrackShape.SetProgress(_seekFill.Value / track);
            var effect = Settings.SeekTrackHover;
            SeekTrackShape.AdvanceHover(dt, effect != TrackShapeHover.None && SeekArea.IsMouseOver && !_scrubbing
                ? Mouse.GetPosition(SeekArea).X : null, effect);
        }
        else if (!ios)
        {
            double thickness = Math.Max(_seekHeight.Value, MinSeekHeight);
            double fill = Math.Clamp(_seekFill.Value, 0, track);
            bool wave = _seekDisplay == SeekDisplay.Wave;
            bool hoverOn = wave
                ? Settings.SeekHoverOn || Settings.SeekWavePulse || Settings.SeekWaveRipples
                : Settings.SeekHover != SeekHover.None;
            double? pointer = hoverOn && (SeekArea.IsMouseOver || _scrubbing) ? Mouse.GetPosition(SeekArea).X : null;
            if (wave)
            {
                SeekWave.Thickness = thickness;
                SeekWave.Fill = fill;
                SeekWave.Energy = _seekEnergy.Value;
                double remaining = duration.TotalSeconds - _media.Position.TotalSeconds;
                double fade = Math.Clamp(remaining / SeekEndFadeSeconds, 0, 1);
                SeekWave.Taper = known ? fade * fade * (3 - 2 * fade) : 1;
                SeekWave.Advance(dt, pointer, Settings.SeekHoverOn, Settings.SeekWavePulse, Settings.SeekWaveRipples,
                    always: true, playing: _media.IsPlaying);
            }
            else
            {
                LineBar bar = _seekDisplay == SeekDisplay.Lines ? SeekLines : SeekPlain;
                bar.Thickness = thickness;
                bar.Fill = fill;
                bar.Advance(dt, pointer, Settings.SeekHover);
            }
        }
        TimeSpan lyricAt = LyricTime;
        if (_playerFinal.IsComplete(lyricAt) != _playerLyricsFrozen || _playerFinal.LineAt(_playerLines, lyricAt) != _playerIndex)
            UpdatePlayerLyrics(snap: false);
        MarkLineStarts(duration);
        FillSungLine();
        AdvancePlayerLyrics(now, dt);

        TimeSpan at = SeekLabelPosition(_media.Position, duration, shown, preview);
        bool estimated = known && _media.DisplayDuration.Origin == DurationOrigin.ProgressEstimate;
        var label = counted ? ((int)at.TotalSeconds, known ? (int)duration.TotalSeconds : NoSeconds, estimated)
            : (NoSeconds, NoSeconds, false);
        bool active = moving || _media.IsPlaying || preview || _playerScrolling || (!ios && SeekArea.IsMouseOver);
        if (active) _seekRestAt = now + 1.2;
        bool keepRunning = active || now < _seekRestAt;
        if (label == _seekLabel) return keepRunning;

        _seekLabel = label;
        PosText.Text = counted ? FormatTime(at) : NoTime;
        RemText.Text = known ? (estimated ? "≈" : "") + FormatTime(duration) : NoTime;
        return keepRunning;
    }

    void MarkLineStarts(TimeSpan duration)
    {
        if (ReferenceEquals(_playerLines, _seekLinesFrom) && duration == _seekLinesSpan && _seekLinesAdvanceMs == _lyricAdvanceMs) return;

        _seekLinesFrom = _playerLines;
        _seekLinesSpan = duration;
        _seekLinesAdvanceMs = _lyricAdvanceMs;
        double seconds = duration.TotalSeconds;
        SeekLines.SetLines(seconds < 1 ? [] : _playerLines.Select(line => LyricTiming.MarkerFraction(line.Time, duration, _lyricAdvanceMs)).ToArray(),
            _playerLines.Select(line => line.Text).ToArray());
        SyncSeekStyle(true);
    }

    void SyncSeekStyle(bool animate)
    {
        SeekDisplay display = Settings.SeekIos ? SeekDisplay.Ios : UseTrackShape ? SeekDisplay.TrackShape : Settings.SeekWave ? SeekDisplay.Wave
            : SeekLines.HasMarks ? SeekDisplay.Lines : SeekDisplay.Plain;
        if (display == _seekDisplay) return;

        if (_seekDisplay == SeekDisplay.Ios) CancelIosSeek();
        _seekDisplay = display;
        if (display == SeekDisplay.Ios)
            SeekIosBar.SetPosition(_seekFill.Value / Math.Max(1, SeekArea.ActualWidth), 0);
        if (display != SeekDisplay.TrackShape) SeekTrackShape.ClearHover();
        PositionSeekActions();
        if (display == SeekDisplay.TrackShape) StartTrackShapeLookup();
        Duration time = Ms(animate ? 260 : 0);
        SeekTrackShape.BeginAnimation(OpacityProperty, new DoubleAnimation(display == SeekDisplay.TrackShape ? 1 : 0, time));
        SeekLines.BeginAnimation(OpacityProperty, new DoubleAnimation(display == SeekDisplay.Lines ? 1 : 0, time));
        SeekWave.BeginAnimation(OpacityProperty, new DoubleAnimation(display == SeekDisplay.Wave ? 1 : 0, time));
        SeekPlain.BeginAnimation(OpacityProperty, new DoubleAnimation(display == SeekDisplay.Plain ? 1 : 0, time));
        SeekIosBar.BeginAnimation(OpacityProperty, new DoubleAnimation(display == SeekDisplay.Ios ? 1 : 0, time));
    }

    void SeekActionWidthChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) PositionSeekActions();
    }

    void PositionSeekActions()
    {
        if (SeekArea is null || SeekArea.ActualWidth <= 0 || PlayerHeadsetAnchor is null) return;
        double width = SeekArea.ActualWidth;
        double start = SeekArea.TranslatePoint(default, MediaBigView).X - PlayerLayoutOffset("timeline").X;
        double inset = _seekDisplay == SeekDisplay.TrackShape ? width / (2 * TrackShapeBar.BarCount) : 0;
        Canvas.SetLeft(PlayerHeadsetAnchor, start + inset - PlayerHeadsetAnchor.Width / 2);
        Canvas.SetLeft(SoundCloudHeart, start + width - inset - SoundCloudHeart.Width / 2);
    }

    static string FormatTime(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : t.ToString(@"m\:ss");

    internal static bool CanCountPosition(bool knownDuration, PositionQuality quality) =>
        knownDuration || quality != PositionQuality.Unknown;

    internal static TimeSpan SeekLabelPosition(TimeSpan position, TimeSpan duration, double fraction, bool preview) =>
        preview && duration.TotalSeconds >= 1 ? duration * Math.Clamp(fraction, 0, 1) : position;

    double SeekFraction(MouseEventArgs e)=>SeekFractionAt(e.GetPosition(SeekArea).X);

    internal double SeekFractionAt(double x)
    {
        if (_seekDisplay == SeekDisplay.Lines) x = SeekLines.Snap(x);
        if (_seekDisplay == SeekDisplay.Ios)
        {
            double width = SeekArea.ActualWidth, inset = IosSeekBar.Inset(width);
            return Math.Clamp((x - _iosGrabOffset - inset) / Math.Max(1, width - 2 * inset), 0, 1);
        }
        return Math.Clamp(x / SeekArea.ActualWidth, 0, 1);
    }

    void Seek_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (SeekArea.ActualWidth <= 0 || !_media.Seekable) return;

        bool ios = _seekDisplay == SeekDisplay.Ios;
        if (ios)
        {
            if (_view != View.MediaBig || !SeekArea.IsVisible || !SeekArea.CaptureMouse()) return;
            double delta = e.GetPosition(SeekArea).X - SeekIosBar.ThumbCenter;
            _iosGrabOffset = Math.Abs(delta) <= KaraokeIosThumb.RestWidth * .5 ? delta : 0;
            SeekIosBar.SetGrabbed(true);
        }
        _scrubbing = true;
        WakeSeek();
        _scrubFraction = SeekFraction(e);
        _seekFill.Tune(900, 60);
        PosText.Foreground = RemText.Foreground = Brushes.White;
        if (!ios) SeekArea.CaptureMouse();
    }

    void Seek_MouseMove(object sender, MouseEventArgs e)
    {
        if (_scrubbing && (_seekDisplay != SeekDisplay.Ios || SeekArea.IsMouseCaptured)) _scrubFraction = SeekFraction(e);
        else if (_seekDisplay == SeekDisplay.Ios && Settings.SeekIosMagnifier && _media.Seekable) WakeSeek();
    }

    void Seek_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!_scrubbing) return;
        if (_seekDisplay == SeekDisplay.Ios)
        {
            if (!SeekArea.IsMouseCaptured || !_media.Seekable) { CancelIosSeek(); return; }
            _scrubFraction = SeekFraction(e);
        }
        CompleteScrub(fraction => _ = _media.Seek(fraction));
    }

    internal void CompleteScrub(Action<double> requestSeek)
    {
        if (!_scrubbing) return;
        double fraction = _scrubFraction;
        EndScrub();
        _scrubHeldUntil = _clock.Elapsed.TotalSeconds + SeekHoldSeconds;
        try { requestSeek(fraction); }
        finally { SeekArea.ReleaseMouseCapture(); }
    }

    void Seek_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!_scrubbing) return;
        if (_seekDisplay == SeekDisplay.Ios)
        {
            _scrubHeldUntil = 0;
            _iosGrabOffset = 0;
        }
        EndScrub();
    }

    void CancelIosSeek()
    {
        if (_seekDisplay != SeekDisplay.Ios) return;
        if (_scrubbing)
        {
            EndScrub();
            if (SeekArea.IsMouseCaptured) SeekArea.ReleaseMouseCapture();
        }
        _scrubHeldUntil = 0;
        _iosGrabOffset = 0;
        SeekIosBar.SetGrabbed(false, animate:false);
        SeekIosBar.ClearMagnifier();
    }

    void EndScrub()
    {
        _scrubbing = false;
        if (_seekDisplay == SeekDisplay.Ios)
        {
            _iosGrabOffset = 0;
            SeekIosBar.SetGrabbed(false);
        }
        _seekFill.Tune(170, 26);
        PosText.Foreground = RemText.Foreground = _dim;
    }
}
