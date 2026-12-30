using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland;

sealed partial class WindowProbe
{
    // --icon-packs-probe --player-lyric-input-probe [--max-scale]
    int PlayerLyricInput()
    {
        Settings.Glass = false;
        Settings.UnsyncedLyrics = true;
        Settings.Mode = IslandMode.Normal;
        typeof(Settings).GetField("_lyrics", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, true);
        var media = (MediaService)Field("_media").GetValue(window)!;
        var lyrics = (LyricsService)Field("_lyrics").GetValue(window)!;
        var clock = (PlaybackClock)typeof(MediaService).GetField("_clock", Flags)!.GetValue(media)!;
        var apply = Method("UpdatePlayerLyrics").CreateDelegate<Action<bool>>(window);
        var result = typeof(LyricsService).GetProperty("Result")!;
        var stored = new Dictionary<string, int>();
        Field("_lyricOffsets").SetValue(window, new LyricsOffsetStore(
            key => stored.TryGetValue(key, out int ms) ? ms : null,
            (key, ms) => { if (ms.HasValue) stored[key] = ms.Value; else stored.Remove(key); }));
        Field("_view").SetValue(window, Enum.Parse(Field("_view").FieldType, "MediaBig"));

        void Set(string name, object value) => typeof(MediaService).GetField(name, Flags)!.SetValue(media, value);
        var duration = TimeSpan.FromSeconds(110);
        Set("_title", "Улицы после дождя"); Set("_artist", "Тестовый исполнитель"); Set("_duration", duration);
        Set("_sourceDuration", new TrackDuration(duration, DurationOrigin.MediaSession));
        Set("_positionQuality", PositionQuality.MediaSession);

        var player = window.MediaBigView;
        if (player.Parent is Panel panel) panel.Children.Remove(player);
        else if (player.Parent is ContentControl content) content.Content = null;
        else if (player.Parent is Decorator decorator) decorator.Child = null;
        double scale = Environment.GetCommandLineArgs().Contains("--max-scale") ? 1.30 : 1;
        double width = player.Width;
        const double height = 294;
        player.Height = height; player.Visibility = Visibility.Visible; player.Opacity = 1; player.RenderTransform = Transform.Identity;
        window.TitleBig.Text = media.Title; window.ArtistBig.Text = media.Artist;
        window.PosText.Text = "0:06"; window.RemText.Text = "1:44";
        var board = new Border
        {
            Child = player, Width = width, Height = height, CornerRadius = new CornerRadius(32),
            Background = new SolidColorBrush(Color.FromRgb(22,22,25)), LayoutTransform = new ScaleTransform(scale,scale),
        };
        var host = new Window
        {
            Resources = window.Resources, Content = board, Width = width * scale, Height = height * scale,
            Left = SystemParameters.VirtualScreenLeft - 5000, Top = SystemParameters.VirtualScreenTop - 5000,
            WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false, AllowsTransparency = true,
            Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, FontFamily = window.FontFamily, Foreground = Brushes.White,
        };
        int checks = 0;
        void Require(bool ok, string detail)
        {
            if (!ok) throw new Exception("Player lyrics input: " + detail);
            Console.WriteLine("OK " + detail);
            checks++;
        }
        void Feed(LyricsResult next)
        {
            result.SetValue(lyrics,next);
            clock.AnchorPosition(TimeSpan.FromSeconds(6.6));
            apply(true);
            host.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            window.PlayerLyricBox.BeginAnimation(UIElement.OpacityProperty,null);
            window.PlayerLyricBox.Opacity=1;
            RenderFor(130); host.UpdateLayout();
        }
        static void SetHovered(UIElement element, bool enter) => element.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount)
        {
            RoutedEvent = enter ? UIElement.MouseEnterEvent : UIElement.MouseLeaveEvent,
        });
        void Hover(bool enter) => SetHovered(window.PlayerLyricBox, enter);
        void OffsetHover(bool enter) => SetHovered(window.PlayerLyricSyncHotspot, enter);
        static bool Wheel(UIElement element, int delta)
        {
            var e = new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta)
                { RoutedEvent = UIElement.PreviewMouseWheelEvent };
            element.RaiseEvent(e);
            return e.Handled;
        }
        void Shot(string stem)
        {
            string? output = Environment.GetEnvironmentVariable("DYNAMICISLAND_PLAYER_LYRIC_INPUT_QA");
            if (string.IsNullOrEmpty(output)) return;
            int w = (int)Math.Ceiling(width * scale), h = (int)Math.Ceiling(height * scale);
            var bmp = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            var art = new DrawingVisual();
            using (var dc = art.RenderOpen())
                dc.DrawRectangle(new VisualBrush(board){Stretch=Stretch.Fill},null,new Rect(0,0,w,h));
            bmp.Render(art);
            Directory.CreateDirectory(output);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
            using var stream = File.Create(Path.Combine(output,$"player-lyrics-{stem}-{scale*100:F0}.png"));
            png.Save(stream);
        }
        int Advance() => (int)Field("_lyricAdvanceMs").GetValue(window)!;
        int Current() => (int)Field("_playerIndex").GetValue(window)!;
        int Reading() => (int)Field("_playerReadingIndex").GetValue(window)!;

        try
        {
            host.Show(); RenderFor(110);
            string[] phrases = ["Всё стихает перед ночью","В окнах горит тёплый свет","Город слушает дождь",
                "Шаги растворяются вдали","Тихо становится дома","Первый луч у порога"];
            var lines = Enumerable.Range(0,30).Select(i => new LyricsService.Line(
                TimeSpan.FromSeconds(3*i), phrases[i%phrases.Length])).ToArray();
            var doc = new LyricsCandidate("DemoSource",17,media.Title,media.Artist,"",110,17,lines,null,false){HasValidSync=true};
            Feed(new(media.Snapshot,LyricsStatus.Synced,lines,doc));

            var gutter = window.PlayerLyricsGutter;
            var caption = window.PlayerLyricAdvanceLabel;
            var capsule = window.PlayerLyricSyncBox;
            var reset = PackDescendants<Button>(capsule).Single(x => AutomationProperties.GetName(x) == "Сбросить сдвиг текста");
            Require(window.PlayerLyricSyncHotspot.IsVisible && Advance() == 0 && Current() == 2, "real main player starts synced at zero offset");
            Require(!gutter.IsHitTestVisible && gutter.Opacity == 0, "idle gutter is not visible or clickable");
            Shot("idle");
            OffsetHover(true); RenderFor(220);
            Require(capsule.Opacity > .99 && capsule.IsHitTestVisible && !gutter.IsHitTestVisible && gutter.Opacity == 0,
                "hovering the offset capsule never reveals the scrollbar");

            Require(Wheel(reset,120) && Advance() == 100 && caption.Text.StartsWith("+") && caption.RollDown == false,
                "wheel through the capsule increases the signed offset with an upward roll");
            if (SystemParameters.ClientAreaAnimation)
            {
                bool RollingDigit(bool down) => ((StackPanel)caption.Content).Children.OfType<Grid>()
                    .Select(x => x.Children.OfType<TextBlock>().Last())
                    .Any(x => x.Effect is BlurEffect && x.RenderTransform is TranslateTransform y && (down ? y.Y < 0 : y.Y > 0));
                RenderFor(42);
                Require(RollingDigit(false), "upward incoming digit actually moves with blur");
                Require(Wheel(reset,-240) && Advance() == -100 && caption.RollDown == true, "negative wheel reverses roll through zero");
                RenderFor(42);
                Require(RollingDigit(true), "downward incoming digit actually moves with blur");
            }
            else Require(Wheel(reset,-240) && Advance() == -100 && caption.RollDown == true, "negative wheel reverses the signed value");
            Require(Wheel(reset,60) && Advance() == -100 && Wheel(reset,60) && Advance() == 0,
                "partial wheel deltas form exactly one notch");
            Require(Wheel(reset,120*60) && Advance() == 5000 && !window.PlayerLyricEarlier.IsEnabled &&
                Wheel(reset,120) && Advance() == 5000,"wheel clamps at +5 seconds without falling through");
            Require(Wheel(reset,-120*120) && Advance() == -5000 && !window.PlayerLyricLater.IsEnabled,
                "wheel clamps at −5 seconds");
            Require(stored.Values.Single() == -5000,"wheel uses the existing per-song store");
            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,reset));
            Require(Advance() == 0 && stored.Count == 0,"existing reset click clears the offset");
            Settings.Mode=IslandMode.Economy; RenderFor(450);
            Wheel(reset,120);
            Require(Advance() == 100 && ((StackPanel)caption.Content).Children.OfType<Grid>()
                .All(cell => cell.Children.OfType<TextBlock>().All(glyph => glyph.Effect is null)),
                "Economy updates the caption without rolling or blur");
            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,reset));
            Settings.Mode=IslandMode.Normal;

            OffsetHover(false); Hover(true); RenderFor(240);
            Require(!gutter.IsHitTestVisible && gutter.Opacity == 0 && !capsule.IsHitTestVisible,
                "standalone lyrics hover leaves both scrollbar and offset hidden");
            clock.AnchorPosition(TimeSpan.FromSeconds(9.7)); apply(false); RenderFor(160);
            Require(Current() == 3 && Reading() == 3 && !gutter.IsHitTestVisible && gutter.Opacity == 0,
                "automatic lyric progression never reveals the scrollbar");
            clock.AnchorPosition(TimeSpan.FromSeconds(6.6)); apply(false);
            int active = Current(), initial = Reading();
            Require(Wheel(window.OpenKaraoke,-360) && Reading() == initial + 3 && Current() == active && Advance() == 0,
                "wheel over timed lyrics moves the reading viewport without seeking or changing offset");
            RenderFor(180);
            Require(gutter.IsHitTestVisible && gutter.Opacity > .99 && window.PlayerLyricsThumb.Height < gutter.Height &&
                !capsule.IsHitTestVisible && capsule.Opacity < .01,
                "a scrolling viewport reveals only its track and proportional thumb");
            Shot("scrolled");
            var move = Method("MovePlayerLyricsThumb").CreateDelegate<Action<double>>(window);
            move(gutter.Height+4);
            Require(Reading() == lines.Length - 1 && Current() == active,
                "timed scrollbar can browse straight to the last row without touching playback");
            move(-4);
            Require(Reading() == 0 && Current() == active, "timed scrollbar can browse to the first row");
            Wheel(window.OpenKaraoke,-480); RenderFor(220);
            Require(gutter.CaptureMouse(), "a revealed scrollbar can hold native capture");
            RenderFor(1380);
            Require(gutter.IsMouseCaptured && gutter.IsHitTestVisible && gutter.Opacity > .99,
                "an active thumb drag holds the scrollbar past its idle deadline");
            // Native capture changes the WPF hover owner; keep the synthetic
            // pointer inside lyrics before release on this offscreen HWND.
            Hover(true);
            gutter.ReleaseMouseCapture(); RenderFor(350);
            Require(!gutter.IsHitTestVisible && gutter.Opacity < .01,
                "end of capture after the idle deadline hides the scrollbar");
            Wheel(window.OpenKaraoke,-120); RenderFor(680);
            Wheel(window.OpenKaraoke,-120); RenderFor(680);
            Require(gutter.IsHitTestVisible && gutter.Opacity > .99, "a follow-up wheel step refreshes the reveal deadline");
            RenderFor(640);
            Require(!gutter.IsHitTestVisible && gutter.Opacity < .01 && Reading() != active,
                "scrollbar auto-hides while the pointer is still considered inside lyrics");
            Hover(false); RenderFor(350);
            Require(Reading() == active && !gutter.IsHitTestVisible && gutter.Opacity < .01,
                "leaving the lyrics resumes auto-follow and removes the hit target");

            var plain = doc with { HasValidSync=false, PlainLyrics=string.Join("\n",Enumerable.Repeat(phrases,5).SelectMany(x=>x)) };
            Feed(new(media.Snapshot,LyricsStatus.Plain,[],plain));
            Hover(true); RenderFor(240);
            Require(!window.PlayerLyricSyncHotspot.IsVisible && window.PlayerPlainScroll.ScrollableHeight > 0 &&
                !gutter.IsHitTestVisible && gutter.Opacity < .01, "plain lyrics also keep the scrollbar hidden on hover");
            window.PlayerPlainScroll.ScrollToVerticalOffset(15); RenderFor(170);
            Require(window.PlayerPlainScroll.VerticalOffset > 0 && !gutter.IsHitTestVisible,
                "programmatic plain movement does not reveal the scrollbar");
            Require(Wheel(window.PlayerPlainScroll,-120), "plain text still consumes its wheel");
            RenderFor(175);
            Require(gutter.IsHitTestVisible && gutter.Opacity > .99 && window.PlayerPlainScroll.VerticalOffset > 0 &&
                window.PlayerLyricsThumbShift.Y > 0 && Advance()==0, "plain scrolling reveals and updates only the thumb");
            move(gutter.Height+4); RenderFor(110);
            Require(Math.Abs(window.PlayerPlainScroll.VerticalOffset-window.PlayerPlainScroll.ScrollableHeight) < 1,
                "plain scrollbar positions the underlying real ScrollViewer");
            Hover(false); RenderFor(320);
            Require(!gutter.IsHitTestVisible && window.PlayerPlainScroll.VerticalOffset > 0,
                "hiding the plain gutter does not reset a reading position");
            Feed(new(media.Snapshot,LyricsStatus.Plain,[],plain with { PlainLyrics="Одна строка" }));
            Hover(true); RenderFor(250);
            Require(Wheel(window.PlayerPlainScroll,-120) && window.PlayerPlainScroll.ScrollableHeight == 0 &&
                !gutter.IsHitTestVisible && gutter.Opacity == 0,
                "short plain lyrics never show an inactive scrollbar");
            Require(Field("_karaokePage").GetValue(window) is null, "all interactions leave karaoke untouched and unloaded");
            Console.WriteLine($"PASS {checks} main player offset/gutter checks at {scale:P0}");
            return 0;
        }
        finally { host.Close(); }
    }
}
