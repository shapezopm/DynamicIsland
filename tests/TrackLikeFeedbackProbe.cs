using DynamicIsland;

internal static class TrackLikeFeedbackProbe
{
    static void Check(bool ok, string scenario)
    {
        if (!ok) throw new InvalidOperationException(scenario);
        Console.WriteLine("OK " + scenario);
    }

    internal static int Run()
    {
        var track = new TrackSnapshot("check track", "artist", "", "test", 1, 1, TrackDuration.Unknown, PositionQuality.Unknown);
        var next = track with { TrackGeneration = 2 };
        var heart = new TrackLikeFeedback();
        heart.Reset(track);
        heart.Observe(track, false);
        Check(heart.Confirmed == false && heart.Failure is null, "initial confirmed unliked");

        Check(heart.Complete(track, true, true) == TrackLikeCompletion.Confirmed
            && heart.Confirmed == true && heart.Failure is null, "matching like confirms");
        Check(heart.Complete(track, false, null) == TrackLikeCompletion.Unconfirmed
            && heart.Confirmed == true && heart.Failure == "Снятие лайка не подтверждено", "missing unlike reply keeps filled heart");
        heart.Observe(track, null);
        Check(heart.Confirmed == true && heart.Failure is not null, "unknown poll preserves last confirmed and failure");
        Check(heart.Complete(track, false, true) == TrackLikeCompletion.Unconfirmed
            && heart.Confirmed == true, "opposite reply cannot confirm unlike");
        heart.Begin(track);
        Check(heart.Confirmed == true && heart.Failure is null, "manual retry clears notice, not heart");
        Check(heart.Complete(track, false, false) == TrackLikeCompletion.Confirmed
            && heart.Confirmed == false, "matching removal confirms");
        Check(heart.Complete(track, true, false) == TrackLikeCompletion.Unconfirmed
            && heart.Confirmed == false && heart.Failure == "Лайк не подтверждён", "opposite reply cannot confirm like");
        heart.Observe(track, true);
        Check(heart.Confirmed == true, "later independently reported state is authoritative");

        heart.Reset(next);
        Check(heart.Confirmed is null && heart.Failure is null, "new track starts neutral");
        Check(heart.Complete(track, true, true) == TrackLikeCompletion.Stale
            && heart.Confirmed is null && heart.Failure is null, "late result for previous track ignored");
        heart.Observe(track, false);
        Check(heart.Confirmed is null, "late passive state for previous track ignored");
        Check(heart.Complete(next, null, null) == TrackLikeCompletion.Unconfirmed
            && heart.Confirmed is null && heart.Failure is not null, "unknown toggle failure keeps neutral");
        Check(heart.Complete(next, null, true) == TrackLikeCompletion.Confirmed
            && heart.Confirmed == true && heart.Failure is null, "Spotify-style toggle can confirm liked");
        Check(heart.Complete(next, null, false) == TrackLikeCompletion.Confirmed
            && heart.Confirmed == false && heart.Failure is null, "Spotify-style toggle can confirm unliked");
        return 0;
    }
}
