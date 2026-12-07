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

    internal sealed record DesktopLike(string Service, IntPtr Window, int[] ButtonId, bool? Liked);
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
        FindDesktopControls(track, token)?.Track ?? SpotifyWindowTarget(track, token);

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

    internal static async Task<DesktopLike?> ChangeDesktopLikeAsync(TrackSnapshot track, DesktopLike expected, bool? desired)
    {
        try
        {
            var controls = FindDesktopControls(track, CancellationToken.None, expected.Window);
            if (controls is null) return null;
            var latest = controls.Track;
            if (latest.Service == "Spotify")
                return await ChangeSpotifyLikeAsync(track, controls, desired).ConfigureAwait(false);

            if (latest.Liked is null || desired is null || !latest.ButtonId.SequenceEqual(expected.ButtonId)) return null;
            if (latest.Liked == desired) return latest;
            if (!TryInvokeDesktopControl(controls.Button))
            {
                if (!controls.Button.TryGetCurrentPattern(TogglePattern.Pattern, out object toggle)) return null;
                ((TogglePattern)toggle).Toggle();
            }
            for (int attempt = 0; attempt < 7; attempt++)
            {
                await Task.Delay(100).ConfigureAwait(false);
                var after = FindDesktopControls(track, CancellationToken.None, expected.Window)?.Track;
                if (after?.Liked == desired) return after;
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
