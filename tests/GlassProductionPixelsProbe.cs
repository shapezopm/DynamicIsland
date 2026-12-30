using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland;
using WPoint = System.Windows.Point;
using WColor = System.Windows.Media.Color;

sealed partial class WindowProbe
{
    static void Pump(int milliseconds)
    {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(milliseconds)};
        timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
    static int Contrast(System.Drawing.Color a,System.Drawing.Color b)=>Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
    static string Rgb(System.Drawing.Color p)=>$"{p.R:X2}{p.G:X2}{p.B:X2}";
    int GlassProductionPixels()
    {
        if(Environment.GetCommandLineArgs().Contains("--glass-material-matrix"))return GlassMaterialMatrix();
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        double scale=Environment.GetCommandLineArgs().Contains("--max-scale")?1.3:1;
        var work=SystemParameters.WorkArea;
        // Only capture points we own, beneath the mock view. Never capture the desktop.
        var marker=new Window
        {
            Left=work.Left+(work.Width-590)/2,Top=work.Top+75,Width=590,
            Height=Math.Min(work.Height-99,620),WindowStartupLocation=WindowStartupLocation.Manual,
            Topmost=true,ShowInTaskbar=false,ShowActivated=false,
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            IsHitTestVisible=false,Background=System.Windows.Media.Brushes.Red
        };
        bool initialGlass=Settings.Glass;
        bool initialTransparent=Settings.TransparentGlass;
        bool initialLiquid=Settings.LiquidGlass;
        Settings.Glass=true;
        Settings.TransparentGlass=true;
        Settings.LiquidGlass=false;
        var island=window;
        island.Root.Opacity=1;
        surface=PlaylistSurface();   // Already isolated from startup hooks and services.
        surface.ShowActivated=false;
        surface.Topmost=true;
        surface.Left=work.Left+(work.Width-surface.Width)/2;
        surface.Top=marker.Top+12;
        ((Spring)Field("_userScale").GetValue(island)!).Snap(scale);
        ((Spring)Field("_topGap").GetValue(island)!).Snap(2);
        try
        {
            marker.Show();
            surface.Show();
            View("None");
            Method("UpdateTargets").Invoke(island,null);
            Method("SyncGlass").Invoke(island,[false]);
            Console.WriteLine($"System high contrast={SystemParameters.HighContrast}, glass setting={Settings.GlassEnabled}");
            Pump(550);
            var expectedRed=WColor.FromRgb(236,53,48);
            var expectedBlue=WColor.FromRgb(42,95,232);
            var (compactRed,compactBlue)=Pair("compact");
            Check(Contrast(compactRed,compactBlue)>70,"production compact overlay transmits real backdrop change after startup");
            View("Look");
            Pump(850);
            Method("GlassRow_Click").Invoke(island,[island,new RoutedEventArgs()]);
            Pump(550);
            var (lookRed,lookBlue)=Pair("appearance");
            if(Environment.GetCommandLineArgs().Contains("--capture-glass-legacy"))
            {
                var old=new Glass(surface);
                try
                {
                    old.Show();
                    if(old.IsOn)
                    {
                        var origin=surface.PointToScreen(new WPoint(0,0));
                        var shape=island.Body.PillInside;
                        var left=island.Body.PointToScreen(shape.Box.TopLeft);
                        var right=island.Body.PointToScreen(shape.Box.BottomRight);
                        var local=new Rect(new WPoint(left.X-origin.X,left.Y-origin.Y),new WPoint(right.X-origin.X,right.Y-origin.Y));
                        old.Cut((local,shape.Radius*scale*VisualTreeHelper.GetDpi(surface).DpiScaleY),
                            (Rect.Empty,0),(Rect.Empty,0),(Rect.Empty,0),Matrix.Identity);
                        var (beforeRed,beforeBlue)=Pair("legacy-host");
                        Console.WriteLine($"Legacy host under the actual appearance: response={Contrast(beforeRed,beforeBlue)}, current response={Contrast(lookRed,lookBlue)}.");
                    }
                }
                finally{old.Hide();}
            }
            Check(Contrast(lookRed,lookBlue)>70,"production Appearance overlay transmits real backdrop change");
            var tiles=island.GlassStrip.Children.OfType<RadioButton>().ToArray();
            Check(tiles.Length==3&&tiles[2].IsChecked==true,"existing Appearance controls show saved Transparent selected");
            Method("GlassTile_Click").Invoke(island,[tiles[2],new RoutedEventArgs()]);
            Pump(350);
            Check(!Settings.Glass&&!Settings.TransparentGlass,"clicking selected tile uses the normal Off path");
            var (offRed,offBlue)=Pair("appearance-off");
            Check(Contrast(offRed,offBlue)<6,"Off renders an opaque body");
            Method("GlassTile_Click").Invoke(island,[tiles[2],new RoutedEventArgs()]);
            Pump(650);
            var (backRed,backBlue)=Pair("appearance-reenabled");
            Check(Settings.Glass&&Settings.TransparentGlass&&!Settings.LiquidGlass&&tiles[2].IsChecked==true&&Contrast(backRed,backBlue)>70,
                "same Transparent tile restores both selection and visible backdrop");
            View("None");
            Pump(800);
            var (lastRed,lastBlue)=Pair("compact-return");
            Check(Contrast(lastRed,lastBlue)>70,"closing Appearance preserves visible glass in compact");
            return 0;

            void Check(bool success,string message)
            {
                if(!success)throw new Exception(message);
                Console.WriteLine("OK "+message);
            }
            void View(string mode)=>Method("ShowPanel").Invoke(island,[Enum.Parse(Field("_panel").FieldType,mode)]);
            (System.Drawing.Color,System.Drawing.Color) Pair(string name)=>
                (Sample(name+"-red",expectedRed),Sample(name+"-blue",expectedBlue));
            System.Drawing.Color Pixel(WPoint point)
            {
                using var bmp=new Bitmap(1,1);
                using(var g=System.Drawing.Graphics.FromImage(bmp))
                    g.CopyFromScreen((int)Math.Round(point.X),(int)Math.Round(point.Y),0,0,bmp.Size,CopyPixelOperation.SourceCopy);
                return bmp.GetPixel(0,0);
            }
            System.Drawing.Color Sample(string stage,WColor scene)
            {
                marker.Background=new SolidColorBrush(scene);
                Pump(170);
                var p=island.Body.PillInside.Box;
                if(p.IsEmpty||p.Width<15||p.Height<8)throw new Exception($"Missing production pill: {stage}");
                var outside=marker.PointToScreen(new WPoint(12,9));
                var inner=island.Body.PointToScreen(new WPoint(p.Left+p.Width*.5,p.Top+Math.Min(8,p.Height*.32)));
                var e=Pixel(outside);var i=Pixel(inner);
                if(Contrast(e,System.Drawing.Color.FromArgb(scene.R,scene.G,scene.B))>20)
                    throw new Exception($"Synthetic scene not visible at controlled edge: {stage}, {Rgb(e)}");
                Console.WriteLine($"{stage} synthetic=#{Rgb(e)} actual=#{Rgb(i)}");
                if(Environment.GetCommandLineArgs().Contains("--capture-glass-pixels") && (stage=="appearance-red"||stage=="appearance-blue"||stage=="appearance-off-red"||stage=="legacy-host-red"))
                {
                    var q=island.Body.PointToScreen(p.TopLeft);
                    var z=island.Body.PointToScreen(p.BottomRight);
                    var tl=marker.PointToScreen(new WPoint(3,3));
                    var br=marker.PointToScreen(new WPoint(marker.ActualWidth-3,marker.ActualHeight-3));
                    var l=Math.Max(q.X-12,tl.X);
                    var t=Math.Max(q.Y-10,tl.Y);
                    var r=Math.Min(z.X+12,br.X);
                    var b=Math.Min(z.Y+10,br.Y);
                    using var bmp=new Bitmap((int)Math.Floor(r-l),(int)Math.Floor(b-t));
                    using(var g=System.Drawing.Graphics.FromImage(bmp))g.CopyFromScreen((int)Math.Ceiling(l),(int)Math.Ceiling(t),0,0,bmp.Size);
                    const string dir="out/GlassVisiblePixelsQA";
                    Directory.CreateDirectory(dir);
                    bmp.Save(Path.Combine(dir,$"production-{stage}-{scale:F1}.png"),System.Drawing.Imaging.ImageFormat.Png);
                }
                return i;
            }
        }
        finally
        {
            surface.Close();marker.Close();
            Settings.Glass=initialGlass;
            Settings.TransparentGlass=initialTransparent;
            Settings.LiquidGlass=initialLiquid;
        }
    }
}
