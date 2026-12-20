using DynamicIsland;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

static class KaraokeProbe
{
    internal static void Verify(KaraokeView page)
    {
        static void Require(bool ok, string detail)
        {
            if (!ok) throw new Exception("Karaoke: " + detail);
        }
        string[] phrases = ["", "Короткая фраза", "Песня над городом — длинная строка с переносом между словами",
            "夜の街と朝の光", "🎶", "بداية يوم جديد", new string('W', 79), "Первая\nВторая"];
        var lines = Enumerable.Range(0, 1200).Select(i =>
            new LyricsService.Line(TimeSpan.FromSeconds(i * 2), phrases[i % phrases.Length])).ToArray();
        var duration = TimeSpan.FromSeconds(lines.Length * 2);
        int peak = 0;
        TimeSpan? sought = null;
        void Record(TimeSpan at) => sought = at;
        page.Seek += Record;
        void Layout()
        {
            if (!page.IsVisible)
            {
                page.Measure(new Size(page.Width, page.Height));
                page.Arrange(new Rect(0, 0, page.Width, page.Height));
            }
            page.UpdateLayout();
            int rows = page.Rows.Children.OfType<Button>().Count();
            Require(rows is > 0 and < 32, $"realized {rows} rows");
            peak = Math.Max(peak, rows);
            foreach (Button button in page.Rows.Children.OfType<Button>())
            {
                var label = (KaraokeLyric)button.Content;
                Require(label.ActualHeight > 0 && label.ActualHeight <= button.ActualHeight + .1,
                    $"clipped lyric {label.ActualHeight} in {button.ActualHeight}");
            }
        }
        void Settle()
        {
            for (int i = 0; i < 180 && page.Step(.016); i++) { }
            Layout();
        }
        try
        {
            LyricsService.Line[] outro = [new(TimeSpan.Zero, "Начало"),
                new(TimeSpan.FromSeconds(2),"Вторая"), new(TimeSpan.FromSeconds(8),"Конец")];
            page.Update("Outro",true,false,TimeSpan.FromMinutes(3),TimeSpan.FromSeconds(10),2,outro);
            Layout();
            var last = (KaraokeLyric)page.RowAt(2)!.Content;
            Require(Math.Abs(last.Progress - .5) < .001, "last line uses average of two and six seconds");
            page.Fill(TimeSpan.FromSeconds(12));
            Require(last.Progress == 1, "long instrumental outro");
            page.Fill(TimeSpan.FromSeconds(9));
            Require(Math.Abs(last.Progress - .25) < .001, "backward seek in final line");
            page.Update("Outro",true,false,TimeSpan.FromSeconds(10),TimeSpan.FromSeconds(9),2,outro);
            Require(Math.Abs(last.Progress - .5) < .001, "last line capped by track");
            Console.WriteLine("OK final karaoke line, instrumental outro and seek");
            foreach (int i in new[] { 0, 1, 2, 600, 603, 604, 605, 1199, 8, 23, 24, 595 })
            {
                var at = lines[i].Time + TimeSpan.FromSeconds(.8);
                page.Update("Test", true, false, duration, at, i, lines);
                page.UpdateTime(at, duration);
                Layout();
                page.FollowCurrent(true);
                Settle();
                var row = page.RowAt(i)!;
                Require(row != null && (TimeSpan)row.Tag == lines[i].Time, $"missed line {i}");
                var lyric = (KaraokeLyric)row!.Content;
                Require(Math.Abs(lyric.Progress - .4) < .001, $"fill {i} was {lyric.Progress}");
                double top = VisualTreeHelper.GetOffset(row).Y + page.ScrollMove.Y;
                Require(top < page.Scroll.ActualHeight && top + row.ActualHeight > 0, $"line {i} out of view at {top}");
            }
            page.ScrollBy(1e6);
            Settle();
            Require(page.RowAt(595) == null && page.RowAt(1199) != null, "last page");
            page.RowAt(1199)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(sought == lines[^1].Time, "seek after recycling");
            page.ScrollBy(-1e6);
            Settle();
            Require(page.RowAt(0) != null && page.RowAt(1199) == null, "first page");
            page.Fill(lines[595].Time + TimeSpan.FromSeconds(1.6));
            page.FollowCurrent();
            Settle();
            Require(Math.Abs(((KaraokeLyric)page.RowAt(595)!.Content).Progress - .8) < .001, "follow restores fill");
            page.Update("Test", false, false, duration, lines[595].Time, 595, lines);
            page.FollowCurrent();
            Settle();
            sought = null;
            page.RowAt(595)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(sought == null, "non-seekable row");
            Console.WriteLine($"OK karaoke 1200 lines, {peak} buttons, DPI {VisualTreeHelper.GetDpi(page).DpiScaleY}, seek, scroll and return");
        }
        finally
        {
            page.Seek -= Record;
            page.ReleaseRows();
        }
    }
}
