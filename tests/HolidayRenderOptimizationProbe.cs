using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

// Standalone isolated WPF render probe; no MainWindow, application settings,
// services, windows, audio or timers are created.
internal static class HolidayRenderOptimizationProbe
{
    internal static int Run(string[] args)
    {
        var outArg=Array.IndexOf(args,"--snapshots");
        var folder=outArg<0?null:args[outArg+1];
        if(folder!=null)Directory.CreateDirectory(folder);
        int checks=0;
        var edge=new WinterBorder();
        var lamps=new WinterLamps();
        var host=new DrawingVisual();
        using(var d=host.RenderOpen())d.DrawRectangle(Brushes.Black,null,new Rect(0,0,480,510));
        host.Children.Add(lamps);
        var direct=new DrawingVisual();
        var size=new Size(480,510);
        lamps.Measure(size);lamps.Arrange(new Rect(size));
        byte[] Raster(Visual v)
        {
            var bitmap=new RenderTargetBitmap(480,510,96,96,PixelFormats.Pbgra32);
            bitmap.Render(v);
            byte[] bytes=new byte[480*510*4];bitmap.CopyPixels(bytes,480*4,0);return bytes;
        }
        void Stage(string name,Rect box,double radius,int mode,double t,double beat)
        {
            edge.Build(box,radius,true);lamps.Frame(edge,mode,t,beat);
            using(var dc=direct.RenderOpen()){
                dc.DrawRectangle(Brushes.Black,null,new Rect(size));
                edge.Lights(dc,mode,t,beat);
            }
            var actual=Raster(host);var reference=Raster(direct);
            int diff=0,visible=0,hi=0;
            for(int i=0;i<actual.Length;i+=4){
                if(actual[i+2]>3)visible++;
                for(int j=0;j<3;j++){
                    int delta=Math.Abs(actual[i+j]-reference[i+j]);
                    hi=Math.Max(delta,hi);
                    if(delta>2)diff++;
                }
            }
            if(diff>0 || visible<20)throw new Exception($"{name}: {diff} inconsistent channels, max delta {hi}, {visible} visible");
            string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(actual));
            Console.WriteLine($"PASS {++checks:00} {name} bulbs={edge.LampCount} lit-pixels={visible} max-reference-delta={hi} pixels={hash}");
            if(folder!=null){
                var bitmap=BitmapSource.Create(480,510,96,96,PixelFormats.Pbgra32,null,actual,480*4);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
                using var output=File.Create(Path.Combine(folder,name+".png"));png.Save(output);
            }
        }
        Rect mini=new(46,7,210,34),menu=new(12,8,352,430),clock=new(18,58,118,34);
        Stage("mini-static",mini,17,0,0,0);
        Stage("expanded-wave",menu,32,1,.37,0);
        Stage("expanded-wave-next",menu,32,1,.73,0);
        Stage("expanded-audio",menu,32,2,0,.86);
        Stage("mini-after-large",mini,17,2,0,.62);
        Stage("satellite-steady",clock,17,0,0,0);
        Stage("fractional-morph",new(22.13,7.337,309.43,207.12),24.4,1,13,0);
        void Measure(string label,int mode,bool morph,Rect box,double radius)
        {
            const int frames=1536,runs=5;
            edge.Build(box,radius,true);lamps.Frame(edge,mode,0,0);
            void Frame(int i){
                if(morph)edge.Build(new Rect(17+(i&1)*.25,8+(i&3)*.25,box.Width+(i&7),box.Height+(i&15)),radius,true);
                lamps.Frame(edge,mode,i/30d,(1+Math.Sin(i*.27))*.5);
            }
            for(int i=0;i<240;i++)Frame(i);
            double[] micros=new double[runs],alloc=new double[runs];
            for(int n=0;n<runs;n++){
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
                long a=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                for(int i=0;i<frames;i++)Frame(i);
                micros[n]=Stopwatch.GetElapsedTime(start).TotalMicroseconds/frames;
                alloc[n]=(GC.GetAllocatedBytesForCurrentThread()-a)/(double)frames;
            }
            Array.Sort(micros);Array.Sort(alloc);
            Console.WriteLine($"BENCH {label} frames/run={frames} runs={runs} median-us/frame={micros[runs/2]:F3} median-B/frame={alloc[runs/2]:F1} range-us={micros[0]:F2}..{micros[^1]:F2}");
        }
        Measure("mini-wave",1,false,mini,17);
        Measure("expanded-wave",1,false,menu,32);
        Measure("expanded-audio",2,false,menu,32);
        Measure("expanded-steady",0,false,menu,32);
        Measure("moving-wave",1,true,menu,32);
        Console.WriteLine($"PASS total={checks} no live window or services");
        return 0;
    }
}
internal static partial class HolidayProbe
{
    // Executes inside HolidayProbe's isolated registry/window, after OnLoaded's
    // real service startup was detached. Never modify system animation policy.
    static int CheckHolidayPreviewPolicy(DynamicIsland.MainWindow window,Action<string> panel,Action look,Action enter,Action<string> tap,Func<string,FrameworkElement> page,Action<string> shot)
    {
        const System.Reflection.BindingFlags stat=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic;
        var active=(System.Collections.Generic.HashSet<HolidayPreview>)typeof(HolidayPreview).GetField("active",stat)!.GetValue(null)!;
        var loop=(FrameLoop)typeof(HolidayPreview).GetField("previews",stat)!.GetValue(null)!;
        var time=typeof(HolidayPreview).GetField("time",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
        void Wait(int ms=460){Pump(ms);window.UpdateLayout();}
        void Refresh()=>typeof(MainWindow).GetMethod("RefreshHoliday",Private)!.Invoke(window,null);
        void Open()
        {
            tap("Glow");
            var root=page("Holiday");
            RevealRow(window,root,(FrameworkElement)root.FindName("HolidayGlow1"),"ScrollHoliday");
            Wait();
        }
        void Stopped(string why)=>Check(!loop.Running && active.Count==0,why);
        void Playing(string why)
        {
            Check(loop.Running && active.Count>0 && active.All(tile=>tile.IsVisible),why);
            var tile=active.First();
            var before=(double)time.GetValue(tile)!;Wait(200);
            Check((double)time.GetValue(tile)!>before,why+" advances");
        }
        Settings.Mode=IslandMode.Normal;Settings.Holiday.Enabled=false;
        look();enter();Wait();
        Stopped("master off, no expanded preview");
        Open();
        if(SystemParameters.ClientAreaAnimation){
            Playing("visible light preview independent of master");
            Check(typeof(MainWindow).GetField("_festive",Private)!.GetValue(window)==null,"no live decor created just to preview");
            shot("preview-when-theme-off");
            tap("Glow");Wait();Stopped("collapsed preview stops");
            Open();Playing("reopened light preview");
            foreach(var mode in new[]{IslandMode.Economy,IslandMode.Game}){
                Settings.Mode=mode;Refresh();Wait();Stopped(mode+" preview stops");
                Settings.Mode=IslandMode.Normal;Refresh();Wait();Playing("normal restores after "+mode);
            }
            window.WindowState=WindowState.Minimized;Wait();Stopped("minimized window stops");
            window.WindowState=WindowState.Normal;Wait();Playing("restored window resumes");
            window.Hide();Wait();Stopped("hidden window stops");
            window.Show();Wait();Playing("shown window resumes");
            panel("Look");Wait();Stopped("leaving New Year stops");
        }else Stopped("system reduced motion stops preview");
        return 0;
    }
}
