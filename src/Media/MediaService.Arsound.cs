namespace DynamicIsland;

sealed partial class MediaService
{
    // Called on the UI dispatcher for an explicit heart press, not on the render/poll timer.
    // Avoid steering a different source (or a second ambiguous Arsound SMTC session).
    internal async Task<bool> IsCurrentArsoundLikeTrackAsync(TrackSnapshot expected)
    {
        var selected = _session;
        if (selected == null || _manager == null || !expected.SameIdentity(Snapshot) ||
            SourceApp.DesktopMusicService(expected.SourceApp) != "ARSound") return false;
        try
        {
            var sessions = _manager.GetSessions().Where(s => s.SourceAppUserModelId == expected.SourceApp).ToArray();
            if (sessions.Length != 1 || !SameSession(selected,sessions[0])) return false;
            using var timeout = new CancellationTokenSource(750);
            var props = await selected.TryGetMediaPropertiesAsync().AsTask(timeout.Token);
            return SameSession(selected,_session) && expected.SameIdentity(Snapshot) &&
                SourceApp.MatchesArsoundFooter(expected, props.Title ?? "", SessionArtist(props.Artist,props.AlbumArtist)) &&
                (props.AlbumTitle ?? "") == expected.Album;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }
}
