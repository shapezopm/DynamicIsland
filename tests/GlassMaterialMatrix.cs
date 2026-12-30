using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland;
using WPoint = System.Windows.Point;
using WColor = System.Windows.Media.Color;

sealed partial class WindowProbe
{
    [DllImport("dwmapi.dll", EntryPoint="DwmFlush")] static extern int FlushMaterialDwm();
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(nint hwnd,uint affinity);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(nint hwnd,out uint affinity);
    delegate void PauseMaterialGpu(nint instance,int pause);
    [DllImport("user32.dll")] static extern bool DeregisterShellHookWindow(nint hwnd);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]
    static extern nint GetWindowLongForTest(nint hwnd,int index);
    int GlassMaterialMatrix()
    {
        RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        var args=Environment.GetCommandLineArgs();
        bool measureOnly=args.Contains("--measure-only");
        bool archiveHost=args.Contains("--archive-host");
        bool manualGpu=args.Contains("--matrix-manual-gpu");
        bool save=args.Contains("--capture-glass-pixels");
        double scale=args.Contains("--max-scale")?1.30:1;
        var work=SystemParameters.WorkArea;
        var marker=new Window
        {
            Left=work.Left+(work.Width-620)/2, Top=work.Top+75, Width=620,
            Height=Math.Min(work.Height-99,620), WindowStartupLocation=WindowStartupLocation.Manual,
            Topmost=true,ShowInTaskbar=false,ShowActivated=false,
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,IsHitTestVisible=false,
        };
        var artwork=new Canvas();
        marker.Content=artwork;
        Settings.Glass=false;Settings.TransparentGlass=false;Settings.LiquidGlass=false;
        var island=window;
        island.Root.Opacity=1;
        surface=island;
        surface.ShowActivated=false;
        surface.Topmost=true;
        surface.Left=work.Left+(work.Width-surface.Width)/2;
        surface.Top=marker.Top+34;
        ((Spring)Field("_userScale").GetValue(island)!).Snap(scale);
        ((Spring)Field("_topGap").GetValue(island)!).Snap(2);
        var glass=(Glass)Field("_glass").GetValue(island)!;
        try
        {
            Scene(0);
            nint hwnd=new WindowInteropHelper(surface).EnsureHandle();
            foreach(var name in new[]{"_spacePlaybackHook","_clipboardShelfCapture"})
            {
                (Field(name).GetValue(island) as IDisposable)?.Dispose();
                Field(name).SetValue(island,null);
            }
            DeregisterShellHookWindow(hwnd);
            marker.Show();surface.Show();
            View("None");
            Method("UpdateTargets").Invoke(island,null);
            Method("SyncGlass").Invoke(island,[false]);
            Pump(550);
            View("Look");
            Pump(800);
            Method("GlassRow_Click").Invoke(island,[island,new RoutedEventArgs()]);
            Pump(450);
            var tiles=island.GlassStrip.Children.OfType<RadioButton>().ToArray();
            if(tiles.Length!=3)throw new Exception("Glass selection changed unexpectedly.");
            var names=new[]{"Ordinary","Liquid","Transparent"};
            var measures=new List<MaterialMeasure>();
            Check(Measure("off",save).Broad<4,"off blocks the synthetic background");
            for(int i=0;i<tiles.Length;i++)
            {
                Pick(i);
                Check(Settings.Glass&&Settings.TransparentGlass==(i==2)&&Settings.LiquidGlass==(i==1)&&tiles[i].IsChecked==true,
                    names[i]+" is selected by the real Appearance control");
                var m=Measure(names[i],save);
                measures.Add(m);
                RequireVisibleBlur(m, names[i]);
            }
            for(int i=0;i<measures.Count;i++)
            for(int j=i+1;j<measures.Count;j++)
                Check(measures[i].Dark.Zip(measures[j].Dark,(x,y)=>Math.Abs(x-y)).Average()>1.4 ||
                    Math.Abs(measures[i].Broad-measures[j].Broad)>3,
                    names[i]+" versus "+names[j]+" have distinct live pixel tones/transmission");
            Pick(2); // Reselect active tile using its normal Off behavior.
            Check(!Settings.Glass&&Measure("off-again",false).Broad<4,"reselecting active tile removes backdrop");
            Pick(2);
            RequireVisibleBlur(Measure("reenabled",false),"backdrop works when turned back on");
            View("None");Pump(800);
            Console.WriteLine("Compact HWND affinity and GPU frames: "+glass.GpuFrames);
            RequireVisibleBlur(Measure("compact-return",save),"compact is visibly blurred after leaving Appearance");
            View("Look");Pump(110);View("None");Pump(100);View("Look");Pump(800);
            RequireVisibleBlur(Measure("rapid-reopen",false),"rapid page morphs preserve material");
            var overlay=new Window { Width=45,Height=35,Left=surface.Left+40,Top=surface.Top+20,
                Topmost=true,ShowInTaskbar=false,ShowActivated=false,WindowStyle=WindowStyle.None };
            try
            {
                overlay.Show();
                var guest=new WindowInteropHelper(overlay).Handle;
                var back=glass.Handle;
                var active=Native.ForegroundWindow;
                for(int pass=0;pass<5;pass++)
                {
                    Native.PutBehind(guest,hwnd);
                    Check(!Native.BackdropPaired(back,hwnd),"detect intervening topmost window");
                    Native.KeepOnTop(hwnd);
                    glass.Place();
                    Check(glass.Handle==back && Native.BackdropPaired(back,hwnd),"repair glass pair without restarting compositor");
                }
                Check(active==Native.ForegroundWindow,"glass repair preserves keyboard focus");
            }
            finally { overlay.Close(); }
            RequireVisibleBlur(Measure("after-switch",false),"blur remains after repeated topmost changes");
            if(!manualGpu)
            {
                double original=surface.Left;
                surface.Left=work.Left-120;
                Pump(100);glass.Place();Pump(700);
                Check(glass.IsOn && glass.GpuFrames==0,"native glass with partially offscreen host");
                surface.Left=original;Pump(120);glass.Place();Pump(550);
                bool fullscreen=Settings.HideFullscreen;
                Native.IgnoreFullscreenClicks(Handle,true);
                Check((GetWindowLongForTest(Handle,-20).ToInt64()&32)!=0,"hidden window passes clicks");
                Native.IgnoreFullscreenClicks(Handle,false);
                Check((GetWindowLongForTest(Handle,-20).ToInt64()&32)==0,"visible window receives clicks");
                Check(GetWindowDisplayAffinity(Handle,out var state) && state==0 &&
                    GetWindowDisplayAffinity(glass.Handle,out var backState) && backState==0 &&
                    Settings.HideFullscreen==fullscreen,"both windows allow capture independently of fullscreen");
            }
            glass.Hide();surface.Hide();
            Scene(3);Pump(650);FlushMaterialDwm();
            var hidden=Capture(marker.PointToScreen(new WPoint(225,50)),120,1);
            Check(hidden[0].G>185&&hidden[0].R<90,"no tint or orphan glass remains over the test scene once the overlay is hidden");
            return 0;

            void Pick(int option)
            {
                Method("GlassTile_Click").Invoke(island,[tiles[option],new RoutedEventArgs()]);
                if(archiveHost)
                {
                    if(Settings.Glass)
                    {
                        glass.Hide();glass.Show();
                        island.Body.Thin(true,TimeSpan.Zero,()=>{});
                    }
                    else glass.Hide();
                }
                if(manualGpu)
                {
                    if(Settings.Glass)
                    {
                        glass.Show();
                        glass.Gpu(13.7);
                        island.Body.Thin(true,TimeSpan.Zero,()=>{});
                    }
                    else glass.Hide();
                }
                Pump(540);
            }
            void View(string mode)=>Method("ShowPanel").Invoke(island,[Enum.Parse(Field("_panel").FieldType,mode)]);
            void Check(bool success,string detail)
            {
                Console.WriteLine((success?"OK ":measureOnly?"BASELINE FAIL ":"FAIL ")+detail);
                if(!success&&!measureOnly)throw new Exception(detail);
            }
            void RequireVisibleBlur(MaterialMeasure m,string detail)
            {
                Check(m.Broad>23,detail+": follows big background regions");
                Check(m.Broad>23&&m.Fine/m.Broad<.44,detail+": removes fine high-contrast detail rather than only darkening");
            }
            MaterialMeasure Measure(string stage,bool screenshot)
            {
                var p=island.Body.PillInside.Box;
                if(p.IsEmpty||p.Width<38||p.Height<14)throw new Exception($"Missing production pill: {stage}");
                var row=island.Body.PointToScreen(new WPoint(p.Left+p.Width*.21,p.Top+Math.Min(8,p.Height*.32)));
                var end=island.Body.PointToScreen(new WPoint(p.Left+p.Width*.79,p.Top+Math.Min(8,p.Height*.32)));
                int width=(int)Math.Max(24,Math.Floor(end.X-row.X));
                var rectTop=marker.PointToScreen(new WPoint(2,2));
                var rectBottom=marker.PointToScreen(new WPoint(marker.ActualWidth-2,marker.ActualHeight-2));
                if(row.X<rectTop.X||row.Y<rectTop.Y||end.X>=rectBottom.X||end.Y>=rectBottom.Y)
                    throw new Exception($"Synthetic render out of safe bounds: {stage}");
                var dark=Shot(0);
                var bright=Shot(1);
                var stripesA=Shot(2);
                var stripesB=Shot(4);
                var broad=BrightnessDifference(dark,bright);
                var fine=BrightnessDifference(stripesA,stripesB);
                var avg=new[]{dark.Average(c=>c.R),dark.Average(c=>c.G),dark.Average(c=>c.B)};
                Console.WriteLine(System.FormattableString.Invariant($"{stage} broad={broad:F2} fine={fine:F2} ratio={fine/Math.Max(.01,broad):F3} dark=({avg[0]:F2},{avg[1]:F2},{avg[2]:F2})"));
                if(screenshot)
                {
                    Scene(5);Pump(550);FlushMaterialDwm();
                    using var restore=AllowFixtureReadback();
                    var tl=island.Body.PointToScreen(p.TopLeft);
                    var br=island.Body.PointToScreen(p.BottomRight);
                    var a=new WPoint(Math.Max(rectTop.X,tl.X-15),Math.Max(rectTop.Y,tl.Y-15));
                    var b=new WPoint(Math.Min(rectBottom.X,br.X+15),Math.Min(rectBottom.Y,br.Y+15));
                    const string path="out/GlassMaterialQA";
                    Directory.CreateDirectory(path);
                    using var bmp=new Bitmap((int)Math.Floor(b.X-a.X),(int)Math.Floor(b.Y-a.Y));
                    using (var g=System.Drawing.Graphics.FromImage(bmp))g.CopyFromScreen((int)Math.Ceiling(a.X),(int)Math.Ceiling(a.Y),0,0,bmp.Size);
                    bmp.Save(Path.Combine(path,System.FormattableString.Invariant($"{(archiveHost?"tag-host":"candidate")}-{stage}-{scale:F2}.png")),System.Drawing.Imaging.ImageFormat.Png);
                }
                return new(broad,fine,avg);
                System.Drawing.Color[] Shot(int background)
                {
                    Scene(background);Pump(380);FlushMaterialDwm();
                    // Luma patches outside the overlay detect mistakes such as other windows occluding the fixture.
                    TestSceneGuard(background);
                    using var restore=AllowFixtureReadback();
                    return Capture(row,width,3);
                }
            }
            IDisposable? AllowFixtureReadback()
            {
                var front=Handle;var back=glass.Handle;
                if(back==0 || !GetWindowDisplayAffinity(front,out uint fa) ||
                    (!GetWindowDisplayAffinity(back,out uint ba)) || (fa==0 && ba==0))return null;
                const BindingFlags field=BindingFlags.Instance|BindingFlags.NonPublic;
                if(typeof(Glass).GetField("gpu",field)?.GetValue(glass) is not {} renderer)
                    throw new Exception("Test window capture exclusion is active without a known isolated GPU source.");
                nint instance=(nint)typeof(GpuGlass).GetField("instance",field)!.GetValue(renderer)!;
                nint lib=(nint)typeof(GpuGlass).GetField("lib",field)!.GetValue(renderer)!;
                if(instance==0||lib==0 || glass.GpuFrames<=0)throw new Exception("No live synthetic GPU acquisition yet.");
                var pause=Marshal.GetDelegateForFunctionPointer<PauseMaterialGpu>(NativeLibrary.GetExport(lib,"GlassPause"));
                pause(instance,1);
                Pump(120);
                var reset=new RestoreMaterial(()=>{SetWindowDisplayAffinity(front,fa);SetWindowDisplayAffinity(back,ba);FlushMaterialDwm();pause(instance,0);});
                if(!SetWindowDisplayAffinity(front,0)||!SetWindowDisplayAffinity(back,0))
                {
                    reset.Dispose();throw new Exception("Could not temporarily take pixels of the test-only overlay.");
                }
                Pump(140);
                FlushMaterialDwm();
                return reset;
            }
            void TestSceneGuard(int background)
            {
                if(background is not (0 or 1))return;
                var c=Capture(marker.PointToScreen(new WPoint(12,14)),1,1)[0];
                int expected=background==0?32:222;
                if(Math.Abs(c.G-expected)>10)throw new Exception("Synthetic glass marker was obscured.");
            }
        }
        finally
        {
            glass.Hide();surface.Close();marker.Close();
        }
        void Scene(int kind)
        {
            artwork.Children.Clear();
            if(kind is 0 or 1 or 3)
            {
                byte c=kind==0?(byte)32:(byte)222;
                marker.Background=new SolidColorBrush(kind==3?WColor.FromRgb(58,219,98):WColor.FromRgb(c,c,c));
                return;
            }
            if(kind==5)
            {
                marker.Background=new SolidColorBrush(WColor.FromRgb(239,54,47));
                for(int x=0;x<620;x+=5)
                {
                    var color=x<310?WColor.FromRgb(253,153,119):WColor.FromRgb(57,163,254);
                    Block(x,0,x<310?2:5,620,x<310?color:WColor.FromRgb(29,82,239));
                    if(x>=310)Block(x,0,2,620,color);
                }
                for(int y=10;y<620;y+=25)Block(155,y,300,1.5,WColor.FromRgb(234,244,238));
                return;
            }
            marker.Background=new SolidColorBrush(kind==2?WColor.FromRgb(32,32,32):WColor.FromRgb(222,222,222));
            var bars=kind==2?WColor.FromRgb(222,222,222):WColor.FromRgb(32,32,32);
            for(int x=0;x<620;x+=8)Block(x,0,4,620,bars);
        }
        void Block(double x,double y,double w,double h,WColor color)
        {
            var r=new System.Windows.Shapes.Rectangle{Width=w,Height=h,Fill=new SolidColorBrush(color),SnapsToDevicePixels=true};
            Canvas.SetLeft(r,x);Canvas.SetTop(r,y);artwork.Children.Add(r);
        }
        static System.Drawing.Color[] Capture(WPoint point,int width,int height)
        {
            using var bmp=new Bitmap(width,height);
            using(var g=System.Drawing.Graphics.FromImage(bmp))
                g.CopyFromScreen((int)Math.Round(point.X),(int)Math.Round(point.Y),0,0,bmp.Size);
            var colors=new System.Drawing.Color[width*height];
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)colors[y*width+x]=bmp.GetPixel(x,y);
            return colors;
        }
        static double BrightnessDifference(System.Drawing.Color[] a,System.Drawing.Color[] b)=>
            a.Zip(b,(x,y)=>Math.Abs(.2126*(x.R-y.R)+.7152*(x.G-y.G)+.0722*(x.B-y.B))).Average();
    }
    sealed class RestoreMaterial(Action reset) : IDisposable
    {
        public void Dispose()=>reset();
    }
    readonly record struct MaterialMeasure(double Broad,double Fine,double[] Dark);
}

