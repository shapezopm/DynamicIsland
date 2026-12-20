using DynamicIsland;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

// Exercise the actual WPF controls against a local, deterministic playlist. No
// media keys, browser, network, registry writes or manual GC during the run.
sealed partial class WindowProbe
{
    void PlayList(int tracks, Action<string> mark)
    {
        static void Set(string name, object value) =>
            typeof(Settings).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, value);
        void Go(string name) => Method("MorphTo").Invoke(window, [Enum.Parse(Field("_view").FieldType, name)]);
        var pages = new List<WeakReference>();
        var verses = new List<WeakReference>();
        int maxRows = 0, scrolls = 0, changes = 0;
        var args = Environment.GetCommandLineArgs();
        var msArg = args.FirstOrDefault(x => x.StartsWith("--song-ms="));
        int songMs = msArg == null ? 0 : int.Parse(msArg.Split('=')[1]);
        var watch = Stopwatch.StartNew();
        Set("_karaokeProgress", true);
        Set("_lyricEffects", true);
        void Style(int n)
        {
            Go("Look");
            RenderFor(285);
            Set("_textEffect", n % 2 == 0 ? LyricFx.Glow : LyricFx.Shimmer);
            Set("_karaokeMd3", n % 2 != 0);
            Set("_lyricChange", (LyricChange)(n % 3));
            Set("_backdrop", (Backdrop)(n % 5));
            Method("RefreshLookPage").Invoke(window, null);
            Method("SyncBackdrop").Invoke(window, null);
            foreach (string tiles in new[] { "LyricFxTiles", "LyricChangeTiles", "BackdropTiles", "EqualizerTiles" })
            {
                Method("ToggleLookTiles").Invoke(window, [window.LookView.FindName(tiles)]);
                RenderFor(245);
                changes++;
            }
            Method("ToggleLookTiles").Invoke(window, [window.EqualizerTiles]);
            RenderFor(260);
            mark("Style-" + n);
            Go("Idle");
            RenderFor(2250);
            mark("Idle-" + n);
        }
        void Song(KaraokeView page, int number)
        {
            var title = $"Плейлист — Трек {number}";
            var duration = TimeSpan.FromSeconds(180);
            var lines = Enumerable.Range(0, 90).Select(i => new LyricsService.Line(
                TimeSpan.FromSeconds(2 * i), (i % 7) switch
                {
                    0 => "Отражение света в окнах",
                    1 => $"Медленно сходит туман над рекой, город сменяет свой цвет {number}",
                    2 => $"Окна и крыши {i} 🎧",
                    3 => $"Прохожие видят утренний свет и спешат по делам {i}",
                    _ => $"Шаги по мостовой {number} / {i}",
                })).ToArray();
            verses.Add(new WeakReference(lines));
            page.Update(title, true, true, duration, TimeSpan.Zero, -1, []);
            RenderFor(24);
            void Show(int index)
            {
                var at = lines[index].Time + TimeSpan.FromMilliseconds(850);
                page.Update(title, true, false, duration, at, index, lines);
                page.UpdateTime(at, duration);
                page.Fill(at);
                if (songMs == 0)
                {
                    // Advance the same spring as the UI. Present a sample of the
                    // frames to WPF in fast mode; the real-time mode uses its clock.
                    for (int step=0; step<50 && page.Step(.024); step++) { }
                    page.UpdateLayout();
                }
            }
            for (int i = 0; i < lines.Length; i++)
            {
                Show(i);
                if (i == 0)
                {
                    RenderFor(48);
                    var rows = page.Rows.Children.OfType<Button>().ToArray();
                    if (rows.Length == 0) throw new Exception("No karaoke rows");
                    pages.Add(new WeakReference(rows[0]));
                    if (number == 0) mark("Open");
                }
                if (i is 12 or 68)
                {
                    page.ScrollBy(i == 12 ? 1450 : -1250);
                    if (songMs == 0) for (int step=0; step<50 && page.Step(.024); step++) { }
                    RenderFor(songMs == 0 ? 25 : 400);
                    page.FollowCurrent();
                    Show(i == 12 ? 80 : 3);
                    RenderFor(songMs == 0 ? 25 : 400);
                    Show(i);
                    scrolls++;
                }
                if (songMs == 0 && i % 15 == 14) RenderFor(18);
                maxRows = Math.Max(maxRows, page.Rows.Children.OfType<Button>().Count());
                if (songMs > 0)
                {
                    var due = (long)number * songMs + (long)songMs*(i+1)/lines.Length;
                    var left = due - watch.ElapsedMilliseconds;
                    if (left > 0) RenderFor((int)left);
                }
            }
        }

        for (int n = 0; n < tracks; n++)
        {
            if (n % 6 == 0) { Go("Karaoke"); RenderFor(435); }
            var page = (KaraokeView)(typeof(MainWindow).GetProperty("KaraokePage", Flags)?.GetValue(window)
                ?? Field("KaraokePage").GetValue(window)!);
            Song(page, n);
            if (n % 6 == 5 || n == tracks-1)
            {
                mark("Song-" + (n+1));
                Style(n/6);
            }
        }
        RenderFor(5000);
        mark("Rest");
        Console.WriteLine($"Playlist tracks={tracks} lines={90*tracks} scrolls={scrolls} previews={changes} maxRows={maxRows} songMs={songMs}");
        // Diagnostic only. Always report the untouched end state above first.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        mark("Diagnostic");
        int heldSongs = verses.Count(r => r.IsAlive), heldRows = pages.Count(r => r.IsAlive);
        Console.WriteLine($"After diagnostic collection heldSongs={heldSongs} heldButtons={heldRows}");
    }
}
