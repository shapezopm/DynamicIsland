namespace DynamicIsland;

internal enum TrackLikeCompletion { Stale, Confirmed, Unconfirmed }

// Only reported state affects the heart. Failure feedback is separate from selection.
internal sealed class TrackLikeFeedback
{
    TrackSnapshot? _track;
    internal bool? Confirmed { get; private set; }
    enum Failed { Add, Remove, Change }
    Failed? _failed;
    internal string? Failure => _failed switch {
        Failed.Add => IslandLocale.T("media.likeUnconfirmed", "Лайк не подтверждён"),
        Failed.Remove => IslandLocale.T("media.unlikeUnconfirmed", "Снятие лайка не подтверждено"),
        Failed.Change => IslandLocale.T("media.changeUnconfirmed", "Изменение лайка не подтверждено"),
        _ => null
    };

    internal void Reset(TrackSnapshot track)
    {
        _track = track;
        Confirmed = null;
        _failed = null;
    }

    internal void Observe(TrackSnapshot track, bool? state)
    {
        if (track.SameIdentity(_track) && state.HasValue) Confirmed = state;
    }

    internal void Begin(TrackSnapshot track)
    {
        if (track.SameIdentity(_track)) _failed = null;
    }

    internal TrackLikeCompletion Complete(TrackSnapshot track, bool? desired, bool? reported)
    {
        if (!track.SameIdentity(_track)) return TrackLikeCompletion.Stale;
        if (reported.HasValue && (!desired.HasValue || desired == reported))
        {
            Confirmed = reported;
            _failed = null;
            return TrackLikeCompletion.Confirmed;
        }
        _failed = desired switch
        {
            true => Failed.Add,
            false => Failed.Remove,
            null => Failed.Change,
        };
        return TrackLikeCompletion.Unconfirmed;
    }
}
