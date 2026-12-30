using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DynamicIsland;

sealed partial class WindowProbe
{
    // --karaoke-timing-probe [--max-scale] : actual player and karaoke pages,
    // a synthetic lyric document, no playback session, hooks or remote requests.
    int KaraokeTiming()
    {
        Settings.Glass=false;
        Settings.Lyrics=true;
        var host=PlaylistSurface();
        var viewType=Field("_view").FieldType;
        var media=(MediaService)Field("_media").GetValue(window)!;
        var lyrics=(LyricsService)Field("_lyrics").GetValue(window)!;
        var clock=(PlaybackClock)typeof(MediaService).GetField("_clock",Flags)!.GetValue(media)!;
        var apply=Method("UpdatePlayerLyrics").CreateDelegate<Action<bool>>(window);
        var fillPlayer=Method("FillSungLine").CreateDelegate<Action>(window);
        var applyKaraoke=Method("UpdateKaraoke").CreateDelegate<Action>(window);
        var collapse=(DelayedAction)Field("_collapseTimeout").GetValue(window)!;
        var words=typeof(Lyric).GetField("_words",Flags)!;
        var lineEnd=typeof(KaraokeView).GetField("_lineEnd",Flags)!;
        int n=0;

        static TimeSpan T(double t)=>TimeSpan.FromSeconds(t);
        static LyricsService.Line L(double at,string text)=>new(T(at),text);
        bool Near(double a,double b)=>Math.Abs(a-b)<.00001;
        void Require(bool yes,string detail)
        {
            if(!yes) throw new Exception("Karaoke timing: "+detail);
            n++;
            Console.WriteLine("OK "+detail);
        }
        void Go(string name)
        {
            Method("MorphTo").Invoke(window,[Enum.Parse(viewType,name)]);
            collapse.Cancel();
            RenderFor(450);
            host.UpdateLayout();
        }
        void Advance(int ms) => Field("_lyricAdvanceMs").SetValue(window,ms);
        void At(double lyricTime,int advance=0)
        {
            Advance(advance);
            clock.AnchorPosition(T(lyricTime)-LyricTiming.LookupTime(TimeSpan.Zero,advance));
        }
        void Feed(LyricsService.Line[] lines,double duration=35,double candidateDuration=35)
        {
            media.UpdateTrackMetadata("Fixture","Fixture artist","");
            media.ApplyTimeline(TimeSpan.Zero,T(duration),TimeSpan.Zero,DateTimeOffset.UtcNow);
            var candidate=new LyricsCandidate("fixture",1,"Fixture","Fixture artist","",candidateDuration,lines[^1].Time.TotalSeconds,
                lines,null,false){HasValidSync=true};
            typeof(LyricsService).GetProperty("Result")!.SetValue(lyrics,
                new LyricsResult(media.Snapshot,LyricsStatus.Synced,lines,candidate));
        }
        Lyric PlayerRow(string text)=>window.PlayerLyricLines.Children.OfType<Lyric>().Single(x=>Equals(words.GetValue(x),text));
        KaraokeLyric KaraokeRow(int index)=>(KaraokeLyric)window.KaraokePage.RowAt(index)!.Content;
        double PlayerFill(string text)
        {
            apply(true);
            host.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            host.UpdateLayout();
            apply(true);
            fillPlayer();
            return PlayerRow(text).Progress;
        }
        double KaraokeFill(int index,bool selectCue=true)
        {
            var karaoke=window.KaraokePage;
            if(selectCue) applyKaraoke();
            else karaoke.Fill(LyricTiming.LookupTime(media.Position,(int)Field("_lyricAdvanceMs").GetValue(window)!));
            host.UpdateLayout();
            return KaraokeRow(index).Progress;
        }

        host.Show();
        try
        {
            const string phrase="Снова едем на дело";
            string longPhrase="Этот тёплый северный ветер приносит в город аромат близкого моря";
            const string fast="Быстро";
            const string last="Последняя строка";
            LyricsService.Line[] lines=[L(2,phrase),L(12,longPhrase),L(16.5,fast),L(16.68,"Следом"),L(18,last)];
            Feed(lines);
            At(3.2);
            Go("MediaBig");
            var phraseEnd=LyricTiming.EndFor(lines,0,media.SourceDuration,35)!.Value;
            Require(phraseEnd>T(3.2) && phraseEnd<T(5),"existing phrase estimate is earlier than the 10-second cue interval");
            double playerMid=PlayerFill(phrase);
            Require(Near(playerMid,LyricTiming.Progress(T(3.2),T(2),phraseEnd)),"expanded player already uses the shortened phrase timing");
            Go("Karaoke"); // The same MorphTo entry used after the Karaoke button's media-session guard.
            Require(window.KaraokePage.IsVisible && Near(KaraokeFill(0),playerMid),"open the real Karaoke page mid-phrase and match expanded player fill");

            At(6);
            Require(Near(KaraokeFill(0),1) && (TimeSpan?)lineEnd.GetValue(window.KaraokePage)==phraseEnd,
                "phrase fills completely but its cue stays active through the instrumental gap");
            At(11.9);
            Require(Near(KaraokeFill(0,false),1),"per-frame Fill remains complete almost to the next cue");
            At(12.1);
            Require(KaraokeFill(1)>0 && (TimeSpan?)lineEnd.GetValue(window.KaraokePage)==T(16.5),
                "long sung line retains its normal end rather than using a short cap");
            At(16.59);
            Require(Near(KaraokeFill(2),.5) && (TimeSpan?)lineEnd.GetValue(window.KaraokePage)==T(16.68),
                "180ms neighboring timestamps stay accurate (no former 300ms override)");
            At(1);
            applyKaraoke();
            Require((int)typeof(KaraokeView).GetField("_current",Flags)!.GetValue(window.KaraokePage)! == -1 &&
                lineEnd.GetValue(window.KaraokePage) is null,"seek before the first timestamp clears the active phrase and its deadline");
            At(2.6);
            Require(Near(KaraokeFill(0),LyricTiming.Progress(T(2.6),T(2),phraseEnd)),"backward seek restores the correct partial fill");
            Require(media.TryConfirmSeek(T(3.0),media.BeginSeekRequest()),"seek fixture uses the media-service confirmation path");
            Advance(400);
            Require(Near(KaraokeFill(0),LyricTiming.Progress(T(3.6),T(2),phraseEnd)),"positive sync offset is applied once to playback position");
            Advance(-400);
            Require(Near(KaraokeFill(0),LyricTiming.Progress(T(2.8),T(2),phraseEnd)),"negative offset moves fill back without changing its duration");

            TimeSpan? sought=null;
            window.KaraokePage.Seek+=t=>sought=t;
            window.KaraokePage.RowAt(1)?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(sought==T(12),"clicking a row still seeks to the source cue, not the estimate");
            var wheel=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,-120){RoutedEvent=Mouse.PreviewMouseWheelEvent};
            window.KaraokePage.Scroll.RaiseEvent(wheel);
            RenderFor(150);
            Require(wheel.Handled,"wheel handling preserved");
            window.KaraokePage.FollowCurrent();

            var final=LyricTiming.FinalTextLine(lines,media.SourceDuration,35,LyricTiming.DocumentEnd(lines,media.SourceDuration,35));
            At(19);
            double lastFill=KaraokeFill(4);
            Require(Near(lastFill,LyricTiming.Progress(T(19),T(18),final.End)),"final phrase retains the shared track/outro bound");
            At(29);
            Require(Near(KaraokeFill(4),1),"final phrase does not slowly fill across the instrumental tail");
            At(19);
            Go("MediaBig");
            Require(Near(PlayerFill(last),lastFill),"back from Karaoke preserves the same last-line timing in the expanded player");
            At(14);
            double longPlayer=PlayerFill(longPhrase);
            Go("Karaoke");
            Require(Near(KaraokeFill(1),longPlayer),"reopening mid-song preserves long-line timing parity");

            var single=new[]{L(2,"Единственная строка")};
            Feed(single,7,7);
            At(4);
            Require(Near(KaraokeFill(0),.4) && (TimeSpan?)lineEnd.GetValue(window.KaraokePage)==T(7),"single-line document uses the same bounded track end");
            Go("MediaBig");
            Require(Near(PlayerFill(single[0].Text),.4),"single-line fill also matches the expanded player");
            Go("Karaoke");
            // Explicit null means no usable endpoint, not permission to invent one.
            window.KaraokePage.Update("Fixture",false,false,T(4),0,single,null);
            Require(Near(KaraokeRow(0).Progress,0),"unknown resolved endpoint does not invent a karaoke fill");

            Console.WriteLine($"PASS {n} karaoke timing checks; scale {(Environment.GetCommandLineArgs().Contains("--max-scale") ? 130 : 100)}%");
            return 0;
        }
        finally {window.KaraokePage.ReleaseRows(); media.StopWatching(); host.Close();}
    }
}
