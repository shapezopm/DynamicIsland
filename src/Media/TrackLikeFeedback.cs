namespace DynamicIsland;

internal enum TrackLikeCompletion { Stale, Confirmed, Unconfirmed }

// Only reported state affects the heart. Failure feedback is separate from selection.
internal sealed class TrackLikeFeedback
{
    TrackSnapshot? _track;
    internal bool? Confirmed { get; private set; }
    internal string? Failure { get; private set; }

    internal void Reset(TrackSnapshot track)
    {
        _track = track;
        Confirmed = null;
        Failure = null;
    }

    internal void Observe(TrackSnapshot track, bool? state)
    {
        if (track.SameIdentity(_track) && state.HasValue) Confirmed = state;
    }

    internal void Begin(TrackSnapshot track)
    {
        if (track.SameIdentity(_track)) Failure = null;
    }

    internal TrackLikeCompletion Complete(TrackSnapshot track, bool? desired, bool? reported)
    {
        if (!track.SameIdentity(_track)) return TrackLikeCompletion.Stale;
        if (reported.HasValue && (!desired.HasValue || desired == reported))
        {
            Confirmed = reported;
            Failure = null;
            return TrackLikeCompletion.Confirmed;
        }
        Failure = desired switch
        {
            true => "Лайк не подтверждён",
            false => "Снятие лайка не подтверждено",
            null => "Изменение лайка не подтверждено",
        };
        return TrackLikeCompletion.Unconfirmed;
    }
}
