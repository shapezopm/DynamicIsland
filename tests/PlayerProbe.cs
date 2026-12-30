using DynamicIsland;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

sealed partial class WindowProbe
{
    // Feed the same immutable snapshots into both application binaries. Keep
    // service startup disabled and the machine's playback clock untouched.
    void CheckPlayer(Action<string> mark)
    {
        var media = (MediaService)Field("_media").GetValue(window)!;
        var lyrics = (LyricsService)Field("_lyrics").GetValue(window)!;
        var clock = (PlaybackClock)typeof(MediaService).GetField("_clock", Flags)!.GetValue(media)!;
        void Set(string name, object value) => typeof(MediaService).GetField(name, Flags)!.SetValue(media, value);
        var result = typeof(LyricsService).GetProperty("Result")!;
        var update = Method("UpdatePlayerLyrics").CreateDelegate<Action<bool>>(window);
        var page = window.PlayerTimedViewport;
        int maxRows = 0;
        int pixelHeight = (int)Math.Ceiling(page.Height);
        var pixels = new byte[340 * pixelHeight * 4];
        using var checksum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bitmap = new RenderTargetBitmap(340, pixelHeight, 96, 96, PixelFormats.Pbgra32);
        var trackSizes = new[] { 1, 3, 15, 97, 180, 1200, 94, 10 };
        var times = new List<double>();
        var getWords = typeof(Lyric).GetField("_words", Flags)!;
        foreach (var name in new[] { "_lyrics", "_lyricEffects" })
            typeof(Settings).GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, true);
        typeof(Settings).GetField("_textEffect", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, LyricFx.Off);
        Set("_artist", "Demo");
        Set("_positionQuality", PositionQuality.MediaSession);

        void Go(string name) => Method("MorphTo").Invoke(window, [Enum.Parse(Field("_view").FieldType, name)]);
        void Flush()
        {
            window.Dispatcher.Invoke(() => {}, DispatcherPriority.ApplicationIdle);
            page.UpdateLayout();
            maxRows = Math.Max(maxRows, window.PlayerLyricLines.Children.Count);
        }
        Go("MediaBig");
        RenderFor(710);
        mark("Player-start");
        foreach (int count in trackSizes)
        {
            Set("_title", $"Track {count}");
            var duration = TimeSpan.FromSeconds(2 * count + 1);
            Set("_duration", duration);
            Set("_sourceDuration", new TrackDuration(duration, DurationOrigin.MediaSession));
            var lines = Enumerable.Range(0,count).Select(i => new LyricsService.Line(
                TimeSpan.FromSeconds(i*2), i % 3 == 0 ? $"Вдоль реки {i} идёт человек, свет фонарей отражается в окнах города" : $"Окна {i} / {count}")).ToArray();
            var candidate = new LyricsCandidate("Demo", count, media.Title, media.Artist, "", duration.TotalSeconds, 2 * count, lines, null, false) { HasValidSync = true };
            result.SetValue(lyrics, new LyricsResult(media.Snapshot, LyricsStatus.Synced, lines, candidate));
            clock.AnchorPosition(lines[count/2].Time + TimeSpan.FromMilliseconds(500));
            long start = Stopwatch.GetTimestamp();
            long before = GC.GetTotalAllocatedBytes(true);
            update(true);
            Flush();
            double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Console.WriteLine($"Track={count} rows={window.PlayerLyricLines.Children.Count} setup={elapsed:F1} bytes={GC.GetTotalAllocatedBytes(true)-before}");
            RenderFor(45);
            foreach (int at in new[] { 0, 1, 2, count/2, count-2, count-1, 3, count/3, 0 }.Where(i=>i >= 0 && i < count))
            {
                clock.AnchorPosition(lines[at].Time + TimeSpan.FromMilliseconds(500));
                update(true);
                Flush();
                var rows = window.PlayerLyricLines.Children.OfType<Lyric>();
                var current = rows.SingleOrDefault(v => v.Opacity > .99);
                if (current == null || !Equals(getWords.GetValue(current), lines[at].Text)) throw new Exception($"Wrong row {at} of {count}");
                double middle = current.TranslatePoint(new Point(0,current.ActualHeight/2), page).Y;
                if (middle < current.ActualHeight/2 || middle > page.Height/2 + 1) throw new Exception($"Wrong reading anchor {middle} at {at}/{count}");
                if (at + 1 < count)
                {
                    var next = rows.Single(v => Equals(getWords.GetValue(v), lines[at+1].Text));
                    double nextTop=next.TranslatePoint(new Point(),page).Y;
                    if(nextTop+16>page.Height-2)
                        throw new Exception($"No readable upcoming baseline {nextTop} at {at}/{count}");
                }
                if (current.Progress < .01 || current.Progress > 1) throw new Exception($"Wrong progress {current.Progress}");
                bitmap.Clear();
                bitmap.Render(page);
                if (Environment.GetCommandLineArgs().Contains("--frames") && at < 2)
                {
                    var encoder=new PngBitmapEncoder();
                    var root=(FrameworkElement)window.Content;
                    var full=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
                    full.Render(root);
                    var pos=page.TranslatePoint(new Point(),root);
                    var crop=new CroppedBitmap(full,new Int32Rect((int)pos.X-10,(int)pos.Y-20,360,pixelHeight+20));
                    encoder.Frames.Add(BitmapFrame.Create(crop));
                    using var file=System.IO.File.Create(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"IslandFrame-lyric"+at+".png"));
                    encoder.Save(file);
                }
                bitmap.CopyPixels(pixels, 340 * 4, 0);
                if (!pixels.Any(b => b != 0)) throw new Exception("No pixels");
                checksum.AppendData(pixels);
            }
            if (count < 90) continue;
            for (int i=0; i<Math.Min(count,180);i++)
            {
                clock.AnchorPosition(lines[i].Time + TimeSpan.FromMilliseconds(800));
                long tick = Stopwatch.GetTimestamp();
                update(false);
                page.UpdateLayout();
                times.Add(Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
                if (i%24 == 0) RenderFor(20);
            }
            foreach (int i in new[] {count-1, 4, count/2, 0, count-2})
            {
                clock.AnchorPosition(lines[i].Time + TimeSpan.FromMilliseconds(400));
                update(false);
                RenderFor(30);
            }
            mark("Seek-" + count);
        }
        Console.WriteLine($"Player maxRows={maxRows} p95={times.OrderBy(t=>t).ElementAt((int)(.95*times.Count)):F2} pixels={Convert.ToHexString(checksum.GetHashAndReset())}");
        Go("Idle");
        RenderFor(2250);
        mark("Player-closed");
        if (window.PlayerLyricLines.Children.Count > 0) throw new Exception("Held player lines after close");
    }
}
