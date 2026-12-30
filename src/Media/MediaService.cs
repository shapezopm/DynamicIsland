using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace DynamicIsland;

sealed partial class MediaService
{
    static string Untitled => IslandLocale.T("media.untitled", "Без названия");
    const string BarSeparator = " – ";
    const int FirstProgressEstimatePercent = 3, RefineProgressEstimatePercent = 10;
    const int PollPlayingMs = 250, PollPausedMs = 1000;
    const int UnsetYear = 2000;
    const int BarMissesToForget = 3;
    const int TimelineRecheckMs = 400;
    const int SessionReplacementGraceMs = 1500;
    // Трек, для которого уже выполнена перепроверка таймлайна (одна на трек, без повторов).
    long _timelineRecheckTrack = -1;

    readonly Dispatcher _ui;
    readonly PlaybackClock _clock;
    readonly PlayerBar _bar = new();
    Manager? _manager;
    Session? _session;
    Session? _pinned;
    Session? _newlyPlaying;
    long? _sessionMissingSince;
    readonly Dictionary<Session, bool?> _observed = [];
    DateTime _metadataPollAt;
    bool _metadataPolling;
    bool _observedStarted;
    int _activeRefreshes;
    int _refreshVersion;
    int _seekVersion;
    long _sessionGeneration, _trackGeneration;

    string _title = "", _artist = "", _album = "";
    // The regular metadata poll remains a fallback when a player publishes art late.
    const int CoverFallbackAfter = 3;
    static readonly TimeSpan NewTrackCoverWait = TimeSpan.FromMilliseconds(225);
    static readonly TimeSpan CoverRetryTimeout = TimeSpan.FromMilliseconds(750);
    static readonly int[] CoverRetryDelays = [100, 200, 400, 650];
    string _coverKey = "", _coverFallbackKey = "", _coverFailure = "";
    byte[]? _thumbnailHash;
    (long Session, string Key, Task<FilmPagePoster.Result> Lookup)? _filmPoster;
    int _coverAttempts;
    TimeSpan _duration;
    TrackDuration _sourceDuration;
    PositionQuality _positionQuality;
    Status _status;

    bool _noTimeline;
    bool _barSearched;
    bool _barFound;
    string _barText = "", _barTitle = "", _barArtist = "";
    TimeSpan _barTime = TimeSpan.MinValue;
    int _barPercent = -1;
    int _barMisses;
    TimeSpan _measuredLength;
    TimeSpan _assumedLength;
    bool _barSeekUnanchored;

    public MediaService(Dispatcher ui, TimeProvider? time = null)
    {
        _ui = ui;
        _clock = new(time);
    }

    public event Action? Changed;
    readonly CancellationTokenSource _watchCts = new();
    public void StopWatching() => _watchCts.Cancel();

    public string Title => _title.Length > 0 ? _title : _barTitle;
    public string Artist => _title.Length > 0 ? _artist : _barArtist;
    public string Album => _title.Length > 0 ? _album : "";
    public TrackSnapshot Snapshot => new(Title, Artist, Album, Source, _sessionGeneration, _trackGeneration,
        _sourceDuration, _positionQuality);
    public TrackDuration SourceDuration => _sourceDuration;
    public TrackDuration DisplayDuration => _sourceDuration.IsKnown ? _sourceDuration
        : _duration > TimeSpan.Zero ? new(_duration, DurationOrigin.LyricsEstimate) : TrackDuration.Unknown;
    public PositionQuality PositionQuality => _positionQuality;
    public string Name => Title.Length > 0 ? Title : SourceApp.Name(Source) is { Length: > 0 } app ? app : Untitled;
    public ImageSource? Art { get; private set; }
    public Color[] Palette { get; private set; } = CoverPalette.Plain;
    public Color Accent => Palette[0];
    public bool IsPlaying { get; private set; }
    public double PlaybackRate => _clock.Rate;
    internal bool HasAdvancingPosition => IsPlaying && _clock.HasPosition && !_clock.Stalled;
    // Firefox keeps a paused, zero-length "YouTube" page session after its video closes.
    // Do not infer inactivity from loudness, or hide real paused/untimed media.
    internal bool IsEmptyYouTubePage => IsEmptyYouTubePageFor(SourceApp.Name(Source));
    bool IsEmptyYouTubePageFor(string sourceName) => IsBrowserName(sourceName) && !IsPlaying && !_barFound
        && string.Equals(_title.Trim(), "YouTube", StringComparison.OrdinalIgnoreCase)
        && string.IsNullOrWhiteSpace(_artist) && string.IsNullOrWhiteSpace(_album)
        && !_sourceDuration.IsKnown && RunningPosition <= TimeSpan.Zero;
    internal bool HasTrackContent(string sourceName) => !IsEmptyYouTubePageFor(sourceName)
        && (Title.Length > 0 || (_noTimeline && _barSearched && IsLive));
    public bool HasTrack => _session != null && HasTrackContent(SourceApp.Name(Source));

    static bool IsBrowserName(string name) => name.Trim().ToLowerInvariant() is
        "zen" or "zen browser" or "firefox" or "mozilla firefox" or "chrome" or "google chrome"
        or "edge" or "microsoft edge" or "brave" or "opera" or "opera gx" or "vivaldi";
    public TimeSpan Duration => _duration;
    public bool HasBarPosition => _noTimeline && _barFound;
    public bool Seekable => _noTimeline ? _barFound : _sourceDuration.CanMatch && _duration.TotalSeconds >= 1;

    public double Progress => _duration.TotalSeconds >= 1 ? Math.Clamp(Position / _duration, 0, 1)
        : HasBarPosition && _barPercent > 0 ? _barPercent / 100.0 : 0;

    public string Source
    {
        get
        {
            try { return _session?.SourceAppUserModelId ?? ""; }
            catch { return ""; }
        }
    }

