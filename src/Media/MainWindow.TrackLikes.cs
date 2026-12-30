using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    static string BrowserMusicInstructions => IslandLocale.T("media.extensionSteps", "Установите расширение, вставьте код и нажмите «Подключить». Обновите вкладку с музыкой.");
    sealed record LikeTarget(string Service, bool? Liked, BrowserLikes.Track? Browser = null, Uri? SoundCloud = null,
        bool VerifiedAddress = false, SourceApp.DesktopLike? Desktop = null);

    BrowserLikes? _browserLikes;
    CancellationTokenSource? _trackLikeLookup;
    TrackSnapshot? _likeSnapshot;
    LikeTarget? _likeTarget;
    string? _likeService, _likeBlocked;
    bool _likePlaying, _likeBusy;
    bool _likeSiteChecked;
    readonly TrackLikeFeedback _trackLikeFeedback = new();
    double _trackLikeFeedbackUntil;
    bool _trackHeartLiked;
    bool _nativeBrowserLikes;
    bool _browserExtensionObserved;
    bool _browserExtensionSeen;
    long? _browserExtensionLastSeen;
    static readonly int[] LikeLookupDelays = [0, 110, 230, 460, 850];
    double _nextHeartRetry, _nextBridgeRetry;

    void PollTrackLikes()
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (_trackLikeFeedbackUntil > 0 && now >= _trackLikeFeedbackUntil) HideTrackLikeFeedback();
        if (_browserLikes is null && now >= _nextBridgeRetry)
            StartBrowserLikes();
        if (_browserExtensionLastSeen.HasValue)
            RefreshBrowserLikesStatus();
        if (_view == View.MediaBig && (_likeTarget is null || _likeTarget.Browser is not null || _likeTarget.Desktop is not null)
            && _trackLikeLookup is null && !_likeBusy && now >= _nextHeartRetry && _media.HasTrack
            && (SourceApp.IsBrowserSource(_media.Source) || SourceApp.DesktopMusicService(_media.Source) is not null))
            RefreshTrackHeart(force: true);
    }

    void StartBrowserLikes()
    {
        _nextBridgeRetry = _clock.Elapsed.TotalSeconds + 15;
        string code = Settings.BrowserLikesCode;
        if (code.Length != 64 || !code.All(Uri.IsHexDigit)) return;
        var bridge = new BrowserLikes(code);
        try
        {
            bridge.Start();
            _browserLikes = bridge;
            bridge.DownloadComplete += QueueDownload;
            bridge.BufferChanged += (id,sample) => Dispatcher.InvokeAsync(() =>
            {
                if (_browserLikes == bridge || sample == null) _media.BrowserBuffer(id,sample);
            });
            bridge.Changed += () => Dispatcher.BeginInvoke(() =>
            {
                if (_browserLikes != bridge) return;
                RefreshBrowserLikesStatus();
                if (_likeTarget?.Browser is { } tab && !bridge.CanReach(tab))
                {
                    _likeTarget = null;
                    _likeBlocked = null;
                    ShowPendingHeart();
                }
                _nextHeartRetry = 0;
                if (_view == View.MediaBig && !_likeBusy) RefreshTrackHeart(force: true);
            });
        }
        catch (HttpListenerException ex)
        {
            bridge.Dispose();
            App.Log(ex);
        }
        RefreshBrowserLikesStatus();
    }

    void StopTrackLikes()
    {
        _trackLikeLookup?.Cancel();
        _browserLikes?.Dispose();
        _browserLikes = null;
    }

    void RefreshBrowserLikesStatus()
    {
        bool connected = _browserLikes?.Connected == true;
        if (connected)
        {
            _browserExtensionSeen = true;
            _browserExtensionLastSeen = Stopwatch.GetTimestamp();
        }
        else if (_browserExtensionLastSeen is long seen && Stopwatch.GetElapsedTime(seen).TotalSeconds >= 5)
            _browserExtensionLastSeen = null;
        if (connected != _browserExtensionObserved)
        {
            _browserExtensionObserved = connected;
            App.Log(connected ? "Browser likes extension connected." : "Browser likes extension disconnected.");
            if (_panel == Panel.Integrations)
            {
                _integrationMedia = null;
                RefreshIntegrationPlayback();
            }
        }
        bool showExtension = _browserExtensionLastSeen.HasValue;
        string status = showExtension ? "Подключено + расширение"
            : _browserExtensionSeen ? ConnectIntegration : InstallBrowserIntegration;
        SetIntegrationStatus("Браузер", status, showExtension ? _green : _nativeBrowserLikes ? _orange : BrushResource("Faint"));
        if (LoadedPage(View.BrowserMusic))
        {
            BrowserMusicStatus.Text = showExtension ? IslandLocale.T("media.webConnected", "Браузер подключён") : _browserLikes is null
                ? IslandLocale.T("media.unavailable", "Подключение недоступно") : IslandLocale.T("media.waiting", "Ожидает подключения");
            BrowserMusicStatusDot.Fill = showExtension ? _green : BrushResource("Faint");
            BrowserMusicCopy.IsEnabled = _browserLikes is not null;
        }
        if (LoadedPage(View.BrowserMusicGuide)) BrowserGuideCopy.IsEnabled = _browserLikes is not null;
    }

    void BrowserLikes_Click(object sender, RoutedEventArgs e)
    {
        string code = Settings.BrowserLikesCode;
        if (code.Length != 64 || !code.All(Uri.IsHexDigit))
            Settings.BrowserLikesCode = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        if (_browserLikes is null) StartBrowserLikes();
        RefreshBrowserLikesStatus();
        MediaCopyCaption(BrowserMusicCopy,"media.codeCopy","Скопировать код");
        SetBrowserMusicHint(_browserLikes is null ? "media.portBusy" : "media.extensionSteps", _browserLikes is null
            ? IslandLocale.T("media.portBusy", "Не удалось запустить подключение. Проверьте, свободен ли локальный порт 47616.")
            : BrowserMusicInstructions, error: _browserLikes is null);
        ShowPanel(Panel.BrowserMusic);
    }

    void BrowserMusicBack_Click(object sender, RoutedEventArgs e) => Integrations_Click(sender, e);

    void BrowserMusicCopy_Click(object sender, RoutedEventArgs e) => TryCopyBrowserMusicCode();

    bool TryCopyBrowserMusicCode()
    {
        try
        {
            Clipboard.SetText(Settings.BrowserLikesCode);
            MediaCopyCaption(BrowserMusicCopy,"media.codeCopied","Код скопирован");
            SetBrowserMusicHint("media.extensionSteps",BrowserMusicInstructions);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException ex)
        {
            App.Log(ex);
            MediaCopyCaption(BrowserMusicCopy,"media.codeCopy","Скопировать код");
            SetBrowserMusicHint("media.copyFailed",IslandLocale.T("media.copyFailed", "Не удалось скопировать код. Повторите нажатие."), error: true);
            return false;
        }
    }

    static void MediaCopyCaption(Button button,string key,string fallback)
    {
        ShellLocale.SetKey(button,key);
        var text=IslandLocale.T(key,fallback);
        button.Content=text;
        AutomationProperties.SetName(button,text);
    }

    void SetBrowserMusicHint(string key,string message, bool error = false)
    {
        ShellLocale.SetKey(BrowserMusicHint,key);
        BrowserMusicHint.Text = message;
        BrowserMusicHint.Foreground = error ? _red : _dim;
    }

    void BrowserMusicFirefox_Click(object sender, RoutedEventArgs e) =>
        OpenIntegrationSite("https://addons.mozilla.org/ru/firefox/addon/dynamicisland-music/");

    void BrowserMusicGuide_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        MediaCopyCaption(BrowserGuideCopy,"media.codeCopy","Скопировать код");
        BrowserGuideError.Visibility = Visibility.Collapsed;
        ShowPanel(Panel.BrowserMusicGuide);
    }

    void BrowserMusicGuideBack_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.BrowserMusic);

    void BrowserMusicGuideFolder_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        BrowserGuideError.Visibility = Visibility.Collapsed;
        try
        {
            string local=System.IO.Path.Combine(AppContext.BaseDirectory,"BrowserExtensions","Chromium");
            string folder=System.IO.File.Exists(System.IO.Path.Combine(local,"manifest.json")) ? local
                : $"https://github.com/{ReleaseRepository}/tree/main/Assets/BrowserExtensions/Chromium";
            Process.Start(new ProcessStartInfo(folder)
                { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            App.Log(ex);
            BrowserGuideError.Tag="media.extensionFolder";
            BrowserGuideError.Text = IslandLocale.F("media.openFail","Не удалось открыть: {0}",IslandLocale.T("media.extensionFolder", "Папка расширения"));
            BrowserGuideError.Visibility = Visibility.Visible;
        }
    }

    void BrowserMusicGuideCopy_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        bool copied = TryCopyBrowserMusicCode();
        MediaCopyCaption(BrowserGuideCopy,copied?"media.codeCopied":"media.codeCopy",copied?"Код скопирован":"Скопировать код");
        BrowserGuideError.Tag="media.copyFailed";
        BrowserGuideError.Text = copied ? "" : BrowserMusicHint.Text;
        BrowserGuideError.Visibility = copied ? Visibility.Collapsed : Visibility.Visible;
    }

    async void RefreshTrackHeart(bool force = false)
    {
        TrackSnapshot track = _media.Snapshot;
        bool playing = _media.IsPlaying;
        bool sameTrack = track.SameIdentity(_likeSnapshot);
        if (!force && sameTrack && (playing == _likePlaying || _likeTarget is not null || !playing)) return;
        if (sameTrack && (_likeBusy || _trackLikeLookup is not null)) return;
        string? desktopService = SourceApp.DesktopMusicService(track.SourceApp);
        bool supported = _media.HasTrack && (SourceApp.IsBrowserSource(track.SourceApp) || desktopService is not null);
        bool sameSource = supported && _likeSnapshot?.SourceApp == track.SourceApp
            && _likeSnapshot.SessionGeneration == track.SessionGeneration;
        _likeSnapshot = track;
        _likePlaying = playing;
        _trackLikeLookup?.Cancel();
        _trackLikeLookup = null;
        if (!sameTrack)
        {
            _trackLikeFeedback.Reset(track);
            HideTrackLikeFeedback();
            _likeTarget = null;
            _likeSiteChecked = false;
            _likeBlocked = null;
            if (!sameSource) _likeService = null;
            ShowPendingHeart();
        }
        if (!supported) return;
        using var lookup = new CancellationTokenSource();
        _trackLikeLookup = lookup;
        try
        {
            LikeTarget? target = null;
            SourceApp.SoundCloudPlayer? soundCloud = null;
            Uri? checkedAddress = null;
            long started = Stopwatch.GetTimestamp();
            bool refreshingBrowser = sameTrack && _likeTarget?.Browser is not null;
            bool refreshingDesktop = sameTrack && _likeTarget?.Desktop is not null;
            if (desktopService is not null)
            {
                RecognizeLikeService(track, desktopService);
                if (desktopService == "Spotify" && _browserLikes is { SpotifyConnected: true } spotifyBridge)
                {
                    var item = await spotifyBridge.ReadAsync(track, playing, null, null, lookup.Token);
                    if (lookup.IsCancellationRequested || !track.SameIdentity(_media.Snapshot)) return;
                    if (item is { Liked: not null, Blocked: null })
                        target = new(item.Service, item.Liked, Browser: item);
                }
            }
            if (desktopService is not null && target is null)
            {
                var desktop = await Task.Run(() => SourceApp.ReadDesktopLike(track, lookup.Token), lookup.Token);
                if (lookup.IsCancellationRequested || !track.SameIdentity(_media.Snapshot)) return;
                if (desktop is not null)
                {
                    // Spotify can expose a generic playlist button after a verified change.
                    if (desktop.Service == "Spotify" && desktop.Liked is null && refreshingDesktop &&
                        _likeTarget?.Desktop?.Window == desktop.Window)
                        desktop = desktop with { Liked = _likeTarget.Liked };
                    if (SourceApp.CanActOnDesktopLike(desktop.Service, desktop.Liked))
                        target = new(desktop.Service, desktop.Liked, Desktop: desktop);
                    else
                        RecognizeLikeService(track, desktopService, "heart-state");
                }
                else RecognizeLikeService(track, desktopService, "player-control");
            }
            int attempts = desktopService is not null ? 0 : refreshingBrowser ? 1 : LikeLookupDelays.Length;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                int delay = LikeLookupDelays[attempt];
                if (delay > 0) await Task.Delay(delay, lookup.Token);
                var bridge = _browserLikes;
                bool lastAttempt = attempt == attempts - 1 || Stopwatch.GetElapsedTime(started) > TimeSpan.FromSeconds(3);
                if (bridge?.Connected == true)
                {
                    var item = await bridge.ReadAsync(track, _media.IsPlaying, null, null, lookup.Token);
                    if (lookup.IsCancellationRequested || !track.SameIdentity(_media.Snapshot)) return;
                    if (item is { Blocked: null })
                    {
                        target = new(item.Service, item.Liked, Browser: item);
                        break;
                    }
                    if (item is not null)
                        RecognizeLikeService(track, item.Service, item.Blocked);
                }
                if (!refreshingBrowser && SourceApp.IsBrowserSource(track.SourceApp)
                    && (lastAttempt || bridge?.Connected != true && attempt is 0 or 2))
                {
                    soundCloud = await Task.Run(() => SourceApp.ReadSoundCloudPlayer(track, token: lookup.Token), lookup.Token);
                    if (lookup.IsCancellationRequested || !track.SameIdentity(_media.Snapshot)) return;
                    if (soundCloud is { } player)
                        RecognizeLikeService(track, "SoundCloud", player.State switch
                        {
                            SourceApp.SoundCloudLike.SignInRequired => "sign-in",
                            SourceApp.SoundCloudLike.TrackButtonMissing => "player-control",
                            SourceApp.SoundCloudLike.ArtistMismatch => "track-verification",
                            _ => null,
                        });
                    bool verifiedAddress = false;
                    TrackSnapshot current = _media.Snapshot;
                    if (soundCloud is { State: SourceApp.SoundCloudLike.ArtistMismatch, Track: var address }
                        && address != checkedAddress && current.Duration.CanMatch && track.SameIdentity(current))
                    {
                        checkedAddress = address;
                        if (await SoundCloudWaveform.VerifyPlayingTrackAsync(current, address, lookup.Token))
                        {
                            soundCloud = await Task.Run(() => SourceApp.ReadSoundCloudPlayer(current, address,
                                token: lookup.Token, verifiedAddress: true), lookup.Token);
                            verifiedAddress = soundCloud is not null;
                        }
                    }
                    if (soundCloud?.State is SourceApp.SoundCloudLike.Liked or SourceApp.SoundCloudLike.Unliked)
                    {
                        target = new("SoundCloud", soundCloud.Value.State == SourceApp.SoundCloudLike.Liked,
                            SoundCloud: soundCloud.Value.Track, VerifiedAddress: verifiedAddress);
                        break;
                    }
                    if (soundCloud?.State == SourceApp.SoundCloudLike.SignInRequired) break;
                }
                if (lastAttempt) break;
            }
            if (lookup.IsCancellationRequested || !track.SameIdentity(_media.Snapshot)) return;
            // Older extensions can return only a working like target. Use the browser's
            // accessible page to distinguish a music service from an unrelated video.
            if (target is null && desktopService is null && !_likeSiteChecked && soundCloud is null)
            {
                string? site = await Task.Run(() => SourceApp.FindMusicIntegration(track.SourceApp,
                    track.Title, track.Artist, reportOtherSite: true), lookup.Token);
                if (lookup.IsCancellationRequested || !track.SameIdentity(_media.Snapshot)) return;
                _likeSiteChecked = site is not null;
                if (site == "" && _likeBlocked is null) _likeService = null;
                else if (site is { Length: > 0 } && _likeBlocked is null) RecognizeLikeService(track, site);
            }
            _likeTarget = target;
            if (target is not null)
            {
                _likeService = target.Service;
                _likeBlocked = null;
                SoundCloudHeart.SetVisible(true);
                SoundCloudHeart.IsEnabled = !_likeBusy;
                SetTrackHeart(target, animate: false);
                if (!refreshingBrowser && !refreshingDesktop)
                    App.Log($"{target.Service} track like target resolved via {(target.Desktop is not null ? "desktop player" : target.Browser is not null ? "browser extension" : "player session")} in {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0} ms.");
            }
            if (target?.SoundCloud is not null || soundCloud?.State == SourceApp.SoundCloudLike.SignInRequired)
            {
                _nativeBrowserLikes = target?.SoundCloud is not null;
                RefreshBrowserLikesStatus();
            }
            if (target?.Service == "SoundCloud" || soundCloud?.State == SourceApp.SoundCloudLike.SignInRequired)
                SetSoundCloudStatus(target?.Service == "SoundCloud");
        }
        catch (OperationCanceledException) when (lookup.IsCancellationRequested) { }
        catch (Exception ex) { App.Log(ex); }
        finally
        {
            if (_trackLikeLookup == lookup)
            {
                _trackLikeLookup = null;
                _nextHeartRetry = _clock.Elapsed.TotalSeconds + (_likeTarget is not null || _likeService is null ? 5 : desktopService is null ? 1 : 2);
                if (_likeTarget is null)
                    ShowPendingHeart();
            }
        }
    }

    void RecognizeLikeService(TrackSnapshot track, string service, string? blocked = null)
    {
        if (!track.SameIdentity(_media.Snapshot) || !track.SameIdentity(_likeSnapshot)) return;
        if (blocked is not null && (_likeService != service || _likeBlocked != blocked))
            App.Log($"{service} like unavailable: {blocked}.");
        _likeService = service;
        _likeBlocked = blocked;
        if (_likeTarget is null) ShowPendingHeart();
    }

    void ShowPendingHeart()
    {
        bool visible = _media.HasTrack && _likeService is not null;
        SoundCloudHeart.SetVisible(visible);
        SoundCloudHeart.IsEnabled = visible && !_likeBusy && SourceApp.DesktopMusicService(_media.Source) == "Spotify";
        if (!visible) return;
        DrawTrackHeart(_trackLikeFeedback.Confirmed == true, animate: false);
        SoundCloudHeart.Opacity = _trackLikeFeedback.Confirmed.HasValue ? 1 : .62;
        SoundCloudHeart.ToolTip = _trackLikeFeedback.Failure ?? (_likeBlocked switch
        {
            "sign-in" => IslandLocale.T("media.signIn", "Войди в аккаунт") + " · " + _likeService,
            "heart-state" => IslandLocale.T("media.heartWait", "Жду состояния сердечка в плеере") + " · " + _likeService,
            "player-control" => IslandLocale.T("media.likeUnavailable", "Кнопка «Нравится» пока недоступна") + " · " + _likeService,
            _ => IslandLocale.T("media.trackConfirm", "Жду подтверждения текущего трека") + " · " + _likeService,
        });
        AutomationProperties.SetName(SoundCloudHeart, IslandLocale.T("media.favorites", "Понравившиеся"));
        AutomationProperties.SetItemStatus(SoundCloudHeart, (string)SoundCloudHeart.ToolTip);
    }

    void SetSoundCloudStatus(bool? signedIn) => SetIntegrationStatus("SoundCloud",
        signedIn == true ? "Подключено" : ConnectIntegration,
        signedIn == true ? _green : BrushResource("Faint"));

    void SoundCloudLink_Click(object sender, RoutedEventArgs e) => OpenIntegrationSite("https://soundcloud.com/");

    async void SoundCloudHeart_Click(object sender, RoutedEventArgs e)
    {
        // This is a local player action, not the cover/source navigation gesture.
        if (SourceApp.DesktopMusicService(_media.Source) == "ARSound") e.Handled = true;
        if (_likeBusy || !_media.HasTrack ||
            _likeSnapshot is not { } track || !track.SameIdentity(_media.Snapshot)) return;
        bool spotify = SourceApp.DesktopMusicService(track.SourceApp) == "Spotify";
        if (spotify && _likeTarget?.Browser is null && _browserLikes?.SpotifyConnected != true &&
            !SourceApp.IsSpotifyForeground(track.SourceApp))
        {
            SoundCloudHeart.ToolTip = IslandLocale.T("media.changeLikeSpotify", "Spotify в фоне · открой плеер, чтобы изменить лайк");
            AutomationProperties.SetItemStatus(SoundCloudHeart, (string)SoundCloudHeart.ToolTip);
            return;
        }
        LikeTarget? target = _likeTarget;
        bool pendingSpotify = target is null && spotify;
        if (target is null && !pendingSpotify) return;
        _trackLikeLookup?.Cancel();
        _likeBusy = true;
        _trackLikeFeedback.Begin(track);
        HideTrackLikeFeedback();
        SoundCloudHeart.IsEnabled = false;
        SoundCloudHeart.ToolTip = IslandLocale.T("media.likeUpdating", "Обновляю понравившиеся…");
        AutomationProperties.SetItemStatus(SoundCloudHeart, (string)SoundCloudHeart.ToolTip);
        long start = Stopwatch.GetTimestamp();
        bool? desired = null;
        try
        {
            if (spotify && target?.Browser is null && _browserLikes is { SpotifyConnected: true } spotifyBridge)
            {
                var match = await spotifyBridge.ReadAsync(track, _media.IsPlaying, null, null, CancellationToken.None);
                if (!track.SameIdentity(_media.Snapshot)) return;
                if (match is { Liked: not null, Blocked: null })
                    target = new(match.Service, match.Liked, Browser: match);
            }
            if (target is null && pendingSpotify)
            {
                foreach (int delay in LikeLookupDelays.Take(4))
                {
                    if (delay > 0) await Task.Delay(delay);
                    if (!track.SameIdentity(_media.Snapshot)) return;
                    var player = await Task.Run(() => SourceApp.ReadDesktopLike(track, CancellationToken.None));
                    if (!track.SameIdentity(_media.Snapshot)) return;
                    if (player is null) continue;
                    target = new(player.Service, player.Liked, Desktop: player);
                    break;
                }
            }
            if (target is null)
            {
                ReportUnconfirmedLike(track, desired);
                return;
            }
            _trackLikeFeedback.Observe(track, target.Liked);
            desired = !target.Liked;
            LikeTarget? result = null;
            if (target.Browser is { } tab && _browserLikes is { } bridge)
            {
                var response = await bridge.ReadAsync(track, _media.IsPlaying, tab, desired, CancellationToken.None);
                if (response is { Liked: not null, Blocked: null }) result = target with { Liked = response.Liked, Browser = response };
            }
            else if (target.Desktop is { } desktop)
            {
                var response = await Task.Run(() => SourceApp.ChangeDesktopLikeAsync(track, desktop, desired,
                    () => Dispatcher.InvokeAsync(() => _media.IsCurrentArsoundLikeTrackAsync(track)).Task.Unwrap()));
                if (response?.Liked is not null) result = target with { Liked = response.Liked, Desktop = response };
            }
            else if (target.SoundCloud is { } address)
            {
                var state = desired == true ? SourceApp.SoundCloudLike.Liked : SourceApp.SoundCloudLike.Unliked;
                var response = await Task.Run(() => SourceApp.ReadSoundCloudPlayer(track, address, state,
                    verifiedAddress: target.VerifiedAddress));
                if (response?.State == state) result = target with { Liked = desired };
                if (response?.State == SourceApp.SoundCloudLike.SignInRequired)
                {
                    _nativeBrowserLikes = false;
                    SetSoundCloudStatus(false);
                    RefreshBrowserLikesStatus();
                }
            }

            if (!track.SameIdentity(_media.Snapshot)) return;
            TrackLikeCompletion completion = _trackLikeFeedback.Complete(track, desired, result?.Liked);
            if (completion == TrackLikeCompletion.Stale) return;
            App.Log($"{target.Service} track like: {(completion == TrackLikeCompletion.Confirmed ? "confirmed" : "unconfirmed")} in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms.");
            if (completion == TrackLikeCompletion.Confirmed && result is not null)
            {
                _likeTarget = result;
                SetTrackHeart(result, animate: result.Liked != target.Liked);
            }
            else PresentUnconfirmedLike();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            ReportUnconfirmedLike(track, desired);
        }
        finally
        {
            _likeBusy = false;
            if (_likeTarget is not null) SoundCloudHeart.IsEnabled = true;
            else ShowPendingHeart();
            if (_view == View.MediaBig && (_likeTarget is null || !track.SameIdentity(_media.Snapshot)))
                RefreshTrackHeart(force: true);
        }
    }

    void ReportUnconfirmedLike(TrackSnapshot track, bool? desired)
    {
        if (track.SameIdentity(_media.Snapshot)
            && _trackLikeFeedback.Complete(track, desired, null) == TrackLikeCompletion.Unconfirmed)
            PresentUnconfirmedLike();
    }

    void PresentUnconfirmedLike()
    {
        _likeTarget = null;
        _likeBlocked = null;
        ShowPendingHeart();
        TrackHeartFeedback.Text = _trackLikeFeedback.Failure;
        TrackHeartFeedback.SetVisible(true);
        _trackLikeFeedbackUntil = _clock.Elapsed.TotalSeconds + 4;
        FrameworkElementAutomationPeer.FromElement(TrackHeartFeedback)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    void HideTrackLikeFeedback()
    {
        if (_trackLikeFeedbackUntil == 0) return;
        _trackLikeFeedbackUntil = 0;
        TrackHeartFeedback.SetVisible(false);
        TrackHeartFeedback.Text = "";
    }

    void SetTrackHeart(LikeTarget target, bool animate)
    {
        if (_likeSnapshot is { } track) _trackLikeFeedback.Observe(track, target.Liked);
        DrawTrackHeart(_trackLikeFeedback.Confirmed == true, animate);
        SoundCloudHeart.Opacity = _trackLikeFeedback.Confirmed.HasValue ? 1 : .62;
        string label = target.Liked switch
        {
            true => IslandLocale.T("media.likeRemove", "Убрать из понравившихся") + " · " + target.Service,
            false => IslandLocale.T("media.likeAdd", "Добавить в понравившиеся") + " · " + target.Service,
            null => IslandLocale.T("media.likeToggle", "Переключить «Понравившиеся»") + " · " + target.Service,
        };
        SoundCloudHeart.ToolTip = _trackLikeFeedback.Failure ?? label;
        AutomationProperties.SetName(SoundCloudHeart, label);
        AutomationProperties.SetItemStatus(SoundCloudHeart, _trackLikeFeedback.Failure ?? "");
    }

    void DrawTrackHeart(bool liked, bool animate)
    {
        _trackHeartLiked = liked;
        Rect from = SoundCloudHeartReveal.Rect;
        var to = liked ? new Rect(0, 0, 19, 18) : new Rect(0, 18, 19, 0);
        SoundCloudHeartReveal.BeginAnimation(RectangleGeometry.RectProperty, null);
        SoundCloudHeartReveal.Rect = to;
        if (animate && from != to)
            SoundCloudHeartReveal.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(from, to, Ms(190))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop,
            });
        SoundCloudHeartOutline.Stroke = BrushResource("Dim");
        UpdateTrackHeartHover(_view == View.MediaBig && SoundCloudHeart.IsMouseOver);
    }

    void TrackHeart_HoverChanged(object sender, MouseEventArgs e) =>
        UpdateTrackHeartHover(_view == View.MediaBig && SoundCloudHeart.IsMouseOver);

    void UpdateTrackHeartHover(bool hovered, bool animate = true)
    {
        bool removing = hovered && _trackHeartLiked;
        SetHoverOpacity(TrackHeartTint, hovered && !_trackHeartLiked ? 1 : 0, animate, 180);
        SetHoverOpacity(TrackHeartGlyph, removing ? .84 : 1, animate, 180);
    }
}
