using DynamicIsland;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.IO;
using System.Text.Json;

static class GlassBench
{
    [DllImport("pdh.dll")] static extern uint PdhOpenQueryW(IntPtr source,IntPtr data,out IntPtr query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr query,string path,IntPtr data,out IntPtr counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(IntPtr counter,uint format,ref uint bytes,out uint count,IntPtr data);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
    static string GPU(IntPtr counter){
        uint bytes=0;
        PdhGetFormattedCounterArrayW(counter,512,ref bytes,out _,0);
        var ptr=Marshal.AllocHGlobal((int)bytes);
        try{
            var status=PdhGetFormattedCounterArrayW(counter,512,ref bytes,out uint count,ptr);
            if(status!=0)return $"PDH {status}";
            var stats=new Dictionary<int,double>();
            for(int i=0;i<count;i++){
                var item=ptr+i*24;
                var name=Marshal.PtrToStringUni(Marshal.ReadIntPtr(item))!;
                if(!name.StartsWith("pid_")||!name.EndsWith("_3D"))continue;
                int pid=int.Parse(name.Split('_')[1]);
                stats[pid]=Math.Max(stats.GetValueOrDefault(pid),BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item,16)));
            }
            return $"3D% {stats.GetValueOrDefault(Environment.ProcessId,-1):F2} dwm {stats.GetValueOrDefault(Process.GetProcessesByName("dwm")[0].Id,-1):F2}";
        }finally{Marshal.FreeHGlobal(ptr);}
    }

    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
    delegate void Pause(IntPtr instance,int pause);
    public static int Run(MainWindow w,Action<int> pump)
    {
        const BindingFlags stat=BindingFlags.NonPublic|BindingFlags.Static,inst=BindingFlags.NonPublic|BindingFlags.Instance;
        if(Environment.GetCommandLineArgs().Contains("--bench-hw")){
            System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.Default;
            ((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(w)).CompositionTarget!.RenderMode=System.Windows.Interop.RenderMode.Default;
        }
        bool highRes=Environment.GetCommandLineArgs().Contains("--bench-timer")&&timeBeginPeriod(1)==0;
        var panel=typeof(MainWindow).GetMethod("ShowPanel",inst)!;
        void Go(string name)=>panel.Invoke(w,[Enum.Parse(panel.GetParameters()[0].ParameterType,name)]);
        var field=typeof(GlassSession).GetField("background",stat)!;
        var proc=Process.GetCurrentProcess();
        PdhOpenQueryW(0,0,out var query);
        PdhAddEnglishCounterW(query,@"\GPU Engine(*)\Utilization Percentage",0,out var gpu);
        bool route = Environment.GetCommandLineArgs().Contains("--transparent-route");
        void Phase(string name,bool animate){
            var watch=new Stopwatch();
            var glass=(Glass)typeof(MainWindow).GetField("_glass",inst)!.GetValue(w)!;
            int firstFrame=glass.GpuFrames;
            var moving=new List<double>();
            var ticks=new List<double>(); var frames=new List<double>();
            TimeSpan? last=null;
            object? previous=null;
            var samples=new HashSet<int>();
            void Tick(object? o,EventArgs e){
                if(e is RenderingEventArgs frame && frame.RenderingTime==last)return;
                if(e is RenderingEventArgs current)last=current.RenderingTime;
                ticks.Add(watch.Elapsed.TotalMilliseconds);
                if(((FrameLoop)typeof(MainWindow).GetField("_shapeLoop",inst)!.GetValue(w)!).Running)moving.Add(ticks.Last());
                var img=field.GetValue(null) as BitmapSource;
                if(img!=null && previous!=img){
                    frames.Add(ticks.Last());previous=img;
                    int[] px=new int[1];
                    img.CopyPixels(new Int32Rect(img.PixelWidth/2,img.PixelHeight/4,1,1),px,4,0); samples.Add(px[0]);
                }
            }
            PdhCollectQueryData(query);
            var cpu=proc.TotalProcessorTime;
            var allocated=GC.GetTotalAllocatedBytes();
            watch.Start();
            CompositionTarget.Rendering+=Tick;
            if(route) {
                foreach(var page in "Menu Settings Actions Settings Flex Settings MiniSettings Settings LyricsSettings Settings Menu Mixer Menu Look Menu Player None Menu None Menu".Split(' ')){
                    int start=ticks.Count;
                    long at=watch.ElapsedMilliseconds;
                    Go(page);
                    long init=watch.ElapsedMilliseconds-at;
                    pump(480);
                    double gap=0;
                    for(int i=Math.Max(start,1);i<ticks.Count;i++)gap=Math.Max(gap,ticks[i]-ticks[i-1]);
                    Console.WriteLine($"{name} {page} open={init}ms count={ticks.Count-start} max={gap:F1}ms");
                }
            }
            else if(animate)foreach(var page in (Environment.GetCommandLineArgs().Contains("--open-close")
                ? new[]{"None","Menu","None","Player","None","Menu","None","Player","None","Menu"}
                : new[]{"Menu","Settings","Look","Settings","Menu","Player","None","Menu","Settings","Look"})){Go(page);pump(480);}
            else pump(4800);
            CompositionTarget.Rendering-=Tick;
            var seconds=watch.Elapsed.TotalSeconds;
            double load=(proc.TotalProcessorTime-cpu).TotalSeconds*100/seconds/Environment.ProcessorCount;
            double alloc=(GC.GetTotalAllocatedBytes()-allocated)/seconds/1e6;
            PdhCollectQueryData(query);
            string Rate(List<double> l){
                if(l.Count<2)return "-";
                var gaps=l.Zip(l.Skip(1),(x,y)=>y-x).Order().ToArray();
                return $"{l.Count/seconds:F1}/s p95 {gaps[(int)(gaps.Length*.95)]:F1}ms max {gaps.Last():F1}";
            }
            if(moving.Count>0)Console.WriteLine($"Morph frames {Rate(moving)}");
            Console.WriteLine($"GPU presents/s {(glass.GpuFrames-firstFrame)/seconds:F1}");
            Console.WriteLine($"{name} CPU {load:F2}% {GPU(gpu)} MB/s {alloc:F1} WPF {Rate(ticks)} glass {Rate(frames)} colors {samples.Count}");
        }
        try{
            Console.WriteLine($"Bench PID {Environment.ProcessId} tier {RenderCapability.Tier>>16}");
            if(route){
                typeof(Settings).GetField("_glass",stat)!.SetValue(null,true);
                typeof(Settings).GetField("_liquidGlass",stat)!.SetValue(null,false);
                typeof(Settings).GetField("_transparentGlass",stat)!.SetValue(null,true);
                typeof(MainWindow).GetMethod("SyncGlass",inst)!.Invoke(w,[false]);
                Go("Menu");pump(650);
                Phase("cold",true); Phase("warm",true);
                return 0;
            }
            foreach(var mode in new[]{"Normal","Liquid","Test"}){
                if(mode!="Test" && Environment.GetCommandLineArgs().Contains("--test-only"))continue;
                if(mode=="Test"){
                    w.GlassStrip.Measure(new Size(310,64));
                    GlassSession.Open(w, w.Body);
                    pump(1200);
                    var path=Path.Combine("out","GlassBench","current.json");
                    if(!Environment.GetCommandLineArgs().Contains("--native-glass") && File.Exists(path))typeof(GlassSession).GetMethod("Apply",stat)!.Invoke(null,[JsonSerializer.Deserialize<double[]>(File.ReadAllText(path))!]);
                }else{
                    typeof(Settings).GetField("_glass",stat)!.SetValue(null,true);
                    typeof(Settings).GetField("_liquidGlass",stat)!.SetValue(null,mode=="Liquid");
                    typeof(MainWindow).GetMethod("SyncGlass",inst)!.Invoke(w,[false]);
                }
                Go("Look");pump(900);
                if(mode=="Test" && Environment.GetCommandLineArgs().Contains("--native-glass")){
                    if(!GlassSession.NativeGlass || field.GetValue(null)!=null)throw new Exception("Native backdrop inactive");
                    Console.WriteLine("Native backdrop, no CPU frames");
                }
                if(Environment.GetCommandLineArgs().Contains("--gpu-pointer")){
                    var glass=(Glass)typeof(MainWindow).GetField("_glass",inst)!.GetValue(w)!;
                    pump(1500);var start=glass.GpuFrames;
                    var home=System.Windows.Forms.Cursor.Position;
                    var box=w.Body.PillInside.Box;
                    try{
                        for(int i=0;i<60;i++){
                            var at=w.Body.PointToScreen(new Point(box.X+box.Width*(.2+.6*(i%20)/20),box.Top+24));
                            System.Windows.Forms.Cursor.Position=new System.Drawing.Point((int)at.X,(int)at.Y);
                            pump(24);
                        }
                    }finally{System.Windows.Forms.Cursor.Position=home;}
                    Console.WriteLine($"Cursor sweep new GPU presents {glass.GpuFrames-start}, before {box} after {w.Body.PillInside.Box}");
                    if(start<=0||box!=w.Body.PillInside.Box)throw new Exception("Glass hover failed");
                }else{Phase(mode+" scroll",false);Phase(mode+" panels",true);}
                if(Environment.GetCommandLineArgs().Contains("--gpu-check")){
                    Go("Menu");pump(750);
                    var glass=(Glass)typeof(MainWindow).GetField("_glass",inst)!.GetValue(w)!;
                    var renderer=typeof(Glass).GetField("gpu",inst)!.GetValue(glass)!;
                    var instance=(IntPtr)typeof(GpuGlass).GetField("instance",inst)!.GetValue(renderer)!;
                    var lib=(IntPtr)typeof(GpuGlass).GetField("lib",inst)!.GetValue(renderer)!;
                    var pause=Marshal.GetDelegateForFunctionPointer<Pause>(NativeLibrary.GetExport(lib,"GlassPause"));
                    pause(instance,1);pump(140);
                    SetWindowDisplayAffinity(glass.Handle,0);
                    SetWindowDisplayAffinity(new System.Windows.Interop.WindowInteropHelper(w).Handle,0);
                    pump(450);
                    var center=w.Body.PointToScreen(w.Body.PillInside.Box.TopLeft);
                    using var bitmap=new System.Drawing.Bitmap(510,500);
                    using(var g=System.Drawing.Graphics.FromImage(bitmap))g.CopyFromScreen((int)center.X-30,(int)center.Y,0,0,bitmap.Size);
                    bitmap.Save("out/GlassBench/gpu.png",System.Drawing.Imaging.ImageFormat.Png);
                }
                if(mode=="Test" && Environment.GetCommandLineArgs().Contains("--glass-sample")){
                    Go("Settings");
                    foreach(int ms in new[]{125,700}){
                        pump(ms);
                        var b=new RenderTargetBitmap((int)w.Body.ActualWidth,(int)w.Body.ActualHeight,96,96,PixelFormats.Pbgra32);
                        b.Render(w.Body);
                        var encoder=new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(b));
                        using var stream=File.Create($"out/GlassBench/body{ms}.png");
                        encoder.Save(stream);
                    }
                }
            }
            return 0;
        }finally{if(highRes)timeEndPeriod(1);PdhCloseQuery(query);GlassSession.Stop();w.Close();}
    }
}
