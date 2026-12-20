using DynamicIsland;
using System.Windows;
using System.Windows.Controls;
using System.Reflection;
using System.Windows.Threading;

static class LiveProbe
{
    const BindingFlags Flags = BindingFlags.Instance|BindingFlags.NonPublic;
    internal static int Run(MainWindow w)
    {
        var frame=new DispatcherFrame();
        int result=1;
        w.Show();
        w.Dispatcher.InvokeAsync(async () => {
            try { result=await Inspect(w); }
            catch(Exception e) { Console.WriteLine(e); }
            finally { frame.Continue=false; }
        });
        Dispatcher.PushFrame(frame);
        w.Close();
        return result;
    }

    static async Task<int> Inspect(MainWindow w)
    {
        T Field<T>(string name)=>(T)typeof(MainWindow).GetField(name,Flags)!.GetValue(w)!;
        var media=Field<MediaService>("_media");
        var lyrics=Field<LyricsService>("_lyrics");
        var panel=typeof(MainWindow).GetNestedType("Panel",BindingFlags.NonPublic)!;
        void Open(string name)=>typeof(MainWindow).GetMethod("ShowPanel",Flags)!.Invoke(w,[Enum.Parse(panel,name)]);
        await Task.Delay(2500);
        string previous=media.Title, artist=media.Artist, source=media.Source;
        var before=media.Position;
        int moved=0;
        if(!media.IsPlaying || !media.Seekable || previous.Length==0)return 9;
        try
        {
        if(Environment.GetCommandLineArgs().Contains("--recent"))
        {
            for(int step=0;step<9 && media.Source==source && media.Artist!="PHARAOH";step++)
            {
                string title=media.Title;
                media.Previous();
                await Task.Delay(1300);
                if(media.Title==title) await Task.Delay(1100);
                if(media.Title!=title)moved++;
                else if(step>0)break;
                Console.WriteLine($"Previous {media.Artist} - {media.Title}");
            }
        }
        for(int i=0;i<12;i++)
        {
            await Task.Delay(1000);
            if(i%4==0) Console.WriteLine($"{media.Artist} - {media.Title} playing={media.IsPlaying} pos={media.Position} duration={media.Duration} quality={media.PositionQuality} seek={media.Seekable} lyrics={lyrics.Result.Status} lines={lyrics.Result.Lines.Length}");
            if(media.Seekable && media.Duration.TotalSeconds>0 && lyrics.Result.Status==LyricsStatus.Synced && lyrics.Result.Lines.Length>3)break;
        }
        if(!media.Seekable || lyrics.Result.Status!=LyricsStatus.Synced || lyrics.Result.Lines.Length<4)return 2;
        Open("Player");
        await Task.Delay(600);
        var button=(Button)w.FindName("OpenKaraoke");
        if(!button.IsVisible){ Console.WriteLine("Entry hidden"); return 3; }
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(600);
        var page=w.KaraokePage;
        var track=media.Title;
        var lines=lyrics.Result.Lines;
        if(!page.IsVisible || page.Rows.Children.Count==0) return 4;
        int Current()=> (int)typeof(KaraokeView).GetField("_current",Flags)!.GetValue(page)!;
        var start=media.Position;
        var now=DateTime.UtcNow;
        int target=Enumerable.Range(0,lines.Length-1).Where(n=>page.RowAt(n) != null && Math.Abs((lines[n].Time-start).TotalSeconds)>5 && lines[n].Time.TotalSeconds>5 && (lines[n+1].Time-lines[n].Time).TotalSeconds>3).OrderBy(n=>Math.Abs((lines[n].Time-start).TotalSeconds)).First();
        Console.WriteLine($"LIVE {page.Track.Text} current={Current()} goal={target} time={lines[target].Time}");
        try
        {
            page.RowAt(target)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            int matched=0;
            for(int i=0;i<12;i++)
            {
                await Task.Delay(500);
                var at=(TimeSpan)typeof(MainWindow).GetProperty("LyricTime",Flags)!.GetValue(w)!;
                int expected=LyricTiming.LineAt(lines,at);
                if(Current()==expected)matched++;
                Console.WriteLine($"pos={media.Position.TotalSeconds:F2} {media.PositionQuality} expected={expected} actual={Current()}");
            }
            return matched>=10 && Math.Abs((media.Position-lines[target].Time).TotalSeconds-(media.IsPlaying?6:0))<2 ? 0 : 5;
        }
        finally
        {
            if(media.Title==track && media.Duration.TotalSeconds>0)
                await media.Seek(Math.Clamp((start+(media.IsPlaying?DateTime.UtcNow-now:TimeSpan.Zero))/media.Duration,0,1));
            await Task.Delay(700);
        }
        }
        finally
        {
            if(Environment.GetCommandLineArgs().Contains("--recent"))
            {
                for(int n=0;n<moved && media.Source==source && (media.Title!=previous || media.Artist!=artist);n++)
                {
                    media.Next();
                    await Task.Delay(1500);
                }
                if(media.Title==previous && media.Artist==artist && media.Duration.TotalSeconds>0)
                {
                    await media.Seek(before/media.Duration);
                    await Task.Delay(900);
                    Console.WriteLine($"Restored {media.Title} {before} actual={media.Position}");
                }
            }
        }
    }
}
