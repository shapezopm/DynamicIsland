using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;
using Windows.Media.Control;
using Windows.Storage.Streams;

static class RustifyArtworkProbe
{
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hwnd,out uint pid);

    static T Wait<T>(Task<T> task)
    {
        if(!task.IsCompleted)
        {
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer { Interval=TimeSpan.FromSeconds(4) };
            timer.Tick+=(_,_)=>frame.Continue=false;
            timer.Start();
            _=task.ContinueWith(_=>frame.Continue=false,TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
            timer.Stop();
        }
        if(!task.IsCompleted) throw new TimeoutException("Read-only Rustify probe timeout");
        return task.GetAwaiter().GetResult();
    }

    internal static int Live()
    {
        var mgr=Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask());
        var session=mgr.GetSessions().SingleOrDefault(x=>SourceApp.DesktopMusicService(x.SourceAppUserModelId)=="Rustify");
        if(session is null){ Console.WriteLine("No Rustify SMTC session"); return 0; }
        var watch=Stopwatch.StartNew();
        var props=Wait(session.TryGetMediaPropertiesAsync().AsTask());
        var duration=session.GetTimelineProperties().EndTime-session.GetTimelineProperties().StartTime;
        var track=new TrackSnapshot(props.Title,props.Artist,props.AlbumTitle,session.SourceAppUserModelId,1,1,default,default);
        Console.WriteLine($"SMTC read {watch.ElapsedMilliseconds}ms, thumbnail={props.Thumbnail!=null}, metadata={track.Title.Length}/{track.Artist.Length}/{track.Album.Length} characters, durationKnown={duration>TimeSpan.Zero}");
        if(props.Thumbnail is {} thumbnail)
        {
            try
            {
                using var input=Wait(thumbnail.OpenReadAsync().AsTask());
                using var original=input.AsStreamForRead();
                using var bytes=new MemoryStream();
                Wait(Task.Run(async ()=>{ await original.CopyToAsync(bytes); return true; }));
                Console.WriteLine($"SMTC cover bytes={bytes.Length}, sha prefix={Convert.ToHexString(SHA256.HashData(bytes.GetBuffer().AsSpan(0,(int)bytes.Length)))[..12]}, total {watch.ElapsedMilliseconds}ms");
            }
            catch(Exception ex){ Console.WriteLine("SMTC thumbnail rejected: "+ex.GetType().Name); }
        }
        var windows=SourceApp.Windows(track.SourceApp);
        foreach(var hwnd in windows)
        {
            GetWindowThreadProcessId(hwnd,out uint pid);
            Console.WriteLine($"Window owner is {Process.GetProcessById((int)pid).ProcessName}, visible={IsWindowVisible(hwnd)}, minimized={IsIconic(hwnd)}");
        }
        const BindingFlags privateStatic=BindingFlags.NonPublic|BindingFlags.Static;
        var result=Wait(Task.Run(()=>{
            var times=Stopwatch.StartNew();
            var bridge=typeof(SourceApp).GetMethod("RustifyRequest",privateStatic)!;
            int bridgeSuccess=0;
            foreach(var process in Process.GetProcessesByName("Rustify"))
            using(process)
                if(bridge.Invoke(null,[process.Id,track,null,null])!=null) bridgeSuccess++;
            long bridgeMillis=times.ElapsedMilliseconds;
            var footer=typeof(SourceApp).GetMethod("RustifyFooter",privateStatic)!;
            int validFooter=0;
            foreach(var hwnd in windows.Where(IsWindowVisible))
            {
                var root=AutomationElement.FromHandle(hwnd);
                if(footer.Invoke(null,[root,track])!=null) validFooter++;
            }
            long footerMillis=times.ElapsedMilliseconds-bridgeMillis;
            times.Restart();
            var artwork=SourceApp.ReadRustifyArtwork(track,CancellationToken.None);
            return (bridgeSuccess,bridgeMillis,validFooter,footerMillis,artwork?.Image.PixelWidth,artwork?.Image.PixelHeight,times.ElapsedMilliseconds);
        }));
        Console.WriteLine($"Rustify read-only bridge matches={result.bridgeSuccess} ({result.bridgeMillis}ms); UIA complete footer matches={result.validFooter} ({result.footerMillis}ms); artwork={result.PixelWidth}x{result.PixelHeight} ({result.ElapsedMilliseconds}ms)");
        return 0;
    }
    internal static int Fixture()
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var media=new MediaService(Dispatcher.CurrentDispatcher);
        int checks=0, notifications=0, version=0;
        media.Changed+=()=>notifications++;
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var refresh=typeof(MediaService).GetMethod("ApplyTrackPropertiesAsync",flags)!;
        var currentVersion=typeof(MediaService).GetField("_refreshVersion",flags)!;
        var catalogue=typeof(MediaService).GetField("_catalogueCover",flags)!;
        void Check(bool ok,string detail)
        {
            if(!ok) throw new Exception("Rustify art: "+detail);
            checks++;
            Console.WriteLine("OK "+detail);
        }
        void Until(Task task) => Wait(Complete(task));
        static async Task<bool> Complete(Task work) { await work; return true; }
        static string Key(TrackSnapshot track) => track.Title+"\n"+track.Artist+"\n"+track.Album;
        static Task<SourceApp.RustifyArtwork?> Result(SourceApp.RustifyArtwork? art) => Task.FromResult(art);

        SourceApp.RustifyArtwork Image(Color fill,byte hash)
        {
            var image=BitmapSource.Create(1,1,96,96,PixelFormats.Bgr32,null,new byte[]{fill.B,fill.G,fill.R,0},4);
            image.Freeze();
            return new(image,CoverPalette.Around(fill),[hash]);
        }
        TrackSnapshot Select(string title,string album,
            Task<(ImageSource?,Color[],byte[]?)>? candidate=null)
        {
            var job=SelectAsync(title,album,candidate);
            Until(job);
            return media.Snapshot;
        }
        Task SelectAsync(string title,string album,Task<(ImageSource?,Color[],byte[]?)>? candidate)
        {
            currentVersion.SetValue(media,++version);
            Func<string,Task<(ImageSource?,Color[],byte[]?)>> load=_=>candidate ??
                Task.FromResult<(ImageSource?,Color[],byte[]?)>((null,CoverPalette.Plain,null));
            return (Task)refresh.Invoke(media,[title,"Fixture artist",album,version,true,load])!;
        }
        void Provision(SourceApp.RustifyArtwork art)
        {
            typeof(MediaService).GetProperty("Art")!.SetValue(media,art.Image);
            typeof(MediaService).GetProperty("Palette")!.SetValue(media,art.Palette);
            catalogue.SetValue(media,true);
        }
        try
        {
            var red=Image(Colors.Firebrick,1);
            var blue=Image(Colors.RoyalBlue,2);
            var green=Image(Colors.DarkSeaGreen,3);
            var yellow=Image(Colors.Gold,4);
            var a=Select("Song A","Album one");
            int network=0;
            int local=0;
            int before=notifications;
            Until(media.ResolveRustifyArtworkAsync(a,Key(a),_=>{local++;return Result(red);},()=>network++));
            Check(local==1 && network==0 && media.Accent==Colors.Firebrick && notifications==before+1,
                "exact local result publishes once without network");
            var album=Select("Song A two","Album one");
            Until(media.ResolveRustifyArtworkAsync(album,Key(album),_=>Result(red),()=>network++));
            Check(network==0 && media.Art==red.Image,"two songs on the same known album may use the same picture");

            var b=Select("Song B","Album two");
            Check(media.Art is null && media.Accent==Colors.White,"new metadata neutralizes the previous track palette before artwork");
            local=0;
            var t=media.ResolveRustifyArtworkAsync(b,Key(b),_=>Result(local++==0?red:blue),()=>{
                network++;
                Check(media.Art is null && local==1,"old pixels from another album rejected; catalogue starts immediately on first miss");
                Provision(green);
            });
            Check(network==1 && !t.IsCompleted && media.Accent==Colors.DarkSeaGreen,"catalogue doesn't wait for the UI retry");
            Until(t);
            Check(local==2 && media.Art==blue.Image && media.Accent==Colors.RoyalBlue && (bool)catalogue.GetValue(media)! == false,
                "late validated footer replaces provisional catalogue art");

            var late=new TaskCompletionSource<SourceApp.RustifyArtwork?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var c=Select("Former song","A formerly selected album");
            CancellationToken current=default;
            var stale=media.ResolveRustifyArtworkAsync(c,Key(c), token=>{current=token;return late.Task;},()=>network++);
            var d=Select("Current song","Different album");
            Check(current.IsCancellationRequested,"changing track cancels outstanding footer lookup");
            Until(media.ResolveRustifyArtworkAsync(d,Key(d),_=>Result(yellow),()=>network++));
            late.SetResult(red);
            Until(stale);
            Check(media.Art==yellow.Image && media.Accent==Colors.Gold && network==1,
                "stale footer never changes the current palette or starts the catalogue");
            var thumbnail=new TaskCompletionSource<(ImageSource?,Color[],byte[]?)>(TaskCreationOptions.RunContinuationsAsynchronously);
            var inFlight=SelectAsync("SMTC first","Album first",thumbnail.Task);
            Wait(Task.Delay(260).ContinueWith(_=>true));
            var e=media.Snapshot;
            var slower=new TaskCompletionSource<SourceApp.RustifyArtwork?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var ui=media.ResolveRustifyArtworkAsync(e,Key(e),_=>slower.Task,()=>network++);
            thumbnail.SetResult((green.Image,green.Palette,[6]));
            Until(inFlight);
            slower.SetResult(blue);
            Until(ui);
            Check(media.Art==green.Image && media.Accent==Colors.DarkSeaGreen && network==1,
                "native SMTC prioritizes exact thumbnail, cancels and beats pending footer");
            var last=Select("No image","New album");
            local=0;
            Until(media.ResolveRustifyArtworkAsync(last,Key(last),_=>{local++;return Result(null);},()=>network++));
            Check(local==2 && network==2 && media.Art is null && media.Accent==Colors.White,
                "source failures bounded to two local attempts, at most one catalogue request and neutral palette");
            var blocked=Select("Blocked artwork","Album blocked");
            var never=new TaskCompletionSource<SourceApp.RustifyArtwork?>(TaskCreationOptions.RunContinuationsAsynchronously);
            CancellationToken blockedToken=default;
            local=0;
            var bounded=Stopwatch.StartNew();
            Until(media.ResolveRustifyArtworkAsync(blocked,Key(blocked),token=>{local++;blockedToken=token;return never.Task;},()=>network++));
            Check(local==1 && network==3 && blockedToken.IsCancellationRequested && media.Art is null
                && bounded.ElapsedMilliseconds<2500,"timed-out UIA gets cancelled, starts catalogue once, and doesn't queue another capture");
            never.TrySetResult(red);

            var afterFooter=new TaskCompletionSource<(ImageSource?,Color[],byte[]?)>(TaskCreationOptions.RunContinuationsAsynchronously);
            var withFooter=SelectAsync("Both sources","Verified album",afterFooter.Task);
            Wait(Task.Delay(260).ContinueWith(_=>true));
            var final=media.Snapshot;
            using var cataloguePending=new CancellationTokenSource();
            typeof(MediaService).GetField("_artSearch",flags)!.SetValue(media,cataloguePending);
            local=0;
            Until(media.ResolveRustifyArtworkAsync(final,Key(final),_=>Result(local++==0?null:blue),()=>network++));
            Check(local==2 && network==4 && media.Art==blue.Image && cataloguePending.IsCancellationRequested,
                "verified footer cancels an already-started catalogue");
            afterFooter.SetResult((green.Image,green.Palette,[6]));
            Until(withFooter);
            Check(media.Art==green.Image && media.Accent==Colors.DarkSeaGreen,"late SMTC original supersedes validated footer");
            var query=LyricsNormalizer.Normalize("Fixture","Fixture Artist");
            Check(CoverFallback.Matches(query,"Fixture","Fixture Artist",100,100)
                && !CoverFallback.Matches(query,"Fixture","Unrelated",100,100)
                && !CoverFallback.Matches(query,"Fixture (Remix)","Fixture Artist",100,100)
                && !CoverFallback.Matches(query,"Fixture","Fixture Artist",100,170),
                "accelerated catalogue retains title, artist, version and duration validation");
            Console.WriteLine($"PASS {checks} Rustify source prioritization checks");
            return 0;
        }
        finally { media.StopWatching(); }
    }
}
