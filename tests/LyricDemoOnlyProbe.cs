using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DynamicIsland;

sealed partial class WindowProbe
{
    // --icon-packs-probe --lyric-demo-only-probe [--max-scale]
    int LyricDemoOnly()
    {
        Settings.Glass = false;
        Settings.Lyrics = false;
        var host = PlaylistSurface();
        var collapse = (DelayedAction)Field("_collapseTimeout").GetValue(window)!;
        var media = (MediaService)Field("_media").GetValue(window)!;
        var lyrics = (LyricsService)Field("_lyrics").GetValue(window)!;
        var clock = (PlaybackClock)typeof(MediaService).GetField("_clock", Flags)!.GetValue(media)!;
        var duration = TimeSpan.FromSeconds(40);
        typeof(MediaService).GetField("_title", Flags)!.SetValue(media, "Тестовый трек");
        typeof(MediaService).GetField("_duration", Flags)!.SetValue(media, duration);
        typeof(MediaService).GetField("_sourceDuration", Flags)!.SetValue(media, new TrackDuration(duration, DurationOrigin.MediaSession));
        clock.AnchorPosition(TimeSpan.FromSeconds(1));
        var track = media.Snapshot;
        LyricsService.Line[] fixture = [new(TimeSpan.Zero, "Фраза настоящего трека"), new(TimeSpan.FromSeconds(12), "Следующая фраза трека")];
        var candidate = new LyricsCandidate("Demo", 1, track.Title, track.Artist, "", 40, 35, fixture, "Обычные слова трека", false) { HasValidSync = true };
        var result = typeof(LyricsService).GetProperty("Result")!;
        var advance = Method("AdvancePreviews").CreateDelegate<Func<double, bool>>(window);
        var samples = new[] { "Тише город", "Ближе звёзды", "Слышишь ритм" };
        int checks = 0;
        void Require(bool good, string description)
        {
            if (!good) throw new Exception("Lyrics demo: " + description);
            checks++;
        }
        static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
        host.Show();
        try
        {
            Method("MorphTo").Invoke(window,[Enum.Parse(Field("_view").FieldType, "Menu")]);
            collapse.Cancel(); RenderFor(530);
            var menu = PackDescendants<Button>(window.MenuView).Single(b => PackDescendants<TextBlock>(b).Any(x => x.Text == "Оформление"));
            Click(menu); collapse.Cancel(); RenderFor(490);
            foreach (var (header, strip) in new[] { ("Смена строки", window.LyricChangeStrip), ("Эффекты текста", window.LyricFxStrip) })
            {
                result.SetValue(lyrics, new LyricsResult(track, LyricsStatus.Synced, fixture, candidate));
                Require(((LyricsResult)Method("CurrentLyricsResult").Invoke(window,null)!).Status == LyricsStatus.Synced, "fixture is the actual current track");
                var row = PackDescendants<Button>(window.LookView).Single(b => PackDescendants<TextBlock>(b).Any(x => x.Text == header));
                Click(row); collapse.Cancel(); RenderFor(470);
                ((FrameLoop)Field("_previewLoop").GetValue(window)!).Stop();
                foreach (var state in new[] { new LyricsResult(track,LyricsStatus.Synced,fixture,candidate),
                    new LyricsResult(track,LyricsStatus.Plain,fixture,candidate),
                    new LyricsResult(track,LyricsStatus.Plain,[],candidate),
                    LyricsResult.Empty })
                {
                    result.SetValue(lyrics,state);
                    for (int i=0;i<samples.Length;i++)
                    {
                        Field("_previewTime").SetValue(window, i*2.6+.5);
                        Require(advance(.28), "visible preview advances");
                        var shown = strip.Children.OfType<RadioButton>().Select(t => ((TextEffectPreview)t.Content).Children.OfType<CompactLyric>().Single(b => b.IsEntered).Text);
                        Require(shown.All(s=>s==samples[i]), $"{header}: demo phrase {i} for {state.Status}, never current song");
                    }
                }
            }
            Console.WriteLine($"PASS {checks} fixed lyrics demo assertions");
            return 0;
        }
        finally
        {
            (Field("_previewLoop").GetValue(window) as FrameLoop)?.Stop();
            host.Close();
        }
    }
}