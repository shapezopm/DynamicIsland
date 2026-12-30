using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace DynamicIsland;

static partial class SourceApp
{
    internal static string? DesktopMusicService(string appId)
    {
        string file = Path.GetFileName(appId).ToLowerInvariant();
        if (file.StartsWith("spotifyab.spotifymusic_", StringComparison.Ordinal)) return "Spotify";
        return file switch
        {
            "spotify.exe" or "spotify" => "Spotify",
            "rustify.exe" or "rustify" => "Rustify",
            "arsound.exe" or "arsound" => "ARSound",
            "yandexmusic.exe" or "yandex music.exe" or "yandex-music.exe" or "яндекс музыка.exe" => "Яндекс Музыка",
            "youtube music.exe" or "youtube-music.exe" or "youtube music desktop app.exe" or "ytmdesktop.exe"
                or "pear desktop.exe" or "pear-desktop.exe" => "YouTube Music",
            "vk music.exe" or "vkmusic.exe" or "вк музыка.exe" => "VK Музыка",
            _ => null,
        };
    }

    internal static Dictionary<string, string> RunningDesktopMusicApps()
    {
        var apps = new Dictionary<string, string>();
        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    string appId = process.ProcessName + ".exe";
                    if (DesktopMusicService(appId) is { } service && process.MainWindowHandle != IntPtr.Zero)
                        apps.TryAdd(service, appId);
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
        return apps;
    }

    internal sealed record DesktopLike(string Service, IntPtr Window, int[] ButtonId, bool? Liked) {
        internal string? RustifyUri { get; init; }
        internal TrackSnapshot? ArsoundTrack { get; init; }
        internal uint ArsoundProcessId { get; init; }
    }
    sealed record DesktopControls(DesktopLike Track, AutomationElement Button);

