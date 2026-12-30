using DynamicIsland;

static class ArsoundLikeProbe
{
    public static int Live()
    {
        // Reads the active desktop player's published controls only; no title, artist or account information in output.
        var manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().GetAwaiter().GetResult();
        var matches = manager.GetSessions().Where(s => SourceApp.DesktopMusicService(s.SourceAppUserModelId) == "ARSound").ToArray();
        if (matches.Length != 1) { Console.WriteLine($"Arsound sessions={matches.Length}; no action taken."); return 2; }
        var session = matches[0];
        using var timeout = new CancellationTokenSource(2000);
        var p = session.TryGetMediaPropertiesAsync().AsTask(timeout.Token).GetAwaiter().GetResult();
        var track = new TrackSnapshot(p.Title ?? "", MediaService.SessionArtist(p.Artist,p.AlbumArtist),p.AlbumTitle ?? "",session.SourceAppUserModelId,1,1,default,default);
        var result = SourceApp.ReadDesktopLike(track,timeout.Token);
        Console.WriteLine($"Arsound sessions=1; matched={result!=null}; explicitToggle={result?.Liked.HasValue==true}; no interaction.");
        return result?.Liked.HasValue==true ? 0 : 1;
    }

    public static int Run()
    {
        var a = new TrackSnapshot("One","Artist","","arsound.exe",2,3,default,default);
        var b = a with { Title = "Two", TrackGeneration = 4 };
        var first = new SourceApp.DesktopLike("ARSound", (IntPtr)77, [4,5], false) { ArsoundTrack = a, ArsoundProcessId = 12 };
        int n = 0;
        void Check(bool ok,string label) { if (!ok) throw new Exception(label); ++n; Console.WriteLine("OK "+label); }
        Check(SourceApp.DesktopMusicService("arsound.exe")=="ARSound" && SourceApp.DesktopMusicService("ARSOUND")=="ARSound" &&
            SourceApp.DesktopMusicService("arsound-ai.exe")==null, "exact desktop source; not helper");
        int statusChecks = 0;
        Check(MainWindow.RefreshLocalIntegrationOnly("ARSound", () => statusChecks++) && statusChecks == 1,
            "ARSound integration press: refresh only, return before launch/navigation");
        Check(!MainWindow.RefreshLocalIntegrationOnly("Spotify", () => statusChecks++) &&
            !MainWindow.RefreshLocalIntegrationOnly("SoundCloud", () => statusChecks++) && statusChecks == 1,
            "Spotify and SoundCloud integration routing unchanged");
        Check(!MainWindow.IsPlayerCoverNavigation(true,true,false,true) &&
            !MainWindow.IsPlayerCoverNavigation(false,true,true,true) &&
            !MainWindow.IsPlayerCoverNavigation(true,false,true,true),
            "ARSound heart/drag/non-cover gesture cannot activate player");
        Check(MainWindow.IsPlayerCoverNavigation(true,true,true,true) &&
            MainWindow.IsPlayerCoverNavigation(true,true,false,false),
            "deliberate ARSound cover press and existing other source routing preserved");
        Check(!SourceApp.CanActOnDesktopLike("ARSound",null), "unknown heart disabled");
        Check(SourceApp.MatchesArsoundFooter(a,"ONE","Artist") && !SourceApp.MatchesArsoundFooter(a,"One","Other") &&
            !SourceApp.MatchesArsoundFooter(a,"One (Live)","Artist"), "exact title and artist, not another row/remix");
        void Scenario(string name, bool? wanted, bool? start, SourceApp.DesktopLike?[] reads, bool ok,
            int calls, bool[]? valid=null, bool invoke=true)
        {
            int read=0, clicked=0, checkedSession=0;
            SourceApp.ArsoundAction? Probe()
            {
                var item=reads[Math.Min(read++,reads.Length-1)];
                return item is null ? null : new(item,()=>{++clicked; return invoke;});
            }
            var answer=SourceApp.RunArsoundChange(a, first with { Liked=start },wanted,Probe,
                ()=>Task.FromResult(valid==null||valid[Math.Min(checkedSession++,valid.Length-1)]),_=>Task.CompletedTask).GetAwaiter().GetResult();
            Check((ok ? answer!=null && answer.Liked==wanted : answer==null) && clicked==calls,name);
        }
        var on=first with {Liked=true};
        Scenario("like: only one click, waits for stable state",true,false,[first,first,on,on],true,1);
        Scenario("unlike: only one click",false,true,[on,first,first],true,1);
        Scenario("already liked: idempotent",true,false,[on,on,on],true,0);
        Scenario("different HWND",true,false,[first with {Window=(IntPtr)55}],false,0);
        Scenario("different process",true,false,[first with {ArsoundProcessId=91}],false,0);
        Scenario("library control runtime id",true,false,[first with { ButtonId=[1,1] }],false,0);
        Scenario("track changed before press",true,false,[first with {ArsoundTrack=b}],false,0);
        Scenario("track changes after press",true,false,[first,on,on with {ArsoundTrack=b}],false,1);
        Scenario("session replaced",true,false,[first,on,on],false,1,[true,false]);
        Scenario("ambiguous/stale SMTC cannot press",true,false,[first],false,0,[false]);
        Scenario("offline/rejected",true,false,[first],false,1);
        Scenario("optimistic transient state rolled back",true,false,[first,on,first],false,1);
        Scenario("indeterminate heart",true,false,[first with {Liked=null}],false,0);
        Scenario("unknown desired state",null,false,[first],false,0);
        Scenario("transport gone",true,false,[null],false,0);
        Scenario("provider refuses action",true,false,[first],false,1,invoke:false);
        Console.WriteLine($"{n} Arsound assertions passed; no live writes."); return 0;
    }
}