    public TimeSpan Position
    {
        get
        {
            TimeSpan position = RunningPosition;
            if (position < TimeSpan.Zero || (_noTimeline && !_barFound && !_browserPosition)) return TimeSpan.Zero;
            return _sourceDuration.IsKnown && position > _sourceDuration.Value ? _sourceDuration.Value : position;
        }
    }

    TimeSpan RunningPosition => _clock.Position;

    bool IsLive => _status is Status.Playing or Status.Paused;

    public void AssumeDuration(TimeSpan length, TrackSnapshot track)
    {
        if (!Snapshot.SameIdentity(track)) return;
        _assumedLength = length > TimeSpan.Zero ? length : TimeSpan.Zero;
        if (_noTimeline) UpdateBarDuration();
        // Таймлайн без конца (YouTube и др.): длительность из лирики — оценка, чтобы показать остаток и прогресс.
        else if (!_sourceDuration.IsKnown) _duration = _assumedLength;
    }

    public async Task StartAsync()
    {
        _manager = await Manager.RequestAsync();
        _manager.CurrentSessionChanged += (_, _) => _ui.InvokeAsync(() =>
        {
            ObserveSessions();
            AttachSession();
        });
        _manager.SessionsChanged += (_, _) => _ui.InvokeAsync(() => { ObserveSessions(); AttachSession(); });
        ObserveSessions();
        AttachSession();
        _ = WatchBarAsync(_watchCts.Token);
        _ = WatchPlaybackAsync(_watchCts.Token);
    }

