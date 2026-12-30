using System.Drawing;
using Brushes = System.Windows.Media.Brushes;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland;
using WColor = System.Windows.Media.Color;
using WPoint = System.Windows.Point;

static class GlassVisiblePixelsProbe
{
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref Margins margins);
    [StructLayout(LayoutKind.Sequential)] struct Margins { public int Left, Right, Top, Bottom; }
    [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW")] static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW")] static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int width,int height,uint flags);
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus status);
    [StructLayout(LayoutKind.Sequential)] struct PowerStatus
    {
        public byte Ac, Battery, Percent, Saver;
        public uint Life, Full;
    }
    static void Pump(int milliseconds)
    {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
    static Window Create(double x,double y,double width,double height,System.Windows.Media.Brush b) => new()
    {
        Left=x,Top=y,Width=width,Height=height,WindowStartupLocation=WindowStartupLocation.Manual,
        Topmost=true,ShowInTaskbar=false,ShowActivated=false,WindowStyle=WindowStyle.None,
        ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=b,IsHitTestVisible=false,
    };
    static int Contrast(System.Drawing.Color a,System.Drawing.Color b)=>Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
    static string Rgb(System.Drawing.Color p)=>$"{p.R:X2}{p.G:X2}{p.B:X2}";

    internal static int Run()
    {
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        if(GetSystemPowerStatus(out var power))
            Console.WriteLine($"Power: AC={power.Ac}, Battery={power.Percent}, saver={power.Saver}; Remote={SystemParameters.IsRemoteSession}");
        double scale=Environment.GetCommandLineArgs().Contains("--max-scale")?1.3:1;
        var work=SystemParameters.WorkArea;
        double w=388*scale,h=128*scale,x=work.Right-w-44,y=work.Bottom-h-54;
        var p=new Rect(48*scale,25*scale,292*scale,78*scale);
        var marker=Create(x,y,w,h,Brushes.Red);
        var front=Create(x,y,w,h,Brushes.Transparent);
        var fill=new System.Windows.Shapes.Rectangle
        {
            Width=p.Width,Height=p.Height,RadiusX=21*scale,RadiusY=21*scale,
            Fill=new SolidColorBrush(GlassSession.TransparentColor),
            IsHitTestVisible=false,
        };
        var canvas=new Canvas();
        Canvas.SetLeft(fill,p.X);Canvas.SetTop(fill,p.Y);
        canvas.Children.Add(fill);
        front.Content=canvas;
        marker.Show();front.Show();
        var glass=new Glass(front);

        try
        {
            Pump(200);
            var expectedRed=WColor.FromRgb(236,53,48);
            var expectedBlue=WColor.FromRgb(42,95,232);
            bool save=Environment.GetCommandLineArgs().Contains("--capture-glass-pixels");
            System.Drawing.Color Sample(string stage,WColor scene)
            {
                marker.Background=new SolidColorBrush(scene);
                Pump(170);
                DwmFlush();
                var origin=front.PointToScreen(new WPoint(0,0));
                var edge=front.PointToScreen(new WPoint(14*scale,14*scale));
                var center=front.PointToScreen(new WPoint(p.X+p.Width/2,p.Y+p.Height/2));
                System.Drawing.Color Pixel(WPoint point)
                {
                    using var bmp=new Bitmap(1,1);
                    using(var g=System.Drawing.Graphics.FromImage(bmp))
                        g.CopyFromScreen((int)Math.Round(point.X),(int)Math.Round(point.Y),0,0,bmp.Size,CopyPixelOperation.SourceCopy);
                    return bmp.GetPixel(0,0);
                }
                var e=Pixel(edge);var i=Pixel(center);
                if(Contrast(e,System.Drawing.Color.FromArgb(scene.R,scene.G,scene.B))>20)
                    throw new InvalidOperationException($"Synthetic window occluded: {stage} edge {Rgb(e)}");
                Console.WriteLine($"{stage} outer=#{Rgb(e)} glass=#{Rgb(i)}");
                if(save)
                {
                    var end=front.PointToScreen(new WPoint(w-10,h-10));
                    var start=front.PointToScreen(new WPoint(10,10));
                    using var bmp=new Bitmap((int)Math.Floor(end.X-start.X),(int)Math.Floor(end.Y-start.Y));
                    using(var g=System.Drawing.Graphics.FromImage(bmp))
                        g.CopyFromScreen((int)Math.Ceiling(start.X),(int)Math.Ceiling(start.Y),0,0,bmp.Size,CopyPixelOperation.SourceCopy);
                    const string dir="out/GlassVisiblePixelsQA";
                    Directory.CreateDirectory(dir);
                    bmp.Save(Path.Combine(dir,$"{stage}-{scale:F1}.png"),System.Drawing.Imaging.ImageFormat.Png);
                }
                return i;
            }
            var underlyingRed=Sample("transparent-without-host-red",expectedRed);
            var underlyingBlue=Sample("transparent-without-host-blue",expectedBlue);
            if(Contrast(underlyingRed,underlyingBlue)<80)throw new Exception("Controlled backdrop isn't visible through the test tint.");
            glass.Show();
            if(!glass.IsOn)throw new Exception("Native composition layer did not attach.");
            var d=VisualTreeHelper.GetDpi(front);
            var toPixels=new Matrix(d.DpiScaleX,0,0,d.DpiScaleY,0,0);
            glass.Cut((p,21*scale),(Rect.Empty,0),(Rect.Empty,0),(Rect.Empty,0),toPixels);
            var commit=glass.ConfirmCommitAsync(CancellationToken.None);
            for(int i=0;i<60&&!commit.IsCompleted;i++)Pump(25);
            if(!commit.IsCompleted||!commit.GetAwaiter().GetResult())throw new Exception("Native commit incomplete.");
            var nativeRed=Sample("native-host-red",expectedRed);
            var nativeBlue=Sample("native-host-blue",expectedBlue);
            int nativeResponse=Contrast(nativeRed,nativeBlue);
            Console.WriteLine($"Native response {nativeResponse}; untreated response {Contrast(underlyingRed,underlyingBlue)}.");
            if(Environment.GetCommandLineArgs().Contains("--probe-native-styles"))
            {
                var old=GetWindowLongPtr(glass.Handle,-20);
                var result=SetWindowLongPtr(glass.Handle,-20,old & ~0x80000);
                _=SetWindowPos(glass.Handle,0,0,0,0,0,0x37);
                glass.Place();
                Console.WriteLine($"No-layered prev={result:X}, now={GetWindowLongPtr(glass.Handle,-20):X}");
                var flatRed=Sample("without-layered-red",expectedRed);
                var flatBlue=Sample("without-layered-blue",expectedBlue);
                Console.WriteLine($"No-layered response {Contrast(flatRed,flatBlue)}");
                var m=new Margins{Left=-1,Right=-1,Top=-1,Bottom=-1};
                Console.WriteLine($"DwmExtendFrameIntoClientArea HRESULT=0x{DwmExtendFrameIntoClientArea(glass.Handle, ref m):X8}");
                var frameRed=Sample("extended-frame-red",expectedRed);
                var frameBlue=Sample("extended-frame-blue",expectedBlue);
                Console.WriteLine($"No-layered+frame response {Contrast(frameRed,frameBlue)}");
            }
            glass.Hide();
            fill.Fill=Brushes.Black;
            var opaqueRed=Sample("opaque-red",expectedRed);
            var opaqueBlue=Sample("opaque-blue",expectedBlue);
            if(Contrast(opaqueRed,opaqueBlue)>3)throw new Exception("Opaque negative control leaked.");
            if(nativeResponse<12)
                Console.WriteLine("DIAGNOSIS: attached native host does not show real background content.");
            else
                Console.WriteLine("DIAGNOSIS: native host reflects real background content.");
            return 0;
        }
        finally{glass.Hide();front.Close();marker.Close();}
    }
}