    static readonly Condition DesktopLinks = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink);
    static readonly Condition DesktopTrackLabels = new OrCondition(DesktopLinks,
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
    static readonly Condition DesktopButtons = new OrCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));
    static readonly string[] PlayerGroupNames =
        ["Панель «Сейчас играет»", "Now playing bar", "Now Playing Bar", "Плеер", "Player", "Музыкальный плеер", "Music player"];
    static readonly (string Text, bool Liked)[] SpotifyConfirmations =
    [
        ("Добавлено в плейлист «Любимые треки».", true),
        ("Удалено из плейлиста «Любимые треки».", false),
        ("Добавлено в плейлист «Любимые треки»", true), ("Удалено из плейлиста «Любимые треки»", false),
        ("Добавлено в любимые треки", true), ("Удалено из любимых треков", false),
        ("Added to Liked Songs", true), ("Added to Liked Songs.", true),
        ("Removed from Liked Songs", false), ("Removed from Liked Songs.", false),
    ];

    internal static DesktopLike? ReadDesktopLike(TrackSnapshot track, CancellationToken token) =>
        DesktopMusicService(track.SourceApp) == "ARSound" ? ArsoundFooter(track,token)?.Track :
            RustifyNative(track, token) ?? FindDesktopControls(track, token)?.Track ?? SpotifyWindowTarget(track, token);

    static DesktopLike? SpotifyWindowTarget(TrackSnapshot track, CancellationToken token, IntPtr window = default)
    {
        if (DesktopMusicService(track.SourceApp) != "Spotify" ||
            string.IsNullOrWhiteSpace(track.Title) || string.IsNullOrWhiteSpace(track.Artist)) return null;
        var windows = window == IntPtr.Zero ? Windows(track.SourceApp).Where(IsWindowVisible) : new[] { window };
        string title = DesktopTrackText(track.Artist + " - " + track.Title);
        var matches = new List<IntPtr>(1);
        foreach (var handle in windows)
        {
            token.ThrowIfCancellationRequested();
            if (!IsWindow(handle) || !SameName(DesktopTrackText(WindowTitle(handle)), title)) continue;
            GetWindowThreadProcessId(handle, out uint pid);
            if (OwnsProcess(track.SourceApp, pid)) matches.Add(handle);
        }
        // The native title follows Windows' media session even when the background
        // Chromium accessibility tree is still showing an older song.
        return matches.Count == 1 ? new("Spotify", matches[0], [], null) : null;
    }

    static DesktopControls? FindDesktopControls(TrackSnapshot track, CancellationToken token, IntPtr window = default)
    {
        if (DesktopMusicService(track.SourceApp) is not { } service
            || string.IsNullOrWhiteSpace(track.Title) || string.IsNullOrWhiteSpace(track.Artist)) return null;
        var groups = new OrCondition(PlayerGroupNames.Select(name => (Condition)new PropertyCondition(
            AutomationElement.NameProperty, name, PropertyConditionFlags.IgnoreCase)).ToArray());
        var windows = window == IntPtr.Zero ? Windows(track.SourceApp).Where(IsWindowVisible).Take(4) : new[] { window };
        DesktopControls? result = null;
        foreach (var handle in windows)
        {
            token.ThrowIfCancellationRequested();
            if (!IsWindow(handle)) continue;
            GetWindowThreadProcessId(handle, out uint pid);
            if (!OwnsProcess(track.SourceApp, pid)) continue;
            try
            {
                var root = AutomationElement.FromHandle(handle);
                if (service=="Rustify")
                {
                    if (RustifyFooter(root,track) is not { Heart: { } heart } footer) continue;
                    if (result != null) return null;
                    var id = heart.GetRuntimeId();
                    var liked = ReadRustifyState(handle, heart, footer.Action, token);
                    // The view may repaint/reuse a node without changing its runtime ID.
                    if (RustifyFooter(root,track) is not { Heart: { } afterHeart } current ||
                        !SameRustifyObservation(id, afterHeart.GetRuntimeId(), footer.Action, current.Action) ||
                        !RustifyToggleStillMatches(afterHeart, liked)) continue;
                    result = new(new(service,handle,id,liked),afterHeart);
                    continue;
                }
                foreach (AutomationElement group in root.FindAll(TreeScope.Descendants, groups))
                {
                    token.ThrowIfCancellationRequested();
                    var player = MatchingPlayerRegion(group, track, service);
                    if (player is null) continue;
                    DesktopControls? item = null;
                    foreach (AutomationElement button in player.FindAll(TreeScope.Descendants, DesktopButtons))
                    {
                        if (!button.Current.IsEnabled || !TryReadDesktopButton(service, button, out bool? liked)) continue;
                        if (item is not null) { item = null; break; }
                        item = new(new(service, handle, button.GetRuntimeId(), liked), button);
                    }
                    if (item is null) continue;
                    if (result is not null && !result.Track.ButtonId.SequenceEqual(item.Track.ButtonId)) return null;
                    result = item;
                }
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException) { }
        }
        return result;
    }

    sealed record RustifyRegion(AutomationElement Artwork, AutomationElement? Heart, string Action);
    static readonly Condition RustifyAnchors = new AndCondition(DesktopButtons,
        new PropertyCondition(AutomationElement.NameProperty, "Now Playing", PropertyConditionFlags.IgnoreCase));

    // Start at the artwork button, never at generic "Like" buttons (library rows use those too).
    // Only its containing group or two wrappers are eligible; never combine controls across windows.
    static RustifyRegion? RustifyFooter(AutomationElement root, TrackSnapshot track)
    {
        RustifyRegion? found = null;
        var seen = new HashSet<string>();
        foreach (AutomationElement anchor in root.FindAll(TreeScope.Descendants, RustifyAnchors))
        {
            var parent = anchor;
            for (int level = 0; level < 3; level++)
            {
                parent = TreeWalker.ControlViewWalker.GetParent(parent);
                if (parent == null || parent.Current.ControlType != ControlType.Group) break;
                if (!seen.Add(string.Join(",",parent.GetRuntimeId()))) break;
                var leaves = new List<AutomationElement>(24);
                if (!RustifyLeaves(parent,leaves,0)) continue;
                var names = leaves.Select(e => DesktopTrackText(e.Current.Name)).ToArray();
                var match = MatchRustifyTransport(names, track.Title, track.Artist);
                if (match is null) continue;
                var art = leaves[0];
                if (art.Current.ControlType != ControlType.Button) continue;
                if (found != null && !found.Artwork.GetRuntimeId().SequenceEqual(art.GetRuntimeId())) return null;
                int at = match.Value;
                var heart = at >= 0 ? leaves[at] : null;
                if (heart != null && (!heart.Current.IsEnabled || heart.Current.IsOffscreen ||
                    (heart.Current.ControlType != ControlType.Button && heart.Current.ControlType != ControlType.CheckBox))) heart = null;
                found = new(art, heart, heart == null ? "" : names[at]);
                break;
            }
        }
        return found;
    }

    static bool RustifyLeaves(AutomationElement group, List<AutomationElement> leaves, int depth)
    {
        var children = group.FindAll(TreeScope.Children, Condition.TrueCondition);
        if (depth > 2 || children.Count > 64) return false;
        foreach (AutomationElement child in children)
        {
            var type = child.Current.ControlType;
            if (type == ControlType.Group) { if (!RustifyLeaves(child, leaves, depth+1)) return false; }
            else if (type == ControlType.Button || type == ControlType.CheckBox || type == ControlType.Hyperlink ||
                (type == ControlType.Text && !string.IsNullOrWhiteSpace(child.Current.Name))) leaves.Add(child);
            if (leaves.Count > 64) return false;
        }
        return true;
    }

    // null: not this transport; -1: correct artwork and metadata but no unambiguous actionable heart.
    internal static int? MatchRustifyTransport(string[] names, string title, string artist)
    {
        if (names.Length < 6 || names[0] != "now playing" || string.IsNullOrWhiteSpace(title) ||
            string.IsNullOrWhiteSpace(artist) || names[1] != DesktopTrackText(title)) return null;
        string credit = DesktopTrackText(artist);
        for (int end = 3; end <= Math.Min(18,names.Length-3); end++)
        {
            var artists = names[2..end];
            if (artists.Any(string.IsNullOrEmpty)) continue;
            // Do not collapse to the first credited artist or reorder collaborators.
            if (!(new[]{", ", " & ", "; ", " / "}.Any(sep => string.Join(sep,artists) == credit))) continue;
            var actions = names[end..];
            if (actions[0] is not ("like" or "unlike" or "remove from liked songs" or "add to liked songs"
                or "play" or "pause" or "shuffle" or "previous" or "next")) continue;
            if (actions.Count(n=>n=="previous") != 1 || actions.Count(n=>n=="next") != 1 ||
                actions.Count(n=>n is "play" or "pause") != 1) continue;
            int at = -1;
            for (int i=end; i<names.Length; i++)
            {
                if (names[i] is not ("like" or "unlike" or "remove from liked songs" or "add to liked songs")) continue;
                if (at >= 0) return -1;
                at = i;
            }
            return at;
        }
        return null;
    }

    static AutomationElement? MatchingPlayerRegion(AutomationElement group, TrackSnapshot track, string service)
    {
        if (service != "Spotify")
            return HasDesktopTrack(group, track, DesktopTrackLabels) ? group : null;
        foreach (AutomationElement child in group.FindAll(TreeScope.Children, Condition.TrueCondition))
        {
            string name = child.Current.Name;
            if ((name.StartsWith("Сейчас играет:", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Now playing:", StringComparison.OrdinalIgnoreCase))
                && HasDesktopTrack(child, track, DesktopLinks)) return child;
        }
        return null;
    }

    static bool HasDesktopTrack(AutomationElement group, TrackSnapshot track, Condition labels)
    {
        string title = DesktopTrackText(track.Title), artist = DesktopTrackText(track.Artist);
        var names = group.FindAll(TreeScope.Descendants, labels).Cast<AutomationElement>()
            .Select(label => DesktopTrackText(label.Current.Name)).ToHashSet(StringComparer.Ordinal);
        if (!names.Contains(title)) return false;
        if (names.Contains(artist)) return true;
        string[] credits = artist.Split([",", " & ", " feat. "], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return credits.Length > 1 && credits.All(names.Contains);
    }

    static string DesktopTrackText(string value) =>
        string.Join(' ', value.Normalize(NormalizationForm.FormKC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    static bool TryReadDesktopButton(string service, AutomationElement button, out bool? liked)
    {
        string label = DesktopTrackText(button.Current.Name);
        liked = label switch
        {
            "remove from liked songs" or "удалить из любимых треков" or "убрать из понравившихся"
                or "удалить из понравившихся" or "убрать лайк" or "unlike" or "remove like"
                or "удалить из плейлиста «любимые треки»" or "убрать из плейлиста «любимые треки»"
                or "убрать отметку \"нравится\"" => true,
            "add to liked songs" or "save to your liked songs" or "добавить в любимые треки"
                or "добавить в плейлист «любимые треки»"
                or "добавить в понравившиеся" => false,
            _ => null,
        };
        if (liked is not null) return true;
        if (service == "Spotify")
            return label is "add to playlist" or "добавить в плейлист";
        if (label is not ("нравится" or "мне нравится" or "like" or "i like this")) return false;
        if (!button.TryGetCurrentPattern(TogglePattern.Pattern, out object pattern)) return false;
        var state = ((TogglePattern)pattern).Current.ToggleState;
        if (state == ToggleState.Indeterminate) return false;
        liked = state == ToggleState.On;
        return true;
    }

    internal static async Task<DesktopLike?> ChangeDesktopLikeAsync(TrackSnapshot track, DesktopLike expected, bool? desired,
        Func<Task<bool>>? validateArsoundSession = null)
    {
        try
        {
            if (expected.Service == "ARSound" || DesktopMusicService(track.SourceApp) == "ARSound")
                return validateArsoundSession == null ? null : await ChangeArsoundLikeAsync(track,expected,desired,validateArsoundSession).ConfigureAwait(false);
            if (expected.RustifyUri != null && desired.HasValue)
                return await SetRustifyAsync(track, expected, desired.Value).ConfigureAwait(false);
            var controls = FindDesktopControls(track, CancellationToken.None, expected.Window);
            if (controls is null) return null;
            var latest = controls.Track;
            if (latest.Service == "Spotify")
                return await ChangeSpotifyLikeAsync(track, controls, desired).ConfigureAwait(false);

            if (latest.Liked is null || desired is null) return null;
            bool rustify = latest.Service == "Rustify";
            bool rebound = !latest.ButtonId.SequenceEqual(expected.ButtonId);
            if (rebound && !rustify) return null;
            // Rustify can remount its transport before the click. Rebind only after a second
            // matching read of the same track/window/new control, without invoking twice.
            if (rustify && (rebound || latest.Liked == desired))
            {
                var reread = FindDesktopControls(track, CancellationToken.None, expected.Window);
                DesktopLike? first = latest;
                if (reread == null || !ConfirmRustifyTransition(ref first,reread.Track,expected.Window,latest.Liked.Value)) return null;
                controls = reread;
                latest = reread.Track;
            }
            if (latest.Liked == desired) return latest;
            if (!TryInvokeDesktopControl(controls.Button))
            {
                if (!controls.Button.TryGetCurrentPattern(TogglePattern.Pattern, out object toggle)) return null;
                ((TogglePattern)toggle).Toggle();
            }
            DesktopLike? previousMatch = null;
            foreach (int delay in rustify ? new[] { 100, 150, 220, 320, 450, 600, 750 } : new[] { 100, 100, 100, 100, 100, 100, 100 })
            {
                await Task.Delay(delay).ConfigureAwait(false);
                var after = FindDesktopControls(track, CancellationToken.None, expected.Window)?.Track;
                if (!rustify) { if (after?.Liked == desired) return after; continue; }
                // A renderer may rebuild the same footer button after invoking it. Each read is already
                // bound to this track's title, artist, footer and owning window. Require two matching
                // samples of one stable post-action control, not a forever-stable pre-click runtime ID.
                if (ConfirmRustifyTransition(ref previousMatch, after, expected.Window, desired.Value))
                    return after;
            }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException)
        {
            App.Log($"{expected.Service} like confirmation interrupted: {ex.GetType().Name}.");
        }
        return null;
    }

    static IEnumerable<(string Id, bool Liked)> SpotifyMessages(IntPtr window)
    {
        var names = new OrCondition(SpotifyConfirmations.Select(item => (Condition)new PropertyCondition(
            AutomationElement.NameProperty, item.Text, PropertyConditionFlags.IgnoreCase)).ToArray());
        var root = AutomationElement.FromHandle(window);
        foreach (AutomationElement item in root.FindAll(TreeScope.Descendants, names))
        {
            bool liked = SpotifyConfirmations.First(known => SameName(known.Text, item.Current.Name)).Liked;
            yield return (item.Current.Name + string.Join(",", item.GetRuntimeId()), liked);
        }
    }
}
