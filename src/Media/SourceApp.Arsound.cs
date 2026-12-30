using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace DynamicIsland;

static partial class SourceApp
{
    // Arsound 0.5 exposes a flat native UIA tree. Its row/menu hearts, dislike button and
    // full-player surface are not the persistent transport's btn-like. Do not search by name.
    static readonly string[] ArsoundFooterIds = ["track-title","track-artist","btn-prev","btn-play","btn-next","btn-like"];
    static readonly Condition ArsoundFooterFilter = new OrCondition(ArsoundFooterIds.Select(id =>
        (Condition)new PropertyCondition(AutomationElement.AutomationIdProperty, id)).ToArray());
    internal static bool MatchesArsoundFooter(TrackSnapshot track, string title, string artist) =>
        !string.IsNullOrWhiteSpace(track.Title) && !string.IsNullOrWhiteSpace(track.Artist) &&
        DesktopTrackText(track.Title) == DesktopTrackText(title) && DesktopTrackText(track.Artist) == DesktopTrackText(artist);

    static DesktopControls? ArsoundFooter(TrackSnapshot track, CancellationToken token)
    {
        if (DesktopMusicService(track.SourceApp) != "ARSound") return null;
        try
        {
            DesktopControls? match = null;
            foreach (var hwnd in Windows(track.SourceApp).Where(IsWindowVisible))
            {
                token.ThrowIfCancellationRequested();
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == 0) continue;
                using var owner = System.Diagnostics.Process.GetProcessById((int)pid);
                if (!SameName(owner.ProcessName, "arsound")) continue;
                var root = AutomationElement.FromHandle(hwnd);
                var nodes = root.FindAll(TreeScope.Children, ArsoundFooterFilter).Cast<AutomationElement>().ToArray();
                if (nodes.Length != ArsoundFooterIds.Length ||
                    nodes.Any(n => n.Current.ProcessId != (int)pid) ||
                    ArsoundFooterIds.Any(id => nodes.Count(n => n.Current.AutomationId == id) != 1)) continue;
                var byId = nodes.ToDictionary(n => n.Current.AutomationId);
                var title = byId["track-title"]; var artist = byId["track-artist"]; var heart = byId["btn-like"];
                if (title.Current.ControlType != ControlType.Text || artist.Current.ControlType != ControlType.Text ||
                    !MatchesArsoundFooter(track, title.Current.Name, artist.Current.Name) ||
                    heart.Current.ControlType != ControlType.CheckBox || !heart.Current.IsEnabled || heart.Current.IsOffscreen ||
                    !heart.TryGetCurrentPattern(TogglePattern.Pattern, out var raw)) continue;
                bool? liked = ((TogglePattern)raw).Current.ToggleState switch
                    { ToggleState.On => true, ToggleState.Off => false, _ => null };
                int[] id = heart.GetRuntimeId();
                if (!liked.HasValue || id.Length == 0 || !MatchesArsoundFooter(track,title.Current.Name,artist.Current.Name)) continue;
                if (match is not null) return null;
                match = new(new("ARSound", hwnd, id, liked) { ArsoundTrack = track, ArsoundProcessId = pid }, heart);
            }
            return match;
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or
            ArgumentException or System.ComponentModel.Win32Exception) { return null; }
    }

    internal sealed record ArsoundAction(DesktopLike Target, Func<bool> ToggleOnce);
    internal static async Task<DesktopLike?> RunArsoundChange(TrackSnapshot track, DesktopLike expected, bool? desired,
        Func<ArsoundAction?> probe, Func<Task<bool>> current, Func<int,Task> wait)
    {
        bool Bound(DesktopLike observed) => observed.Service == "ARSound" && observed.Window == expected.Window &&
            observed.ArsoundProcessId == expected.ArsoundProcessId && observed.ButtonId.SequenceEqual(expected.ButtonId) &&
            track.SameIdentity(observed.ArsoundTrack);
        if (expected.Service != "ARSound" || !track.SameIdentity(expected.ArsoundTrack) || !desired.HasValue ||
            expected.Window == IntPtr.Zero || expected.ArsoundProcessId == 0 || expected.ButtonId.Length == 0 ||
            !expected.Liked.HasValue || !await current().ConfigureAwait(false)) return null;
        var before = probe();
        if (before == null || !Bound(before.Target) || !before.Target.Liked.HasValue) return null;
        if (before.Target.Liked != desired && !before.ToggleOnce()) return null;
        // Never repeat the command. Arsound can reject the request (offline, signed out, rate limit).
        // Report only its observed state, never infer success from Toggle() returning.
        var stable = 0;
        foreach (int delay in new[] { 180, 310, 450, 600, 800 })
        {
            await wait(delay).ConfigureAwait(false);
            var after = probe()?.Target;
            if (after is null || !Bound(after)) return null;
            stable = after.Liked == desired ? stable + 1 : 0;
            if (stable >= 2 && await current().ConfigureAwait(false)) return after;
        }
        return null;
    }

    static Task<DesktopLike?> ChangeArsoundLikeAsync(TrackSnapshot track, DesktopLike expected, bool? desired,
        Func<Task<bool>> validateSession)
    {
        ArsoundAction? Probe()
        {
            var c = ArsoundFooter(track, CancellationToken.None);
            if (c == null) return null;
            return new(c.Track, () =>
            {
                if (!c.Button.Current.IsEnabled || c.Button.Current.IsOffscreen ||
                    !c.Button.TryGetCurrentPattern(TogglePattern.Pattern, out var raw)) return false;
                var toggle = (TogglePattern)raw;
                if (toggle.Current.ToggleState != (c.Track.Liked == true ? ToggleState.On : ToggleState.Off)) return false;
                toggle.Toggle();
                return true;
            });
        }
        return RunArsoundChange(track, expected, desired, Probe, validateSession, Task.Delay);
    }
}
