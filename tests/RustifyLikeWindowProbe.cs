using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using DynamicIsland;

// Optional isolated end-to-end harness: only the child HWND whose PID we just created may be acted on.
internal static class RustifyLikeWindowProbe
{
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);

    internal static int Run(string[] args)
    {
        int serve = Array.IndexOf(args,"--serve-rustify-mock");
        if (serve >= 0) return Serve(args[serve+1]);
        string nonce = "DI-Rustify-test-"+Guid.NewGuid().ToString("N");
        string source = Path.Combine(AppContext.BaseDirectory,"DynamicIsland.Lyrics.Tests.exe");
        string dir = Path.Combine(Path.GetTempPath(),nonce);
        Directory.CreateDirectory(dir);
        string mock = Path.Combine(dir,"Rustify.exe");
        // apphost resolves the managed DLL beside itself. Keep its temporary directory unique.
        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory))
            File.Copy(file,Path.Combine(dir,Path.GetFileName(file)));
        File.Copy(source,mock);
        using var child = new Process { StartInfo=new(mock) { UseShellExecute=false, CreateNoWindow=true } };
        child.StartInfo.ArgumentList.Add("--like-confirmation-probe");
        child.StartInfo.ArgumentList.Add("--serve-rustify-mock");
        child.StartInfo.ArgumentList.Add(nonce);
        try
        {
            child.Start();
            IntPtr h=IntPtr.Zero;
            for (int i=0;i<60 && h==IntPtr.Zero && !child.HasExited;i++)
            { Thread.Sleep(100); child.Refresh(); h=child.MainWindowHandle; }
            if (h==IntPtr.Zero) throw new Exception("No test HWND.");
            GetWindowThreadProcessId(h,out var owner);
            if (owner!=(uint)child.Id) throw new Exception("Not fixture owner.");
            var track=new TrackSnapshot(nonce,"Mock Artist","","Rustify.exe",1,1,default,default);
            Task.Run(async () =>
            {
                SourceApp.DesktopLike? start=null;
                for(int i=0;i<12 && start==null;i++)
                { start=SourceApp.ReadDesktopLike(track,CancellationToken.None); if(start==null) await Task.Delay(100); }
                if (start?.Window!=h || start.Liked!=false) throw new Exception("Isolated track not matched/unliked.");
                Console.WriteLine("OK isolated nested transport selected instead of the library row");
                var liked=await SourceApp.ChangeDesktopLikeAsync(track,start with {ButtonId=[-123,-456]},true);
                if (liked?.Liked!=true || liked.Window!=h) throw new Exception("Like was not confirmed.");
                Console.WriteLine("OK single like on rebound button; remounted post-action heart confirmed");
                var removed=await SourceApp.ChangeDesktopLikeAsync(track,liked,false);
                if(removed?.Liked!=false || removed.Window!=h) throw new Exception("Unlike was not confirmed.");
                var noChange=await SourceApp.ChangeDesktopLikeAsync(track,removed,false);
                if(noChange?.Liked!=false || noChange.Window!=h) throw new Exception("Idempotent removal unavailable.");
                if(await SourceApp.ChangeDesktopLikeAsync(track with {Title="wrong fixture track"},removed,true)!=null)
                    throw new Exception("Wrong track accepted.");
                var el=AutomationElement.FromHandle(h);
                if(el.Current.Name != nonce+"; actions=2; library=0") throw new Exception("Unexpected action count: "+el.Current.Name);
                Console.WriteLine("OK unlike confirmed, already-unliked and wrong-track calls issued no click; library untouched");
            }).GetAwaiter().GetResult();
            return 0;
        }
        finally
        {
            try { if(!child.HasExited) { child.CloseMainWindow(); if(!child.WaitForExit(2000)){child.Kill();child.WaitForExit(2000);} } }
            finally
            {
                // Unique folder created by this invocation; never delete the supplied/installed app.
                if (Path.GetFullPath(dir)==Path.Combine(Path.GetFullPath(Path.GetTempPath()),nonce) && !Directory.EnumerateDirectories(dir).Any())
                { foreach (var f in Directory.EnumerateFiles(dir)) File.Delete(f); Directory.Delete(dir); }
            }
        }
    }

    static int Serve(string nonce)
    {
        if(!nonce.StartsWith("DI-Rustify-test-",StringComparison.Ordinal) || !Guid.TryParseExact(nonce["DI-Rustify-test-".Length..],"N",out _))
            throw new Exception("Invalid fixture identity.");
        var window = new Window { Width=350,Height=130,WindowStyle=WindowStyle.SingleBorderWindow,ShowActivated=false,
            ShowInTaskbar=true,Left=24,Top=Math.Max(0,SystemParameters.WorkArea.Bottom-160) };
        int actions=0, libraryActions=0; bool liked=false;
        void Status()=>window.Title=$"{nonce}; actions={actions}; library={libraryActions}";
        Status();
        var body=new StackPanel(); window.Content=body;
        Button Make(string name) { var b=new Button{Content=name,MinWidth=16,Height=22}; AutomationProperties.SetName(b,name); return b; }
        var library=new GroupBox(); body.Children.Add(library); var libraryHeart=Make("Like");
        libraryHeart.Click+=(_,_)=>{libraryActions++;Status();}; library.Content=libraryHeart;
        var footer=new GroupBox(); body.Children.Add(footer);
        var cols=new StackPanel { Orientation=Orientation.Horizontal };footer.Content=cols;
        var metadata=new GroupBox { Padding=new Thickness(0) }; cols.Children.Add(metadata);
        var caption=new StackPanel();metadata.Content=caption;
        foreach(var name in new[]{"Now Playing",nonce,"Mock Artist"}) {var b=Make(name);b.Width=80;caption.Children.Add(b);}
        var transport=new GroupBox { Padding=new Thickness(0) };cols.Children.Add(transport);
        var row=new StackPanel {Orientation=Orientation.Horizontal};transport.Content=row;
        foreach(var n in new[]{"Pause","Previous","Next"}) row.Children.Add(Make(n));
        void AddHeart()
        {
            var b=Make(liked?"Remove from Liked Songs":"Add to Liked Songs"); b.Width=26; row.Children.Add(b);
            b.Click+=(_,_)=>{ actions++; liked=!liked; row.Children.Remove(b);AddHeart();Status(); };
        }
        AddHeart();
        var expiry=new DispatcherTimer { Interval=TimeSpan.FromSeconds(24) };expiry.Tick+=(_,_)=>window.Close();expiry.Start();
        window.Closed+=(_,_)=>Application.Current.Shutdown();
        Application.Current.Run(window);
        return 0;
    }
}
