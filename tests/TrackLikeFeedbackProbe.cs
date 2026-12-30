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
        var args=Environment.GetCommandLineArgs();
        if(args.Contains("--rustify-transport-window") || args.Contains("--serve-rustify-mock")) return RustifyLikeWindowProbe.Run(args);
        var track = new TrackSnapshot("check track", "artist", "", "test", 1, 1, TrackDuration.Unknown, PositionQuality.Unknown);
        var next = track with { TrackGeneration = 2 };
        var heart = new TrackLikeFeedback();
        heart.Reset(track);
        heart.Observe(track, false);
        Check(heart.Confirmed == false && heart.Failure is null, "initial confirmed unliked");

        Check(heart.Complete(track, true, true) == TrackLikeCompletion.Confirmed
            && heart.Confirmed == true && heart.Failure is null, "matching like confirms");
        Check(heart.Complete(track, false, null) == TrackLikeCompletion.Unconfirmed
            && heart.Confirmed == true && heart.Failure == IslandLocale.T("media.unlikeUnconfirmed", "Снятие лайка не подтверждено"), "missing unlike reply keeps filled heart");
        heart.Observe(track, null);
        Check(heart.Confirmed == true && heart.Failure is not null, "unknown poll preserves last confirmed and failure");
        Check(heart.Complete(track, false, true) == TrackLikeCompletion.Unconfirmed
            && heart.Confirmed == true, "opposite reply cannot confirm unlike");
        heart.Begin(track);
        Check(heart.Confirmed == true && heart.Failure is null, "manual retry clears notice, not heart");
        Check(heart.Complete(track, false, false) == TrackLikeCompletion.Confirmed
            && heart.Confirmed == false, "matching removal confirms");
        Check(heart.Complete(track, true, false) == TrackLikeCompletion.Unconfirmed
            && heart.Confirmed == false && heart.Failure == IslandLocale.T("media.likeUnconfirmed", "Лайк не подтверждён"), "opposite reply cannot confirm like");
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
        RustifyTransport();
        RustifyGlyphs();
        return 0;
    }

    static void RustifyTransport()
    {
        static int? Find(string[] rows, string title="тетива", string artist="OG Buda, MAYOT, LOVV66") =>
            SourceApp.MatchRustifyTransport(rows,title,artist);
        string[] exact = ["now playing","тетива","og buda","mayot","lovv66","like","play","shuffle","previous","next","lyrics","now playing"];
        Check(Find(exact)==5,"Rustify matches the live three-artist footer even with Lyrics open");
        Check(Find(exact,"Other")==null && Find(exact,artist:"OG Buda")==null && Find(exact,artist:"LOVV66, MAYOT, OG Buda")==null,
            "wrong song, missing collaborator and swapped credits cannot match");
        Check(Find(exact,artist:"OG Buda & MAYOT & LOVV66")==5,"equivalent ordered SMTC credit separator");
        string[] grouped=["now playing","тетива","og buda, mayot, lovv66","pause","previous","next","unlike"];
        Check(Find(grouped)==6,"compact transport with action placed after navigation");
        Check(Find([..grouped,"add to liked songs"])==-1,"two distinct heart actions are ambiguous; artwork still matches");
        Check(Find(grouped[..^1])==-1,"correct transport without heart supports artwork alone");
        Check(Find(grouped[1..])==null && Find(["liked songs","тетива","og buda, mayot, lovv66","like","play","previous","next"])==null,
            "library track and unrelated transport have no artwork anchor");
        Check(Find([..grouped,"next"])==null,"mixed transports rejected");
        Check(Find(["now playing","like","next","like","pause","previous","next"],"like","next")==3,
            "track title or artist may literally be named Like or Next");
        Check(!SourceApp.CanActOnDesktopLike("Rustify",null) && SourceApp.CanActOnDesktopLike("Rustify",false)
            && SourceApp.CanActOnDesktopLike("Rustify",true) && SourceApp.CanActOnDesktopLike("Spotify",null),
            "unknown Rustify is read-only, known states remain actionable, Spotify unaffected");
        Check(SourceApp.SameRustifyObservation([10,1],[10,1],"like","like")
            && !SourceApp.SameRustifyObservation([10,1],[10,1],"unlike","like")
            && !SourceApp.SameRustifyObservation([10,1],[10,2],"like","like"),
            "reused runtime ID with new action or replaced player is not the previous observation");
    }

    static void RustifyGlyphs()
    {
        static System.Windows.Media.Imaging.BitmapSource Fixture(int n, int mode)
        {
            var bytes = new byte[n*n*4];
            for(int y=0;y<n;y++) for(int x=0;x<n;x++)
            {
                double xx=(x+.5)/n, yy=(y+.5)/n;
                bool body=yy>=.32 && yy<.56 && Math.Abs(xx-.5)<.2;
                bool point=yy>=.56 && yy<=.70 && Math.Abs(xx-.5)<(.71-yy)*1.3;
                bool glyph=body||point;
                (byte r,byte g,byte b)= mode==4 ? ((byte)255,(byte)131,(byte)172)
                    : mode==2 || !glyph ? ((byte)43,(byte)40,(byte)48)
                    : mode==3 ? ((byte)0,(byte)241,(byte)195)
                    : mode==0 || mode==5 && xx>.5 ? ((byte)185,(byte)183,(byte)203)
                    : ((byte)255,(byte)131,(byte)172);
                int i=(y*n+x)*4; bytes[i]=b; bytes[i+1]=g; bytes[i+2]=r;
            }
            return System.Windows.Media.Imaging.BitmapSource.Create(n,n,96,96,System.Windows.Media.PixelFormats.Bgr32,null,bytes,n*4);
        }
        foreach(int n in new[]{30,47,61,93})
        {
            Check(SourceApp.ClassifyRustifyHeart(Fixture(n,0))==false, $"Rustify positively identifies neutral heart at {n}px");
            Check(SourceApp.ClassifyRustifyHeart(Fixture(n,1))==true, $"Rustify positively identifies pink heart at {n}px");
            foreach(int m in new[]{2,3,4,5})
                Check(SourceApp.ClassifyRustifyHeart(Fixture(n,m)) is null,$"Rustify rejects blank, unknown, background or mixed state {m}/{n}");
        }
        var window=(IntPtr)37;
        SourceApp.DesktopLike? previous=null;
        SourceApp.DesktopLike Sample(int node, bool? liked, string service="Rustify") => new(service,window,[4,node],liked);
        bool Confirm(SourceApp.DesktopLike? state,bool desired=true)=> SourceApp.ConfirmRustifyTransition(ref previous,state,window,desired);
        Check(!Confirm(Sample(1,false)) && !Confirm(Sample(1,null)) && !Confirm(Sample(1,true)),
            "delayed state cannot confirm on its first matching frame");
        Check(!Confirm(null) && !Confirm(Sample(1,true)), "missing frame resets consecutive evidence");
        Check(!Confirm(Sample(7,true)) && Confirm(Sample(7,true)), "recreated like button needs two observations of its new identity");
        previous=null;
        Check(!Confirm(Sample(7,false),false) && Confirm(Sample(7,false),false), "stable removal confirmation");
        Check(!Confirm(Sample(8,true) with { Window=(IntPtr)38 }) && !Confirm(Sample(8,true,"Other")), "reject other player/window");
        var args=Environment.GetCommandLineArgs(); int at=Array.IndexOf(args,"--rustify-fixtures");
        int live=Array.IndexOf(args,"--rustify-read-only");
        if(live>=0)
        {
            var track=new TrackSnapshot(args[live+1],args[live+2],"","Rustify.exe",1,1,default,default);
            var observed=SourceApp.ReadDesktopLike(track,CancellationToken.None);
            Console.WriteLine($"Read-only Rustify: matched={observed!=null}, liked={observed?.Liked?.ToString()??"unknown"}");
        }
        if(at>=0)
        {
            foreach(var (suffix,expected) in new[]{("before",true),("after",false),("restored",true)})
            {
                using var f=System.IO.File.OpenRead(System.IO.Path.Combine(args[at+1],"heart-"+suffix+".png"));
                var dec=new System.Windows.Media.Imaging.PngBitmapDecoder(f,System.Windows.Media.Imaging.BitmapCreateOptions.None,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                var frame=dec.Frames[0];
                foreach(double z in new[]{.72,1.0,1.3,1.9})
                {
                    var resized=new System.Windows.Media.Imaging.TransformedBitmap(frame,new System.Windows.Media.ScaleTransform(z,z));
                    Check(SourceApp.ClassifyRustifyHeart(resized)==expected,$"Rustify original {suffix} crop classified at {z:F2}x");
                }
            }
        }
    }
}
