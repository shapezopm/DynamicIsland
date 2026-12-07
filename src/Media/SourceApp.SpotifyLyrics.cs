using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace DynamicIsland;

static partial class SourceApp
{
    internal const string SpotifyLyricsProvider = "Spotify · приложение";
    static int _spotifyLyricsRead;
    const string SpotifyLyricsPanelClass = "z5jGVvMKwt3RUCcmlwby";
    static readonly Condition SpotifyTextElements = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);

    internal static async Task<LyricsCandidate?> ReadSpotifyLyricsAsync(TrackSnapshot track, CancellationToken token)
    {
        if (DesktopMusicService(track.SourceApp) != "Spotify" || Interlocked.Exchange(ref _spotifyLyricsRead, 1) != 0) return null;
        var read = Task.Run(() =>
        {
            try { return ReadSpotifyLyrics(track, token); }
            catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException)
            { return null; }
            finally { Volatile.Write(ref _spotifyLyricsRead, 0); }
        });
        try { return await read.WaitAsync(TimeSpan.FromSeconds(2), token).ConfigureAwait(false); }
        catch (TimeoutException) { return null; }
    }

    static LyricsCandidate? ReadSpotifyLyrics(TrackSnapshot track, CancellationToken token)
    {
        var footerNames = new OrCondition(PlayerGroupNames.Take(3).Select(name => (Condition)new PropertyCondition(
            AutomationElement.NameProperty, name, PropertyConditionFlags.IgnoreCase)).ToArray());
        foreach (var window in Windows(track.SourceApp).Where(IsWindowVisible).Take(4))
        {
            token.ThrowIfCancellationRequested();
            GetWindowThreadProcessId(window, out uint pid);
            if (!OwnsProcess(track.SourceApp, pid)) continue;
            var root = AutomationElement.FromHandle(window);
            var footer = root.FindFirst(TreeScope.Descendants, footerNames);
            if (footer is null || MatchingPlayerRegion(footer, track, "Spotify") is null) continue;
            var panel = FindSpotifyLyricsPanel(root, token);
            if (panel is null) continue;

            var rows = new List<string>();
            string? attribution = null;
            foreach (AutomationElement line in panel.FindAll(TreeScope.Children, SpotifyTextElements))
            {
                token.ThrowIfCancellationRequested();
                string text = line.Current.Name.Trim();
                if (text.Length == 0) continue;
                attribution = SpotifyLyricsAttribution(text);
                if (attribution is not null) break;
                if (rows.Count >= 1000 || text.Length > 4096) return null;
                rows.Add(text);
            }
            if (rows.Count < 2 || attribution is null || MatchingPlayerRegion(footer, track, "Spotify") is null) continue;
            string plain = string.Join('\n', rows);
            if (plain.Length > 65536) return null;
            return new LyricsCandidate(SpotifyLyricsProvider, null, track.Title, track.Artist, track.Album,
                0, 0, [], plain, false) { Upstream = attribution };
        }
        return null;
    }

    static AutomationElement? FindSpotifyLyricsPanel(AutomationElement root, CancellationToken token)
    {
        var cache = new CacheRequest();
        cache.Add(AutomationElement.NameProperty);
        AutomationElementCollection texts;
        using (cache.Activate()) texts = root.FindAll(TreeScope.Descendants, SpotifyTextElements);
        foreach (AutomationElement text in texts)
        {
            token.ThrowIfCancellationRequested();
            if (SpotifyLyricsAttribution(text.Cached.Name) is null) continue;
            var parent = TreeWalker.RawViewWalker.GetParent(text);
            for (int level = 0; level < 4 && parent is not null; level++, parent = TreeWalker.RawViewWalker.GetParent(parent))
                if (parent.Current.ClassName == SpotifyLyricsPanelClass) return parent;
        }
        return null;
    }

    static string? SpotifyLyricsAttribution(string text)
    {
        foreach (string prefix in new[] { "С разрешения:", "Lyrics provided by", "Provided by", "Licensed by" })
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string name = text[prefix.Length..].TrimStart(' ', ':').Trim();
                return name.Length is > 0 and <= 80 ? name : null;
            }
        return null;
    }
}
