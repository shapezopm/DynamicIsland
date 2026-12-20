using DynamicIsland;

internal static class LyricsVisibilityProbe
{
    sealed class Provider : ILyricsProvider
    {
        public int Calls;
        public TaskCompletionSource<ProviderSearchResult>? Pending;
        public Task<ProviderSearchResult> SearchAsync(TrackSnapshot t, CancellationToken token)
        {
            Calls++;
            return Pending?.Task ?? Task.FromResult(new ProviderSearchResult([Document(t)], LyricsStatus.AwaitingVerification, true));
        }
    }

    internal static LyricsCandidate Document(TrackSnapshot t) => new("LRCLIB", 1, t.Title, t.Artist, "",
        200, 180, [new(TimeSpan.FromSeconds(4), "Начало"), new(TimeSpan.FromSeconds(180), "Конец")], null, false) { HasValidSync = true };
    static void Check(bool value, string scenario) { if (!value) throw new Exception(scenario); Console.WriteLine("OK " + scenario); }

    public static async Task Run()
    {
        var store = new Dictionary<string, string>();
        var prefs = new LyricsSearchPreferences(k => store.GetValueOrDefault(k),
            (k, v) => { if (v is null) store.Remove(k); else store[k] = v; });
        var t = new TrackSnapshot(" test visibility ".Trim(), "Test artist", "", "test", 1, 1,
            new(TimeSpan.FromSeconds(200), DurationOrigin.MediaSession), PositionQuality.MediaSession);
        var other = t with { Title = "Different title", TrackGeneration = 2 };
        var p = new Provider();
        using var service = new LyricsService(p, preferences: prefs);
        service.Track(t);
        await service.PendingLoad;
        Check(service.Result.Status == LyricsStatus.Synced, "automatic synced fixture");
        service.TurnOff(t);
        Check(service.IsOff && service.Result.Status == LyricsStatus.Disabled && service.Result.Candidate == null
            && service.LinesFor(t.Duration).Length == 0, "hide synced document including duration-based display");
        int calls = p.Calls;
        await service.RetryAsync(t);
        await service.ClearCacheAsync();
        Check(service.IsOff && p.Calls == calls, "retry and cache clear do not unhide or search");
        service.Track(other);
        await service.PendingLoad;
        Check(!service.IsOff && service.Result.Status == LyricsStatus.Synced, "next track unaffected");
        service.TurnOff(t);
        Check(!service.IsOff, "stale hide cannot hide a new track");
        service.Track(t);
        Check(service.IsOff && service.Result.Candidate is null, "return to track retains hide");
        await service.ShowTrackLyricsAsync(t);
        Check(!service.IsOff && service.Result.Status == LyricsStatus.Synced, "restore automatic selection");

        var plain = new LyricsCandidate("Локальный текст", null, t.Title, t.Artist, "", 0, 0, [],
            "Свет на пустой набережной\nШаги возвращаются домой\nВечер ложится на крыши домов", false);
        Check(service.SelectCandidate(t, plain, imported:true) && service.Result.Status == LyricsStatus.Plain, "manually selected plain text");
        service.TurnOff(t);
        Check(service.IsOff && service.Result.Candidate is null, "hide manually selected plain text");
        using var second = new LyricsService(p, preferences:prefs);
        second.Track(t);
        calls = p.Calls;
        await second.ShowTrackLyricsAsync(t);
        Check(second.HasManualSelection && second.Result.Candidate?.PlainLyrics == plain.PlainLyrics && p.Calls == calls,
            "restore pinned plain text after reopening without network");

        var delayed = new Provider { Pending = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        using var race = new LyricsService(delayed, preferences:prefs);
        race.Track(other);
        var late = race.PendingLoad;
        race.TurnOff(other);
        delayed.Pending.SetResult(new([Document(other)], LyricsStatus.AwaitingVerification, true));
        await late;
        Check(race.IsOff && !race.IsPending && !race.IsSearchingSources && race.Result.Candidate == null,
            "late source response cannot reinsert hidden text");
    }
}
