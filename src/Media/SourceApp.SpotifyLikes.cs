using System.Windows.Automation;

namespace DynamicIsland;

static partial class SourceApp
{
    static readonly Condition SpotifyPlaylistMenu = new PropertyCondition(AutomationElement.AutomationIdProperty, "curation-sheet-list");
    static readonly Condition SpotifyFavorites = new AndCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
        SpotifyNames("Любимые треки", "Liked Songs"));
    static readonly Condition SpotifyMenuDone = new AndCondition(DesktopButtons, SpotifyNames("Готово", "Done"));
    static readonly Condition SpotifyMenuCancel = new AndCondition(DesktopButtons, SpotifyNames("Отмена", "Cancel"));

    internal static bool IsSpotifyForeground(string appId)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        return pid != 0 && OwnsProcess(appId, pid);
    }

    static Condition SpotifyNames(params string[] labels) => new OrCondition(labels.Select(label => (Condition)new PropertyCondition(
        AutomationElement.NameProperty, label, PropertyConditionFlags.IgnoreCase)).ToArray());

    static async Task<DesktopLike?> ChangeSpotifyLikeAsync(TrackSnapshot track, DesktopControls controls, bool? desired)
    {
        var current = controls.Track;
        if (desired is bool target && current.Liked == target) return current;
        if (GetForegroundWindow() != current.Window) return null;
        var root = AutomationElement.FromHandle(current.Window);
        // A pre-existing playlist dialog could belong to a row other than the now-playing track.
        if (root.FindFirst(TreeScope.Descendants, SpotifyPlaylistMenu) is not null) return null;
        var previousMessages = SpotifyMessages(current.Window).Select(message => message.Id).ToHashSet();
        if (!TryOpenSpotifyControl(current.Window, controls.Button)) return null;

        AutomationElement? openedMenu = null;
        try
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                await Task.Delay(70).ConfigureAwait(false);
                if (SpotifyLikeMessage(current, previousMessages, desired) is { } confirmed) return confirmed;
                openedMenu = root.FindFirst(TreeScope.Descendants, SpotifyPlaylistMenu);
                if (openedMenu is not null) break;
                var after = FindDesktopControls(track, CancellationToken.None, current.Window)?.Track;
                if (current.Liked == false && desired != false && after is { Liked: null } &&
                    after.ButtonId.SequenceEqual(current.ButtonId)) return after with { Liked = true };
            }
            if (openedMenu is null) return null;
            var matches = openedMenu.FindAll(TreeScope.Descendants, SpotifyFavorites);
            if (matches.Count != 1 || !matches[0].TryGetCurrentPattern(TogglePattern.Pattern, out object pattern)) return null;
            var checkbox = (TogglePattern)pattern;
            if (checkbox.Current.ToggleState == ToggleState.Indeterminate ||
                FindDesktopControls(track, CancellationToken.None, current.Window) is null) return null;
            bool liked = checkbox.Current.ToggleState == ToggleState.On;
            bool intended = desired ?? !liked;
            if (liked == intended) return current with { Liked = liked };
            if (GetForegroundWindow() != current.Window) return null;
            checkbox.Toggle();

            for (int attempt = 0; attempt < 6; attempt++)
            {
                await Task.Delay(60).ConfigureAwait(false);
                if (SpotifyMenuButton(openedMenu, SpotifyMenuDone) is not { } done || !done.Current.IsEnabled) continue;
                if ((checkbox.Current.ToggleState == ToggleState.On) != intended ||
                    FindDesktopControls(track, CancellationToken.None, current.Window) is null ||
                    GetForegroundWindow() != current.Window || !TryInvokeDesktopControl(done)) return null;
                openedMenu = null;
                break;
            }
            if (openedMenu is not null) return null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                await Task.Delay(80).ConfigureAwait(false);
                if (SpotifyLikeMessage(current, previousMessages, intended) is { } confirmed) return confirmed;
                var after = FindDesktopControls(track, CancellationToken.None, current.Window)?.Track;
                if (after?.Liked == intended) return after;
            }
            // Spotify also confirms multi-playlist edits with a generic toast. In that case,
            // read the persisted checkbox from a new menu on the same now-playing control.
            var refreshed = FindDesktopControls(track, CancellationToken.None, current.Window);
            if (refreshed is null || refreshed.Track.Liked is not null ||
                root.FindFirst(TreeScope.Descendants, SpotifyPlaylistMenu) is not null || !TryOpenSpotifyControl(current.Window, refreshed.Button)) return null;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                await Task.Delay(60).ConfigureAwait(false);
                openedMenu = root.FindFirst(TreeScope.Descendants, SpotifyPlaylistMenu);
                if (openedMenu is null) continue;
                var saved = openedMenu.FindAll(TreeScope.Descendants, SpotifyFavorites);
                if (saved.Count == 1 && saved[0].TryGetCurrentPattern(TogglePattern.Pattern, out object savedPattern) &&
                    ((TogglePattern)savedPattern).Current.ToggleState == (intended ? ToggleState.On : ToggleState.Off))
                    return refreshed.Track with { Liked = intended };
                break;
            }
            return null;
        }
        finally
        {
            if (openedMenu is not null && GetForegroundWindow() == current.Window &&
                SpotifyMenuButton(openedMenu, SpotifyMenuCancel) is { } cancel)
                TryInvokeDesktopControl(cancel);
        }
    }

    static AutomationElement? SpotifyMenuButton(AutomationElement menu, Condition condition)
    {
        var node = menu;
        for (int i = 0; i < 4 && node is not null; i++, node = TreeWalker.RawViewWalker.GetParent(node))
        {
            var matches = node.FindAll(TreeScope.Children, condition);
            if (matches.Count == 1) return matches[0];
        }
        return null;
    }

    static DesktopLike? SpotifyLikeMessage(DesktopLike track, HashSet<string> previous, bool? desired)
    {
        var message = SpotifyMessages(track.Window).FirstOrDefault(item =>
            !previous.Contains(item.Id) && (desired is null || item.Liked == desired));
        return message.Id is null ? null : track with { Liked = message.Liked };
    }

    static bool TryOpenSpotifyControl(IntPtr window, AutomationElement button)
    {
        if (GetForegroundWindow() != window || !button.Current.IsEnabled) return false;
        if (button.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object pattern))
        {
            var popup = (ExpandCollapsePattern)pattern;
            if (popup.Current.ExpandCollapseState != ExpandCollapseState.Collapsed) return false;
            popup.Expand();
            return true;
        }
        return TryInvokeDesktopControl(button);
    }

    static bool TryInvokeDesktopControl(AutomationElement element)
    {
        if (!element.Current.IsEnabled || !element.TryGetCurrentPattern(InvokePattern.Pattern, out object action)) return false;
        ((InvokePattern)action).Invoke();
        return true;
    }
}