    public bool SwitchSession(int direction)
    {
        try
        {
            var sessions = _manager?.GetSessions();
            if (sessions == null || MediaSessionSelection.Cycle(sessions, _session, direction) is not { } next) return false;
            _pinned = next;
            AttachSession();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void TogglePlay() => _ = SendCommandAsync(session => session.TryTogglePlayPauseAsync());

    public void Next() => _ = SkipAsync(forward: true);

    public void Previous() => _ = SkipAsync(forward: false);

    int _skipVersion;
    static readonly int[] SkipReadDelays = [0, 85, 150, 250, 400, 550];

    async Task SkipAsync(bool forward)
    {
        if (_session is not { } session) return;
        int request = ++_skipVersion;
        long track = _trackGeneration;
        try
        {
            if (!await (forward ? session.TrySkipNextAsync() : session.TrySkipPreviousAsync())) return;
            foreach (int delay in SkipReadDelays)
            {
                if (delay > 0) await Task.Delay(delay, _watchCts.Token);
                if (request != _skipVersion || track != _trackGeneration || !SameSession(session, _session)) return;
                if (delay == 0 || _activeRefreshes == 0) await RefreshAsync(refreshCover: false);
            }
        }
        catch (OperationCanceledException) when (_watchCts.IsCancellationRequested) { }
        catch (Exception failure) { App.Log(failure); }
    }

    public async Task Seek(double fraction)
    {
        Session? session = _session;
        if (session == null || !double.IsFinite(fraction)) return;
        var request = BeginSeekRequest();
        if (_noTimeline)
        {
            TimeSpan? target = _duration > TimeSpan.Zero ? _duration * Math.Clamp(fraction, 0, 1) : null;
            if (!_barFound || !await Task.Run(() => _bar.Seek(fraction)) || !SameSession(session, _session)) return;
            if (!TryConfirmSeek(target, request)) return;
            Changed?.Invoke();
            return;
        }
        // Перемотка только по известной длительности источника, оценка из лирики для неё не годится.
        if (!_sourceDuration.CanMatch || _duration <= TimeSpan.Zero) return;
        try
        {
            var target = TimeSpan.FromTicks((long)(_duration.Ticks * Math.Clamp(fraction, 0, 1)));
            TimeSpan start = session.GetTimelineProperties().StartTime;
            if (await session.TryChangePlaybackPositionAsync((start + target).Ticks) && SameSession(session, _session)
                && TryConfirmSeek(target, request))
            {
                Changed?.Invoke();
            }
        }
        catch (Exception failure) { App.Log(failure); }
    }

    internal (long SessionGeneration, long TrackGeneration, int Version) BeginSeekRequest()
        => (_sessionGeneration, _trackGeneration, ++_seekVersion);

    internal bool TryConfirmSeek(TimeSpan? position, (long SessionGeneration, long TrackGeneration, int Version) request,
        PositionQuality quality = PositionQuality.Estimated)
    {
        if (request.SessionGeneration != _sessionGeneration || request.TrackGeneration != _trackGeneration
            || request.Version != _seekVersion) return false;
        if (position is TimeSpan known) _clock.ConfirmSeek(known);
        else _clock.Reset();
        _barSeekUnanchored = _noTimeline && position is null;
        if (_noTimeline)
        {
            _barTime = TimeSpan.MinValue;
            _barPercent = -1;
        }
        _positionQuality = position is null ? PositionQuality.Unknown : quality;
        return true;
    }

    async Task SendCommandAsync(Func<Session, IAsyncOperation<bool>> command)
    {
        try { if (_session != null) await command(_session); }
        catch (Exception failure) { App.Log(failure); }
    }

    // WinRT wrappers implement equality by native identity, not managed wrapper reference.
    static bool SameSession(Session? a, Session? b) => Equals(a, b);

    static bool? ReadSessionPlaying(Session session)
    {
        try
        {
            return session.GetPlaybackInfo().PlaybackStatus switch
            {
                Status.Playing => true,
                Status.Changing => null,
                _ => false,
            };
        }
        catch { return null; }
    }

    static DateTimeOffset? SessionActivity(Session session)
    {
        try
        {
            if (session.GetPlaybackInfo().PlaybackStatus is not (Status.Playing or Status.Paused)) return null;
            DateTimeOffset updated = session.GetTimelineProperties().LastUpdatedTime;
            return updated > DateTimeOffset.MinValue && updated <= DateTimeOffset.UtcNow.AddMinutes(1) ? updated : null;
        }
        catch { return null; }
    }

    void AttachSession()
    {
        Session? next = PickSession();
        if (SameSession(next, _session)) return;
        bool keepTrack = SameApp(next, _session) && HasTrack;
        if (_session != null)
        {
            try
            {
                _session.MediaPropertiesChanged -= OnProperties;
                _session.PlaybackInfoChanged -= OnPlayback;
                _session.TimelinePropertiesChanged -= OnTimeline;
            }
            catch (Exception failure) { App.Log(failure); }
        }

        _session = next;
        _sessionMissingSince = null;
        if (keepTrack)
        {
            // A renewed SMTC session invalidates its pending reads without replacing the visible track.
            _sessionGeneration++;
            ClearBrowserBuffer(resetIdentity: true);
            _refreshVersion++;
            _seekVersion++;
            _coverFallbackKey = "";
        }
        else ResetSessionState();

        if (_session != null)
        {
            _session.MediaPropertiesChanged += OnProperties;
            _session.PlaybackInfoChanged += OnPlayback;
            _session.TimelinePropertiesChanged += OnTimeline;
        }
        if (!keepTrack) Changed?.Invoke();
        _ = RefreshAsync();
    }

    internal void ResetSessionState()
    {
        CancelCoverSearch();
        _rustifyFooterCover = null;
        _sessionGeneration++;
        _trackGeneration++;
        _refreshVersion++;
        _title = _artist = _album = "";
        _coverKey = _coverFallbackKey = _coverFailure = "";
        _coverAttempts = 0;
        _thumbnailHash = null;
        _filmPoster = null;
        _noTimeline = _barSearched = false;
        ResetTrackTiming();
        _clock.SetPlayback(false, 1);
        _status = default;
        IsPlaying = false;
        Art = null;
        Palette = CoverPalette.Plain;
    }

    internal bool UpdateTrackMetadata(string title, string artist, string album)
    {
        if (title == _title && artist == _artist && album == _album) return false;
        (_title, _artist, _album) = (title, artist, album);
        _trackGeneration++;
        ResetTrackTiming();
        return true;
    }

    void ResetTrackTiming()
    {
        ClearBrowserBuffer(resetIdentity: true);
        ForgetBar();
        _seekVersion++;
        _clock.Reset();
        _duration = TimeSpan.Zero;
        _sourceDuration = TrackDuration.Unknown;
        _positionQuality = PositionQuality.Unknown;
    }

    // Как в старой версии: одна и та же программа-источник (AppUserModelId), даже если объект сессии пересоздан.
    static bool SameApp(Session? a, Session? b)
    {
        if (a == null || b == null) return false;
        if (ReferenceEquals(a, b)) return true;
        try { return a.SourceAppUserModelId == b.SourceAppUserModelId; }
        catch { return false; }
    }

    Session? PickSession()
    {
        try
        {
            var sessions = _manager!.GetSessions();
            Session? newlyPlaying = _newlyPlaying;
            _newlyPlaying = null;
            Session? previous = sessions.FirstOrDefault(session => SameSession(session, _session))
                ?? sessions.FirstOrDefault(session => SameApp(session, _session));
            long now = Environment.TickCount64;
            // Some players replace their SMTC session at the track boundary.
            if (previous is null && _session is not null && HasTrack)
                _sessionMissingSince ??= now;
            else
                _sessionMissingSince = null;
            bool retainMissing = _sessionMissingSince is long missingSince
                && now - missingSince < SessionReplacementGraceMs;

            if (_pinned != null)
            {
                Session? pinned = sessions.FirstOrDefault(session => SameSession(session, _pinned))
                    ?? sessions.FirstOrDefault(session => SameApp(session, _pinned));
                if (pinned is not null)
                {
                    LogPick(sessions, pinned);
                    return pinned;
                }
                if (!retainMissing) { _pinned = null; }
            }

            Session? current = _manager.GetCurrentSession();
            Session? picked = MediaSessionSelection.Pick(sessions, current, null, previous ?? _session,
                newlyPlaying, session => ReadSessionPlaying(session) == true, SessionActivity, retainMissing);
            LogPick(sessions, picked);
            return picked;
        }
        catch
        {
            return _session;
        }
    }

    // Диагностика: какие SMTC-сессии видны и какая выбрана; пишется только при изменении.
    string _pickDiag = "";

    void LogPick(IReadOnlyList<Session> sessions, Session? picked)
    {
        try
        {
            string list = sessions.Count == 0 ? "none" : string.Join(" | ", sessions.Select(s =>
                $"{s.SourceAppUserModelId}:{s.GetPlaybackInfo().PlaybackStatus}:{SessionActivity(s)?.ToString("HH:mm:ss") ?? "-"}"));
            string text = $"sessions[{list}] => {picked?.SourceAppUserModelId ?? "none"}";
            if (text == _pickDiag) return;
            _pickDiag = text;
            App.Log("media: " + text);
        }
        catch (Exception failure) { App.Log(failure); }
    }

    void OnProperties(Session session, MediaPropertiesChangedEventArgs e) => _ui.InvokeAsync(() =>
    {
        if (SameSession(session, _session)) _ = RefreshAsync();
    });

    void ObserveSessions()
    {
        if (_manager is null) return;
        try
        {
            var sessions = _manager.GetSessions();
            bool initial = !_observedStarted;
            _observedStarted = true;
            foreach (Session old in _observed.Keys.Where(old => !sessions.Any(session => SameSession(session, old))).ToArray())
            {
                old.PlaybackInfoChanged -= OnObservedPlayback;
                _observed.Remove(old);
            }
            foreach (Session session in sessions)
            {
                bool? playing = ReadSessionPlaying(session);
                bool known = _observed.TryGetValue(session, out bool? wasPlaying);
                if (!known) session.PlaybackInfoChanged += OnObservedPlayback;
                if (playing == true && (known ? wasPlaying == false : !initial))
                {
                    string id = session.SourceAppUserModelId;
                    bool fromDesktopMusic = SourceApp.DesktopMusicService(id) is not null;
                    bool fromBrowser = SourceApp.IsBrowserSource(id) || IsBrowserName(SourceApp.Name(id));
                    if (fromDesktopMusic || fromBrowser)
                    {
                        foreach (Session other in sessions)
                        {
                            if (SameSession(other, session) || ReadSessionPlaying(other) != true) continue;
                            string otherId = other.SourceAppUserModelId;
                            if (SourceApp.DesktopMusicService(otherId) is not null ||
                                fromDesktopMusic && (SourceApp.IsBrowserSource(otherId) || IsBrowserName(SourceApp.Name(otherId))))
                                _ = PausePreviousSessionAsync(other);
                        }
                    }
                    if (id.StartsWith("Telegram.TelegramDesktop.", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(Path.GetFileName(id), "Telegram.exe", StringComparison.OrdinalIgnoreCase)
                        || SourceApp.Name(id) is "Telegram Desktop" or "Telegram")
                    {
                        foreach (Session other in sessions)
                            if (!SameSession(other, session) && ReadSessionPlaying(other) == true &&
                                (SourceApp.IsBrowserExecutable(other.SourceAppUserModelId) || IsBrowserName(SourceApp.Name(other.SourceAppUserModelId))))
                                _ = PausePreviousSessionAsync(other);
                    }
                    _newlyPlaying = session;
                    if (!SameSession(session, _pinned)) _pinned = null;
                }
                // A newly published session can report Changing before its first Playing event.
                _observed[session] = playing ?? (known || initial ? wasPlaying : false);
            }
        }
        catch { /* A browser can close a session during enumeration. Retry on the next poll. */ }
    }

    static async Task PausePreviousSessionAsync(Session previous)
    {
        try
        {
            if (previous.GetPlaybackInfo().Controls.IsPauseEnabled && !await previous.TryPauseAsync())
                App.Log("The previous player declined pause.");
        }
        catch (Exception ex) { App.Log(ex); }
    }

    void OnObservedPlayback(Session session, PlaybackInfoChangedEventArgs e) => _ui.InvokeAsync(() =>
    {
        ObserveSessions();
        AttachSession();
    });

    void OnPlayback(Session session, PlaybackInfoChangedEventArgs e) => _ui.InvokeAsync(() =>
    {
        if (!SameSession(session, _session)) return;
        if (ReadPlayback() | ReadTimeline()) Changed?.Invoke();
    });

    void OnTimeline(Session session, TimelinePropertiesChangedEventArgs e) => _ui.InvokeAsync(() =>
    {
        if (!SameSession(session, _session)) return;
        if (ReadPlayback() | ReadTimeline()) Changed?.Invoke();
    });

    async Task RefreshAsync(bool refreshCover = true)
    {
        _activeRefreshes++;
        try { await RefreshCoreAsync(refreshCover); }
        finally { _activeRefreshes--; }
    }

    // Диагностика: метаданные сессии; пишется только при изменении.
    (string Title, string Artist, string Album, Status Status, bool NoTimeline)? _metaDiag;

    void LogMeta(string title, string artist, string album)
    {
        var state = (title, artist, album, _status, _noTimeline);
        if (state == _metaDiag) return;
        _metaDiag = state;
        App.Log($"media meta: title='{title}' artist='{artist}' album='{album}' status={_status} timeline={_noTimeline}");
    }

    internal static string SessionArtist(string? artist, string? albumArtist) =>
        string.IsNullOrWhiteSpace(artist) ? albumArtist?.Trim() ?? "" : artist;

    async Task RefreshCoreAsync(bool refreshCover)
    {
        Session? session = _session;
        int version = ++_refreshVersion;

        if (session == null)
        {
            _title = _artist = _album = "";
            Art = null;
            Palette = CoverPalette.Plain;
            IsPlaying = false;
            Changed?.Invoke();
            return;
        }

        try
        {
            // Порядок и логика как в старом RefreshAsync (DynamicIsland-main\MediaService.cs).
            var properties = await session.TryGetMediaPropertiesAsync();
            if (version != _refreshVersion) return;

            string title = properties.Title ?? "";
            string artist = SessionArtist(properties.Artist, properties.AlbumArtist), album = properties.AlbumTitle ?? "";
            LogMeta(title, artist, album);
            await ApplyTrackPropertiesAsync(title, artist, album, version, refreshCover,
                key => LoadSessionCoverAsync(properties.Thumbnail, title, artist, key));
        }
        catch (Exception ex)
        {
            App.Log(ex);
            if (version == _refreshVersion) PublishTrackProperties();
        }
    }

    async Task ApplyTrackPropertiesAsync(string title, string artist, string album, int version, bool refreshCover,
        Func<string, Task<(ImageSource? Art, Color[] Palette, byte[]? Hash)>>? loadCover)
    {
        bool newTrack = (title, artist, album) != (_title, _artist, _album);
        string key = title + "\n" + artist + "\n" + album;
        // Polling an unchanged track must not replace its cover unless it is missing.
        bool coverWanted = refreshCover || newTrack || Art is null;
        var pendingCover = coverWanted ? loadCover?.Invoke(key) : null;
        if (newTrack && pendingCover is { IsCompleted: false })
            await Task.WhenAny(pendingCover, Task.Delay(NewTrackCoverWait));
        if (version != _refreshVersion) return;

        bool publishedWhileLoading = newTrack && pendingCover is { IsCompleted: false };
        if (newTrack)
        {
            UpdateTrackMetadata(title, artist, album);
            CancelCoverSearch();
            (_coverKey, _coverFallbackKey, _coverAttempts, _coverFailure) = (key, "", 0, "");
            if (publishedWhileLoading)
            {
                SetCover((null, CoverPalette.Plain, null));
                StartCoverRetry(title, artist, album, key);
                PublishTrackProperties();
            }
        }

        if (coverWanted)
        {
            (ImageSource? art, Color[] palette, byte[]? hash) = pendingCover is null
                ? (null, CoverPalette.Plain, null) : await pendingCover;
            if (version != _refreshVersion) return;
            // A retry/catalogue may publish provisional art while the original thumbnail is still loading.
            // Prefer a verified original over that placeholder, but never overwrite an already accepted original.
            if (publishedWhileLoading ? art is not null && (Art is null || (_thumbnailHash is null && hash is not null))
                                      : art is not null || newTrack)
                SetCover((art, palette, hash));
            if (art is null) _coverAttempts++;
        }
        if (newTrack && !publishedWhileLoading && Art is null)
            StartCoverRetry(title, artist, album, key);
        if (Art is null && _coverAttempts >= CoverFallbackAfter && title.Length > 0
            && SourceApp.DesktopMusicService(Source) != "Rustify"
            && !HasMatchedFilmPage(key))
            _ = LoadFallbackCoverAsync(title, artist, key, _sessionGeneration, _trackGeneration);
        PublishTrackProperties();
    }

    void StartCoverRetry(string title, string artist, string album, string key)
    {
        if (_session is not { } session || title.Length == 0) return;
        var snapshot = Snapshot;
        bool rustify = SourceApp.DesktopMusicService(snapshot.SourceApp) == "Rustify";
        if (rustify)
            _ = ResolveRustifyArtworkAsync(snapshot, key,
                token => Task.Run(() => SourceApp.ReadRustifyArtwork(snapshot, token), token),
                () => _ = LoadFallbackCoverAsync(title, artist, key, snapshot.SessionGeneration, snapshot.TrackGeneration));
        _ = RetryCoverAsync(session, (title, artist, album), key, _sessionGeneration, _trackGeneration, rustify);
    }

    async Task RetryCoverAsync(Session session, (string Title, string Artist, string Album) track, string key,
        long sessionGeneration, long trackGeneration, bool rustify)
    {
        CancellationToken token = _watchCts.Token;
        bool trySpotifyCover = SourceApp.DesktopMusicService(session.SourceAppUserModelId) == "Spotify";
        try
        {
            foreach (int delay in CoverRetryDelays)
            {
                await Task.Delay(delay, token);
                if (!StillMissing()) return;

                try
                {
                    var properties = await session.TryGetMediaPropertiesAsync().AsTask(token).WaitAsync(CoverRetryTimeout, token);
                    if (!StillMissing()) return;
                    if ((properties.Title ?? "", SessionArtist(properties.Artist, properties.AlbumArtist), properties.AlbumTitle ?? "") != track) continue;

                    var cover = await LoadSessionCoverAsync(properties.Thumbnail, track.Title, track.Artist, key)
                        .WaitAsync(CoverRetryTimeout, token);
                    if (!StillMissing()) return;
                    if (cover.Art is null && trySpotifyCover)
                    {
                        trySpotifyCover = false;
                        var snapshot = Snapshot;
                        var artwork = await Task.Run(() =>
                        {
                            var image = SourceApp.ReadSpotifyCover(snapshot, token);
                            return image is null ? (null, CoverPalette.Plain, null) :
                                ((ImageSource?)image, CoverPalette.Extract(image), (byte[]?)null);
                        }, token).WaitAsync(CoverRetryTimeout, token);
                        if (!StillMissing()) return;
                        cover = artwork;
                        if (cover.Art is not null) App.Log("Cover recovered from the desktop player footer.");
                    }
                    if (cover.Art is null) continue;

                    SetCover(cover);
                    Changed?.Invoke();
                    return;
                }
                catch (TimeoutException) { }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { LogCoverFailure(key, ex); }
        finally
        {
            if (!rustify && StillMissing() && key==_coverKey && !HasMatchedFilmPage(key) && !IsEmptyYouTubePage)
                _=LoadFallbackCoverAsync(track.Title,track.Artist,key,sessionGeneration,trackGeneration);
        }

        bool StillMissing() => !token.IsCancellationRequested && sessionGeneration == _sessionGeneration
            && trackGeneration == _trackGeneration && key == _coverKey
            && (Art is null || (rustify && _thumbnailHash is null));
    }

    void PublishTrackProperties()
    {
        ReadPlayback();
        ReadTimeline();
        Changed?.Invoke();
    }

    async Task<(ImageSource? Art, Color[] Palette, byte[]? Hash)> LoadSessionCoverAsync(
        IRandomAccessStreamReference? thumbnail, string title, string artist, string key)
    {
        string source = Source;
        if (FilmPagePoster.MayBeFilm(title, artist) && (SourceApp.IsBrowserSource(source) || IsBrowserName(SourceApp.Name(source))))
        {
            long session = _sessionGeneration;
            if (_filmPoster is not { } poster || poster.Session != session || poster.Key != key)
                _filmPoster = poster = (session, key, FilmPagePoster.FindAsync(source, title, _watchCts.Token));
            FilmPagePoster.Result result = await poster.Lookup;
            if (result.Matched) return (result.Art, result.Palette ?? CoverPalette.Plain, null);
        }
        return thumbnail is null ? (null, CoverPalette.Plain, null) : await LoadCoverAsync(thumbnail, key);
    }

    bool HasMatchedFilmPage(string key) => _filmPoster is { } poster && poster.Session == _sessionGeneration
        && poster.Key == key && poster.Lookup.IsCompletedSuccessfully && poster.Lookup.Result.Matched;

    async Task<(ImageSource? Art, Color[] Palette, byte[]? Hash)> LoadCoverAsync(IRandomAccessStreamReference thumbnail, string key)
    {
        try
        {
            using var source = await thumbnail.OpenReadAsync();
            using var stream = source.AsStreamForRead();
            // Avoid repeatedly doubling large arrays for normal session art.
            using var buffer = new MemoryStream((int)Math.Min(source.Size, 4UL * 1024 * 1024));
            await stream.CopyToAsync(buffer);
            if (buffer.Length == 0)
            {
                LogCoverFailure(key, new InvalidDataException("The media session returned an empty thumbnail stream."));
                return (null, CoverPalette.Plain, null);
            }
            buffer.Position = 0;
            byte[] hash = SHA256.HashData(buffer);
            if (Art is { } current && _thumbnailHash is { } previous && hash.AsSpan().SequenceEqual(previous))
                return (current, Palette, previous);
            buffer.Position = 0;
            var (art, palette) = await Task.Run(() => CoverPalette.Decode(buffer));
            return (art, palette, hash);
        }
        catch (Exception ex)
        {
            LogCoverFailure(key, ex);
            return (null, CoverPalette.Plain, null);
        }
    }

    // The metadata poll repeats every two seconds: log each distinct reason once per track, not every retry.
    void LogCoverFailure(string key, Exception ex)
    {
        string reason = ex.GetType().Name + ": " + ex.Message;
        if (key != _coverKey || reason == _coverFailure) return;
        _coverFailure = reason;
        App.Log(new InvalidOperationException("Cover thumbnail failed for \"" + key.Replace('\n', '|') + "\".", ex));
    }

    CancellationTokenSource? _artSearch;
    async Task LoadFallbackCoverAsync(string title, string artist, string key, long sessionGeneration, long trackGeneration)
    {
        if (key == _coverFallbackKey || string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title)
            || IsEmptyYouTubePage) return;
        _artSearch?.Cancel();
        using var search=CancellationTokenSource.CreateLinkedTokenSource(_watchCts.Token);
        _artSearch=search;
        _coverFallbackKey = key;
        try
        {
            using MemoryStream? image = await CoverFallback.FindAsync(title, artist,search.Token,Duration.TotalSeconds);
            if (image is null || !StillCurrent()) return;
            (ImageSource art, Color[] palette) = await Task.Run(() => CoverPalette.Decode(image));
            // Back on the UI thread; the track may have changed while the picture was downloading.
            if (!StillCurrent()) return;
            (Art, Palette, _thumbnailHash) = (art, palette, null);
            _catalogueCover = true;
            App.Log("Cover recovered from music catalogue.");
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or System.Text.Json.JsonException
            or NotSupportedException or FileFormatException)
        {
            App.Log(ex);
        }

        finally { if(_artSearch==search) _artSearch=null; }

        bool StillCurrent() => !search.IsCancellationRequested && sessionGeneration == _sessionGeneration && trackGeneration == _trackGeneration
            && key == _coverKey && Art is null && !IsEmptyYouTubePage;
    }

    // The browser signal is only a short-lived overlay for the selected Windows media session.
    (Guid Id, int Tab, int Frame, string Token)? _bufferOwner;
    long _bufferAt, _browserNotBefore, _browserLastSignal;
    bool _browserPosition, _browserPaused;
    internal bool Buffering => _bufferOwner != null && !_browserPaused;

    void ClearBrowserBuffer(bool resetIdentity = false)
    {
        _bufferOwner = null;
        _browserPaused = false;
        if (!resetIdentity) return;
        _browserPosition = false;
        _browserLastSignal = 0;
        _browserNotBefore = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    internal static bool MatchesBrowserBuffer(BrowserLikes.BufferSignal sample, string title, string artist,
        double length, double current, bool hasPosition, bool alreadyOwned)
    {
        if (!double.IsFinite(sample.Position) || sample.Position is < 0 or > 604800 ||
            !double.IsFinite(sample.Duration) || sample.Duration < 0 ||
            (sample.Duration > 0 && sample.Position > sample.Duration + 1)) return false;
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(sample.Title) ||
            !string.Equals(title.Trim(), sample.Title.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrWhiteSpace(artist) && !string.IsNullOrWhiteSpace(sample.Artist) &&
            !string.Equals(artist.Trim(), sample.Artist.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
        if (length > 0 && sample.Duration > 0 && Math.Abs(sample.Duration - length) > 3) return false;
        // Don't acquire from a same-name tab at a completely different point in playback.
        return alreadyOwned || !hasPosition || Math.Abs(sample.Position - current) <= 8;
    }

    internal void BrowserBuffer(Guid id, BrowserLikes.BufferSignal? sample)
    {
        if (sample == null)
        {
            if (_bufferOwner?.Id != id) return;
            ClearBrowserBuffer();
            PublishTrackProperties();
            return;
        }
        if (sample.Token is not { Length: > 0 and <= 48 } || sample.Tab < 0 || sample.Frame < 0) return;
        var owner = (id, sample.Tab, sample.Frame, sample.Token);
        bool owns = _bufferOwner == owner;
        if (sample.State == "release")
        {
            if (!owns) return;
            ClearBrowserBuffer();
            PublishTrackProperties();
            return;
        }

        string source = Source;
        if (_session == null || !SourceApp.IsBrowserSource(source) ||
            sample.State is not ("playing" or "waiting" or "paused") || (_bufferOwner != null && !owns)) return;
        string browser = SourceApp.Name(source).Trim().ToLowerInvariant();
        bool gecko = browser is "zen" or "zen browser" or "firefox" or "mozilla firefox" or "librewolf" or "waterfox"
            || source.EndsWith("zen.exe", StringComparison.OrdinalIgnoreCase)
            || source.EndsWith("firefox.exe", StringComparison.OrdinalIgnoreCase)
            || source.EndsWith("librewolf.exe", StringComparison.OrdinalIgnoreCase)
            || source.EndsWith("waterfox.exe", StringComparison.OrdinalIgnoreCase);
        if (sample.Engine != (gecko ? "gecko" : "chromium")) return;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (sample.ObservedAt < Math.Max(_browserNotBefore, now - 12000) || sample.ObservedAt <= _browserLastSignal
            || sample.ObservedAt > now + 2000) return;
        if (!owns && (sample.State != "waiting" || !IsLive)) return;
        if (!MatchesBrowserBuffer(sample, Title, Artist, _sourceDuration.IsKnown ? _sourceDuration.Value.TotalSeconds : 0,
            RunningPosition.TotalSeconds, _clock.HasPosition, owns)) return;

        _browserLastSignal = sample.ObservedAt;
        _browserPosition = true;
        _browserPaused = sample.State == "paused";
        _bufferOwner = sample.State == "playing" ? null : owner;
        _bufferAt = Environment.TickCount64;
        ApplyPlayback(sample.State == "playing", _clock.Rate);
        _clock.ConfirmSeek(TimeSpan.FromSeconds(sample.Position));
        Changed?.Invoke();
    }

    bool ReadPlayback()
    {
        if (_session == null) return false;
        try
        {
            var info = _session.GetPlaybackInfo();
            Status status = info.PlaybackStatus;
            if (_bufferOwner != null && (Environment.TickCount64 - _bufferAt > (_browserPaused ? 3000 : 30000) ||
                status is Status.Stopped or Status.Closed)) ClearBrowserBuffer();
            bool playing = _bufferOwner == null && status == Status.Playing;
            double rate = PlaybackClock.ValidRate(info.PlaybackRate ?? 1);
            bool changed = ApplyPlayback(playing, rate) || status != _status;
            if (status != _status)
            {
                _status = status;
                if (IsLive) _bar.ResetRetry();
                else ForgetBar();
            }
            return changed;
        }
        catch
        {
            return false;
        }
    }

    internal bool ApplyPlayback(bool playing, double rate)
    {
        rate = PlaybackClock.ValidRate(rate);
        bool changed = playing != IsPlaying || rate != _clock.Rate;
        _clock.SetPlayback(playing, rate);
        IsPlaying = playing;
        return changed;
    }

    // Диагностика: сырой SMTC-таймлайн; пишется только при изменении.
    (TimeSpan Start, TimeSpan End, TimeSpan Position, DateTimeOffset UpdatedAt, bool Playing, bool NoTimeline)? _timelineDiag;

    void LogTimeline(TimeSpan start, TimeSpan end, TimeSpan position, DateTimeOffset updatedAt)
    {
        var state = (start, end, position, updatedAt, IsPlaying, _noTimeline);
        if (state == _timelineDiag) return;
        _timelineDiag = state;
        App.Log($"media timeline: start={start:g} end={end:g} pos={position:g} updated={updatedAt:HH:mm:ss.fff} playing={IsPlaying} noTimeline={_noTimeline} clockPos={RunningPosition:g}");
    }

    bool ReadTimeline()
    {
        if (_bufferOwner != null) return false;
        if (_session == null) return false;
        try
        {
            var timeline = _session.GetTimelineProperties();
            LogTimeline(timeline.StartTime, timeline.EndTime, timeline.Position, timeline.LastUpdatedTime);
            // Конец нулевой или таймлайна нет: через паузу перечитываем таймлайн (один раз на трек).
            if (timeline.EndTime <= timeline.StartTime) ScheduleTimelineRecheck();
            return ApplyTimeline(timeline.StartTime, timeline.EndTime, timeline.Position, timeline.LastUpdatedTime);
        }
        catch
        {
            return false;
        }
    }

    // Однократная перепроверка таймлайна для текущего трека. Защита от повторов: не больше одной проверки на трек,
    // а смена трека или сессии (новое поколение) снова разрешает одну.
    void ScheduleTimelineRecheck()
    {
        if (_timelineRecheckTrack == _trackGeneration) return;
        _timelineRecheckTrack = _trackGeneration;
        _ = RecheckTimelineAsync(_sessionGeneration, _trackGeneration);
    }

    async Task RecheckTimelineAsync(long session, long track)
    {
        await Task.Delay(TimelineRecheckMs);
        await _ui.InvokeAsync(() =>
        {
            if (session != _sessionGeneration || track != _trackGeneration || _session == null) return;
            if (ReadPlayback() | ReadTimeline()) Changed?.Invoke();
        });
    }

    internal bool ApplyTimeline(TimeSpan start, TimeSpan end, TimeSpan position, DateTimeOffset updatedAt)
    {
        // LastUpdatedTime is not a track ID: the current timeline may arrive before metadata.
        TrackDuration previousDuration = DisplayDuration;
        PositionQuality previousQuality = _positionQuality;
        // Отчёт с нулевой длиной (start = end = 0, pos = 0) приходит между нормальными, но с настоящей меткой времени.
        // Раньше он стирал известную длительность и сбрасывал часы на 0. Пока длительность известна, такой отчёт игнорируем.
        if (end <= start && _sourceDuration.IsKnown && _session != null) return false;
        bool noTimeline = updatedAt.Year < UnsetYear && end <= start;
        // Browsers send transient reports without an end time (ads, tab switches). Keep the known end of the same track
        // instead of dropping it; a new track resets timing in ResetTrackTiming, so stale ends are not carried over.
        if (noTimeline && _sourceDuration.IsKnown && _session != null) return false;
        if (noTimeline)
        {
            if (!_noTimeline && previousQuality != PositionQuality.Unknown)
            {
                TimeSpan heldPosition = RunningPosition;
                if (!_clock.ApplyTimeline(position - start, updatedAt)) return false;
                // Missing timing cannot disprove the last monotonic position. The fallback decides its quality.
                _clock.AnchorPosition(heldPosition);
            }
            _noTimeline = true;
            UpdateBarDuration();
            return previousDuration != DisplayDuration || previousQuality != _positionQuality;
        }

        TimeSpan duration = end > start ? end - start : TimeSpan.Zero;
        TrackDuration sourceDuration = duration > TimeSpan.Zero ? new(duration, DurationOrigin.MediaSession) : TrackDuration.Unknown;
        // Position, duration and mode belong to one report. Reject them together before changing shared state.
        bool anchored = _clock.ApplyTimeline(position - start, updatedAt, sourceDuration.IsKnown ? sourceDuration.Value : null);
        if (!anchored) return false;
        _noTimeline = false;
        _sourceDuration = sourceDuration;
        // Без конца в таймлайне берём оценку из лирики (если уже известна), а не ноль.
        _duration = duration > TimeSpan.Zero ? duration : _assumedLength;
        _positionQuality = _clock.LastTimelineReliable ? PositionQuality.MediaSession : PositionQuality.Estimated;
        return anchored || previousDuration != DisplayDuration || previousQuality != _positionQuality;
    }

    async Task WatchPlaybackAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(IsPlaying ? PollPlayingMs : PollPausedMs, token);
                ObserveSessions();
                AttachSession();
                if (ReadPlayback() | ReadTimeline()) Changed?.Invoke();
                // Aggregate browser sessions sometimes omit the event when their media tab changes.
                if (_session != null && !_metadataPolling && _activeRefreshes == 0 && DateTime.UtcNow >= _metadataPollAt)
                    _ = PollMetadataAsync();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception failure) { App.Log(failure); }
        }
    }

    async Task PollMetadataAsync()
    {
        _metadataPolling = true;
        _metadataPollAt = DateTime.UtcNow.AddSeconds(2);
        try { await RefreshAsync(refreshCover: false); }
        finally { _metadataPolling = false; }
    }

    async Task WatchBarAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(IsPlaying ? PollPlayingMs : PollPausedMs, token);
                Session? session = _session;
                long generation = _sessionGeneration;
                long trackGeneration = _trackGeneration;
                int seekVersion = _seekVersion;
                if (session == null || !IsLive) continue;
                string app = Source;
                if (!_noTimeline) continue;
                if (!PlayerBar.Supports(app)) continue;
                PlayerBar.Reading? reading = await Task.Run(() => _bar.Read(app));
                if (SameSession(session, _session) && _noTimeline && IsLive)
                    TryApplyBarReading(reading, generation, trackGeneration, seekVersion);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception failure) { App.Log(failure); }
        }
    }

    internal bool TryApplyBarReading(PlayerBar.Reading? reading, long sessionGeneration, long trackGeneration, int? seekVersion = null)
    {
        if (sessionGeneration != _sessionGeneration || trackGeneration != _trackGeneration
            || seekVersion is int seek && seek != _seekVersion) return false;
        ApplyBarReading(reading);
        return true;
    }

    internal void ApplyBarReading(PlayerBar.Reading? reading)
    {
        bool hadTrack = HasTrack;
        (string title, string artist, TimeSpan duration) = (Title, Artist, _duration);
        PositionQuality previousQuality = _positionQuality;
        _barSearched = true;

        if (reading is { } bar)
        {
            _barFound = true;
            if (bar.Text != _barText)
            {
                if (_title.Length == 0) _clock.Reset();
                ForgetBar();
                _barFound = true;
                _barText = bar.Text;
                int dash = bar.Text.IndexOf(BarSeparator, StringComparison.Ordinal);
                (_barArtist, _barTitle) = dash > 0 ? (bar.Text[..dash], bar.Text[(dash + BarSeparator.Length)..]) : ("", bar.Text);
            }
            _barMisses = 0;
            if (bar.Time is { } time && time != _barTime)
            {
                _barTime = time;
                _barSeekUnanchored = false;
                _clock.AnchorPosition(time);
            }
            MeasureLength(bar.Percent);
        }
        else if (_barFound && ++_barMisses >= BarMissesToForget)
        {
            ForgetBar();
        }

        if (Title != title || Artist != artist) _trackGeneration++;
        UpdateBarDuration();
        if (HasTrack != hadTrack || Title != title || Artist != artist || _duration != duration
            || previousQuality != _positionQuality) Changed?.Invoke();
    }

    void MeasureLength(int percent)
    {
        if (percent == _barPercent) return;

        bool stepped = IsPlaying && percent == _barPercent + 1;
        _barPercent = percent;
        if (!stepped || percent < FirstProgressEstimatePercent || percent >= 100 || _barSeekUnanchored) return;
        if (percent < RefineProgressEstimatePercent && (_measuredLength > TimeSpan.Zero || _assumedLength > TimeSpan.Zero)) return;

        double length = RunningPosition.TotalSeconds * 100 / (percent - 0.5);
        if (length >= 1 && (_measuredLength == TimeSpan.Zero || Math.Abs(length - _measuredLength.TotalSeconds) > 50.0 / percent))
            _measuredLength = TimeSpan.FromSeconds(Math.Round(length));
    }

    void UpdateBarDuration()
    {
        if (_assumedLength > TimeSpan.Zero && _barPercent >= 0
            && Math.Abs(RunningPosition / _assumedLength * 100 - _barPercent) > 1.5 + 150 / _assumedLength.TotalSeconds)
            _assumedLength = TimeSpan.Zero;
        _duration = !_barFound ? TimeSpan.Zero : _measuredLength > TimeSpan.Zero ? _measuredLength : _assumedLength;
        _sourceDuration = _barFound && _measuredLength > TimeSpan.Zero
            ? new(_measuredLength, DurationOrigin.ProgressEstimate) : TrackDuration.Unknown;
        _positionQuality = !_barFound || _barSeekUnanchored ? PositionQuality.Unknown
            : _barTime == TimeSpan.MinValue ? PositionQuality.Estimated : PositionQuality.PlayerBar;
    }

    void ForgetBar()
    {
        _barFound = false;
        _barText = _barTitle = _barArtist = "";
        _barTime = TimeSpan.MinValue;
        _barPercent = -1;
        _barSeekUnanchored = false;
        _measuredLength = _assumedLength = TimeSpan.Zero;
    }
}
