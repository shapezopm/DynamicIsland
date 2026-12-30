using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland;
using Point=System.Windows.Point;
using Color=System.Windows.Media.Color;

internal static class DockOpacityProbe
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    static void Pump(int ms)
    {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(ms)};
        timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
        timer.Start(); Dispatcher.PushFrame(frame);
    }
    static void Check(bool yes,string label)
    {
        if(!yes) throw new InvalidOperationException(label);
        Console.WriteLine("OK "+label);
    }

    internal static int Run()
    {
        // App registry is overridden by RunIconPacks. Actual WPF HWND uses
        // SoftwareOnly but its normal Loaded/hook registration is bypassed.
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        double scale=Environment.GetCommandLineArgs().Contains("--max-scale")?1.3:1;
        var work=SystemParameters.WorkArea;
        double width=Math.Min(620,work.Width*.74),height=Math.Min(530,work.Height*.85);
        var color=Color.FromRgb(32,66,117);
        var marker=new Window
        {
            Left=work.Right-width-12, Top=work.Bottom-height-12, Width=width,Height=height,
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,
            Background=new SolidColorBrush(color),Topmost=true,ShowActivated=false,ShowInTaskbar=false,IsHitTestVisible=false,
        };
        DisplayInfo[] displays=[];
        var island=new MainWindow {IsolatedVisualProbe=true,ReadDisplays=()=>displays,ShowActivated=false,Topmost=true,
            Left=marker.Left,Top=marker.Top,WindowStartupLocation=WindowStartupLocation.Manual};
        MethodInfo M(string name)=>typeof(MainWindow).GetMethod(name,Flags)!;
        object? Call(string name,params object?[] args)=>M(name).Invoke(island,args);
        FieldInfo F(string name)=>typeof(MainWindow).GetField(name,Flags)!;
        island.Loaded-=M("OnLoaded").CreateDelegate<RoutedEventHandler>(island);
        Glass glass=(Glass)F("_glass").GetValue(island)!;
        Settings.Glass=true;
        Settings.TransparentGlass=true;
        Settings.LiquidGlass=false;
        Settings.AutoHide=false;
        Settings.Scale=(int)(scale*100);
        Settings.Gap=6;
        string id="QA-opacity";
        Settings.Layout(id,1);
        Settings.Dock(id,2);
        Settings.DockInverted(id,false);
        ((Spring)F("_userScale").GetValue(island)!).Snap(scale);
        ((Spring)F("_topGap").GetValue(island)!).Snap(6);
        void Panel(string name)=>Call("ShowPanel",Enum.Parse(F("_panel").FieldType,name));
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
        int WhitePixels(string name,bool shot)
        {
            DwmFlush();
            var box=island.Pill.Clip.Bounds;
            var a=island.Pill.PointToScreen(box.TopLeft); var b=island.Pill.PointToScreen(box.BottomRight);
            int x=(int)Math.Ceiling(Math.Min(a.X,b.X)),y=(int)Math.Ceiling(Math.Min(a.Y,b.Y));
            int r=(int)Math.Floor(Math.Max(a.X,b.X)),bot=(int)Math.Floor(Math.Max(a.Y,b.Y));
            var d=displays[0].Bounds;
            x=Math.Max(x,(int)d.Left); y=Math.Max(y,(int)d.Top);
            r=Math.Min(r,(int)d.Right); bot=Math.Min(bot,(int)d.Bottom);
            if(r<=x||bot<=y) throw new InvalidOperationException("Synthetic capture area is empty.");
            using var bmp=new Bitmap(r-x,bot-y);
            using(var g=Graphics.FromImage(bmp)) g.CopyFromScreen(x,y,0,0,bmp.Size,CopyPixelOperation.SourceCopy);
            int n=0;
            for(int j=0;j<bmp.Height;j++)
                for(int i=0;i<bmp.Width;i++)
                {
                    var p=bmp.GetPixel(i,j);
                    if(p.R>=190&&p.G>=190&&p.B>=190) n++;
                }
            if(shot)
            {
                string dir=Path.Combine(Environment.CurrentDirectory,"out","DockOpacityQA");
                Directory.CreateDirectory(dir);
                bmp.Save(Path.Combine(dir,$"{name}-{scale:F1}.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            Console.WriteLine($"SCREEN {name}: white pixels={n}, root opacity={island.Root.Opacity:F3}, base={island.Root.GetAnimationBaseValue(UIElement.OpacityProperty)}");
            return n;
        }
        try
        {
            marker.Show(); Pump(100);
            IntPtr mh=new WindowInteropHelper(marker).Handle;
            Native.IgnoreFullscreenClicks(mh,true);
            var p=marker.PointToScreen(new Point()); var q=marker.PointToScreen(new Point(marker.ActualWidth,marker.ActualHeight));
            displays=[new DisplayInfo(id,new Rect(p,q),true){Number=1}];
            island.Show(); Pump(100);
            Call("CenterOnScreen");
            Call("SyncGlass",false);
            Check(glass.IsOn,"native glass helper attached");
            Check(island.Root.Opacity==0,"actual XAML startup opacity is zero (no WindowProbe override)");
            Check(!IsWindowVisible(glass.Handle),"native material is suspended before the WPF intro becomes visible");
            IntPtr originalGlass=glass.Handle;
            var alphaFrames=new List<double>();
            void SampleIntro(object? _,EventArgs e)=>alphaFrames.Add(island.Root.Opacity);
            CompositionTarget.Rendering+=SampleIntro;
            Call("PlayIntro");
            bool introClock=island.Root.HasAnimatedProperties;
            Pump(620);
            CompositionTarget.Rendering-=SampleIntro;
            Console.WriteLine("Intro alpha frames: "+string.Join(", ",alphaFrames.Take(12).Select(v=>v.ToString("F3"))));
            if(SystemParameters.ClientAreaAnimation) Check(introClock&&alphaFrames.Any(v=>v<.99),"production intro retains an active fade clock instead of changing startup behavior");
            Check(island.Root.Opacity>.99 && (double)island.Root.GetAnimationBaseValue(UIElement.OpacityProperty)==1,
                "production intro settles at full alpha with correct nonanimated base");
            Check(IsWindowVisible(glass.Handle),"native helper resumes once front is visible");
            Panel("Flex"); Pump(600);
            Click(island.FlexDisplayRow); Pump(450);
            var choices=(UniformGrid)island.FlexView.FindName("DockRotationChoices");
            int before=WhitePixels("before-rotation",true);
            Check(before>30,"actual composed front visibly contains the synthetic native menu");
            ((RadioButton)choices.Children[1]).IsChecked=true;
            Pump(380);
            int after=WhitePixels("after-rotation",true);
            Console.WriteLine($"Native helper visible={IsWindowVisible(glass.Handle)}");
            Check(island.Root.Opacity>.99 && after>30 && (double)island.Root.GetAnimationBaseValue(UIElement.OpacityProperty)==1,
                "inversion finishes with visible front pixels and correct base alpha");
            var dock=(UniformGrid)island.FlexView.FindName("DockChoices");
            // Alternate actual controls much faster than the rotation fade
            // duration, then verify every edge at a settled frame.
            using var process=System.Diagnostics.Process.GetCurrentProcess();
            long memoryBefore=process.PrivateMemorySize64;
            for(int cycle=0;cycle<6;cycle++)
            {
                for(int step=0;step<8;step++)
                {
                    ((RadioButton)dock.Children[(cycle+step)%4]).IsChecked=true;
                    ((RadioButton)choices.Children[(cycle+step)%2]).IsChecked=true;
                    Pump(24);
                    Check(island.Root.Opacity>0&&IsWindowVisible(glass.Handle),
                        $"rapid {cycle}/{step}: front does not disappear during repeated edge or orientation reversal");
                }
                Pump(350);
                Check(island.Root.Opacity>.99 && (double)island.Root.GetAnimationBaseValue(UIElement.OpacityProperty)==1 &&
                    WhitePixels($"rapid-settled-{cycle}",cycle==5)>30 && glass.Handle==originalGlass,
                    $"rapid cycle {cycle}: actual front pixels remain visible with the same native helper handle");
            }
            process.Refresh();
            Console.WriteLine($"Private memory change during stress: {(process.PrivateMemorySize64-memoryBefore)/1048576d:F1} MiB (short diagnostic only)");
            // Real media-like Medium and full menu through the existing morph,
            // not a detached snapshot. Toggle orientation while transitioning.
            var type=F("_view").FieldType;
            Call("MorphTo",Enum.Parse(type,"Toast")); Pump(75);
            bool original=Settings.DockInverted(id);
            Settings.Dock(id,2);
            Settings.DockInverted(id,!original);
            Call("PlaceDock",displays[0],VisualTreeHelper.GetDpi(island).DpiScaleY);
            Call("FadeRootVisible",.82,175d);
            Pump(480);
            island.ToastTitle.Text="Тестовый трек"; island.ToastArtist.Text="Средний остров";
            Pump(110);
            Check(WhitePixels("medium-restored",true)>20&&island.Root.Opacity>.99,"actual Medium survives reversal during morph");
            Panel("Menu"); Pump(500);
            Check(WhitePixels("expanded-restored",true)>30&&island.Root.Opacity>.99,"expanded interface survives the same transition");
            // Simulate the already-resolved fullscreen policy, never activate
            // an actual user's fullscreen application or alter Windows.
            F("_hiddenByFullscreen").SetValue(island,true);
            F("_revealedInFullscreen").SetValue(island,false);
            Call("UpdateTargets"); Pump(620);
            Check(!IsWindowVisible(glass.Handle)&&!island.Root.IsHitTestVisible&&glass.Handle==originalGlass,
                "fullscreen-outward morph does not leave visible glass or a live click target");
            F("_hiddenByFullscreen").SetValue(island,false);
            Call("UpdateTargets"); Pump(570);
            Check(IsWindowVisible(glass.Handle)&&island.Root.IsHitTestVisible&&WhitePixels("restored-after-fullscreen",true)>30,
                "fullscreen restoration reuses helper and paints actual front again");
            // The guard must suspend glass even while the HWND itself is visible,
            // without tearing down the native resource or starting a capture.
            island.Root.BeginAnimation(UIElement.OpacityProperty,null);
            island.Root.Opacity=0;
            glass.Place(); Pump(100); glass.Place();
            Check(!IsWindowVisible(glass.Handle)&&glass.Handle==originalGlass,
                "fully transparent front cannot leave an orphan visible glass HWND or resurrect it from a queued layout");
            Call("FadeRootVisible",.82,175d); Pump(350);
            Check(IsWindowVisible(glass.Handle)&&glass.Handle==originalGlass&&WhitePixels("restored-after-hidden-front",true)>30,
                "one bounded visual restoration reuses the same native material and restores real front pixels");
            island.Hide(); Pump(100); glass.Place();
            Check(!IsWindowVisible(glass.Handle),"hidden front never resurrects helper");
            island.Show(); Pump(150); glass.Place(); Pump(100);
            Check(IsWindowVisible(glass.Handle)&&WhitePixels("restored-after-hide",true)>30,
                "show resumes visible front and native helper");
            Check(glass.GpuFrames==0,"stress did not start GPU capture");
            return 0;
        }
        finally
        {
            ((FrameLoop)F("_shapeLoop").GetValue(island)!).Stop();
            glass.Hide(); island.Close(); marker.Close();
        }
    }
}
