using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DynamicIsland;

public partial class MainWindow
{
    internal void ReleaseGpuGlass()=>_glass.Gpu(null);
    internal void LabMode(bool capture)
    {
        _glass.Gpu(null);
        if(capture) _glass.Hide();
        else SyncGlass(false);
        Reshape();
        UpdateTargets();
        RefreshLookPage();
        Body.InvalidateVisual();
    }
    internal void LabBackdrop(double? gpuBlur)
    {
        if (!_glass.IsOn) { _glass.Show(); Reshape(); }
        _glass.Gpu(gpuBlur);
        UpdateTargets();
    }
}

static class GlassSession
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    static Process? lab;
    static MainWindow owner=null!;
    static Goo surface=null!;
    static double[]? values;
    static bool capturing;
    static readonly DispatcherTimer timer=new();
    static readonly Dictionary<Rect,BitmapSource> images=new();
    static readonly HashSet<Rect> bounds=new();
    static BitmapSource? background;
    static Rect screenArea;
    static Optics.Background? cached;
    // Hybrid preset: 88% brightness, 36% tint (#050D13) over the live Windows backdrop.
    internal static readonly Color TransparentColor = Color.FromArgb(111,4,11,16);
    internal static bool NativeGlass => values is {Length:27} a ? a[0] is 8 or 9 :
        Settings.GlassEnabled && Settings.TransparentGlass;
    static SolidColorBrush? nativeTint;
    static Pen? rim;
    static Pen? MakeRim(double[] a)
    {
        if (a[12] <= 0) return null;
        var light = Color.FromArgb((byte)Math.Clamp(a[12]*1.275,0,255),255,255,255);
        var pen = new Pen(new LinearGradientBrush(light, Colors.Transparent, a[13]), 1.5);
        pen.Freeze();
        return pen;
    }

    // Old shader output: background * brightness * (1 - tint) + RGB * tint.
    // At neutral saturation this is a single alpha blend over the live DWM brush.
    internal static SolidColorBrush MakeTint(double[] a)
    {
        double tint=a[8]/100;
        double alpha=1-(1-tint)*a[7]/100*(1-a[22]/200);
        byte Channel(double value)=>(byte)Math.Clamp(Math.Round(value*tint/Math.Max(alpha,1e-6)),0,255);
        var brush=new SolidColorBrush(Color.FromArgb((byte)Math.Round(255*Math.Clamp(alpha,0,1)),
            Channel(a[9]),Channel(a[10]),Channel(a[11])));
        brush.Freeze();
        return brush;
    }
    static Rect[] sampledBoxes=[];
    static long changedAt;
    static double lensOpacity;

    // Keep a single sampling grid fixed to the monitor throughout a morph.
    static Rect CaptureArea(Rect content, DpiScale dpi)
    {
        var monitor=System.Windows.Forms.Screen.FromHandle(Handle).Bounds;
        var center=owner.PointToScreen(new Point(owner.ActualWidth/2,0));
        int step=Optics.SampleStep(values![4]);
        double gridX=step*dpi.DpiScaleX,gridY=step*dpi.DpiScaleY;
        double left=Math.Min(center.X-300*dpi.DpiScaleX,content.Left-48*dpi.DpiScaleX);
        double right=Math.Max(center.X+300*dpi.DpiScaleX,content.Right+48*dpi.DpiScaleX);
        double top=Math.Min(center.Y-48*dpi.DpiScaleY,content.Top-48*dpi.DpiScaleY);
        double bottom=Math.Max(center.Y+560*dpi.DpiScaleY,content.Bottom+48*dpi.DpiScaleY);
        double x=Math.Max(monitor.Left,monitor.Left+Math.Floor((left-monitor.Left)/gridX)*gridX);
        double y=Math.Max(monitor.Top,monitor.Top+Math.Floor((top-monitor.Top)/gridY)*gridY);
        return new Rect(Math.Round(x),Math.Round(y),
            Math.Max(1,Math.Min(monitor.Right-Math.Round(x),Math.Round(Math.Ceiling((right-x)/gridX)*gridX))),
            Math.Max(1,Math.Min(monitor.Bottom-Math.Round(y),Math.Round(Math.Ceiling((bottom-y)/gridY)*gridY))));
    }
    static bool busy;
    static int stillFrames;
    public static void BeginFrame(Goo body)
    {
        if(body==surface)bounds.Clear();
    }

    // Align lens pixels with the desktop texture, including fractional DPI and odd widths.
    static Rect TextureBox(Rect b,Rect area,int width,int height)
    {
        double sx=width/area.Width,sy=height/area.Height;
        return new Rect(new Point(Math.Floor((b.Left-area.Left)*sx),Math.Floor((b.Top-area.Top)*sy)),
            new Point(Math.Ceiling((b.Right-area.Left)*sx),Math.Ceiling((b.Bottom-area.Top)*sy)));
    }

    static Rect ScreenBox(Rect box)=>new(surface.PointToScreen(box.TopLeft),surface.PointToScreen(box.BottomRight));
    static Rect LocalBox(Rect box)=>new(surface.PointFromScreen(box.TopLeft),surface.PointFromScreen(box.BottomRight));
    static int revision;

    public static bool Active=>lab!=null;
    internal static void NotifyFallback()
    {
        try{lab?.StandardInput.WriteLine("fallback");}
        catch(IOException){ }
        catch(InvalidOperationException){ }
    }
    internal static double[]? Preview=>values;
    static IntPtr Handle=>new System.Windows.Interop.WindowInteropHelper(owner).Handle;
    static GlassSession()=>timer.Tick+=(_,_)=>Render();
    public static void Open(MainWindow window,Goo body)
    {
        if(lab!=null){lab.Refresh();SetForegroundWindow(lab.MainWindowHandle);return;}
        owner=window; surface=body;
        try{
            // Single-file extraction redirects BaseDirectory to a temporary directory.
            var root = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
            var path = Path.Combine(root, "GlassLab", "GlassLab.exe");
            if (!File.Exists(path))
                path = Path.Combine(AppContext.BaseDirectory, "GlassLab", "GlassLab.exe");
            var child=new Process{StartInfo=new ProcessStartInfo(path,Environment.ProcessId.ToString()){
                WorkingDirectory=Path.GetDirectoryName(path)!,
                UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,CreateNoWindow=true},EnableRaisingEvents=true};
            child.Exited+=(_,_)=>window.Dispatcher.BeginInvoke(new Action(()=>{if(child==lab)Stop();child.Dispose();}));
            child.OutputDataReceived+=(_,e)=>{
                if(e.Data is not string line)return;
                window.Dispatcher.BeginInvoke(new Action(()=>{
                    if(child!=lab)return;
                    try{if(JsonSerializer.Deserialize<double[]>(line) is {Length:27} a)Apply(a);}
                    catch(JsonException ex){App.Log(ex);}
                }));
            };
            child.Start(); lab=child; child.BeginOutputReadLine();
        }catch(Exception ex){App.Log(ex);Stop();MessageBox.Show(IslandLocale.T("settings.glassGenericError", "Не удалось запустить захват фона."),"Glass Lab");}
    }
    static void Apply(double[] a)
    {
        sampledBoxes=[];lensOpacity=0;stillFrames=0;cached=null;values=a;revision++;timer.Stop();
        foreach(System.Windows.Controls.RadioButton tile in owner.GlassStrip.Children)
            if(tile.Content is GlassPreview preview)preview.InvalidateVisual();
        nativeTint=NativeGlass?MakeTint(a):null;
        rim=NativeGlass?MakeRim(a):null;
        bool needsCapture=a[0]!=6 && !NativeGlass;
        if(needsCapture)owner.ReleaseGpuGlass();
        if(needsCapture!=capturing){
            capturing=needsCapture;
            if(!SetWindowDisplayAffinity(Handle,capturing?0x11u:0)){
                Stop();MessageBox.Show(IslandLocale.T("settings.glassCaptureError", "Не удалось исключить остров из захвата фона."),"Glass Lab");return;
            }
            background=null;images.Clear();owner.LabMode(capturing);
        }
        if(!capturing)owner.LabBackdrop(a[0]==9?a[4]:null);
        surface.InvalidateVisual();
        if(capturing){timer.Interval=TimeSpan.FromMilliseconds(Math.Max(16,a[21]));timer.Start();}
    }
    public static void Stop()
    {
        if(lab==null)return;
        var child=lab;lab=null;
        if(!child.HasExited && !child.CloseMainWindow())child.Kill();
        nativeTint=null;revision++;timer.Stop();values=null;cached=null;background=null;bounds.Clear();images.Clear();
        if(capturing)SetWindowDisplayAffinity(Handle,0);
        capturing=false;owner.LabMode(false);
        foreach(System.Windows.Controls.RadioButton tile in owner.GlassStrip.Children)
            if(tile.Content is GlassPreview preview)preview.InvalidateVisual();
    }
    public static bool Draw(DrawingContext dc,Geometry g,Goo body)
    {
        if(values is not {} a || body!=surface)return false;
        Rect b=g.Bounds;
        if(b.Width<1||b.Height<1)return false;
        if(nativeTint!=null){
            dc.DrawGeometry(nativeTint,rim,g);
            return true;
        }
        if(a[26]>0){
            var outer=new Rect(b.X-40,b.Y-40,b.Width+80,b.Height+80);
            var outside=new GeometryGroup { FillRule=FillRule.EvenOdd };
            outside.Children.Add(new RectangleGeometry(outer));
            outside.Children.Add(g);
            dc.PushClip(outside);
            dc.PushTransform(new TranslateTransform(a[24],a[25]));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(a[26]*2.55),0,0,0)),null,g);
            dc.Pop();
            dc.Pop();
        }
        if(capturing){
            bounds.Add(b);
            dc.PushClip(g);
            // Always reveal the same screen pixels as the clip expands.
            var screen=ScreenBox(b);
            if(!images.TryGetValue(screen,out var image)){
                changedAt=Environment.TickCount64;
                lensOpacity=0;
            }
            if(background!=null)dc.DrawImage(background,LocalBox(screenArea));
            if(image!=null && background!=null && image!=background && lensOpacity>0){
                var tex=TextureBox(screen,screenArea,background.PixelWidth,background.PixelHeight);
                double sx=screenArea.Width/background.PixelWidth,sy=screenArea.Height/background.PixelHeight;
                var aligned=new Rect(screenArea.Left+tex.X*sx,screenArea.Top+tex.Y*sy,tex.Width*sx,tex.Height*sy);
                dc.PushOpacity(lensOpacity);
                dc.DrawImage(image,LocalBox(aligned));
                dc.Pop();
            }
            // Edge tint belongs to the current shape, even between desktop captures.
            if(a[20]>0){
                var edge=new SolidColorBrush(Color.FromArgb((byte)(a[20]*2.55),0,0,0));
                dc.DrawGeometry(null,new Pen(edge,2),g);
            }
            dc.Pop();
        }
        else dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)Math.Min(255,a[8]*2.55+a[22]),(byte)a[9],(byte)a[10],(byte)a[11])),null,g);
        if(a[12]>0){
            var shine=new LinearGradientBrush(Colors.White,Colors.Transparent,a[13]){Opacity=a[12]/200};
            dc.DrawGeometry(null,new Pen(shine,1.4),g);
        }
        return true;
    }
    static async void Render()
    {
        if(busy||values is not {} a||!capturing||bounds.Count==0)return;
        busy=true;
        int id=revision;
        try{
            var scale=VisualTreeHelper.GetDpi(surface);
            var boxes=bounds.Select(ScreenBox).Where(b=>b.Width>=1 && b.Height>=1).Distinct().ToArray();
            if(boxes.Length==0)return;
            var area=CaptureArea(boxes.Aggregate(Rect.Union),scale);
            long now=Environment.TickCount64;
            if(!sampledBoxes.SequenceEqual(boxes)){
                changedAt=now;
                sampledBoxes=boxes;
            }
            // Do not toggle refraction on individual spring frames.
            double opacity=Math.Clamp((now-changedAt-110)/150d,0,1);
            var previous=area==screenArea?cached:null;
            bool sameLens=opacity==lensOpacity && boxes.Length==images.Count && boxes.All(images.ContainsKey);
            var (bgFrame,frames)=await Task.Run<(Optics.Background,Dictionary<Rect,BitmapSource>?)>(()=>{
                var bg=Optics.Capture(area,a,scale,previous);
                if(bg==previous && sameLens)return (bg,null);
                var lenses=new Dictionary<Rect,BitmapSource>();
                foreach(var box in boxes){
                    var relative=TextureBox(box,area,bg.Width,bg.Height);
                    if(opacity==0 || (a[1]==a[2] && a[12]==0))
                        lenses.Add(box,bg.Image);
                    else lenses.Add(box,Optics.Make(bg,relative,a));
                }
                return (bg,lenses);
            });
            if(id!=revision)return;
            stillFrames=bgFrame==previous ? Math.Min(8,stillFrames+1) : 0;
            if(a[21]==0)timer.Interval=TimeSpan.FromMilliseconds(stillFrames>=8?65:16);
            if(frames==null)return;
            lensOpacity=changedAt>now?0:opacity;

            cached=bgFrame;
            screenArea=area;
            background=bgFrame.Image;
            images.Clear();
            foreach(var pair in frames)images.Add(pair.Key,pair.Value);
            surface.InvalidateVisual();
        }catch(Exception ex){App.Log(ex);Stop();}
        finally{busy=false;}
    }
}

public sealed class GlassPreview : FrameworkElement
{
    public int Mode {get;set;}
    protected override void OnRender(DrawingContext dc)
    {
        var b=new Rect(0,0,ActualWidth,ActualHeight);
        if(b.Width<12||b.Height<12)return;
        dc.PushClip(new RectangleGeometry(b,8,8));
        double w=b.Width, h=b.Height, cy=h/2;
        dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(57,42,115),Color.FromRgb(23,67,101),20),null,b);
        dc.DrawEllipse(Brushes.MediumSlateBlue,null,new Point(0,h*.25),w*.36,h*.67);
        dc.DrawEllipse(Brushes.DeepSkyBlue,null,new Point(w*.22,h),w*.35,h*.48);
        dc.DrawEllipse(Brushes.Coral,null,new Point(w*.64,0),w*.34,h*.64);
        dc.DrawEllipse(Brushes.Gold,null,new Point(w,0),w*.21,h*.45);
        dc.DrawEllipse(Brushes.MediumTurquoise,null,new Point(w*.94,h),w*.3,h*.55);
        double height=Math.Min(24,h*.69), radius=height/2;
        var pill=new Rect(3,cy-radius,w-6,height);
        var settings=Mode==3 ? GlassSession.Preview : null;
        Brush tint=settings != null ? GlassSession.MakeTint(settings) :
            new SolidColorBrush(Mode==3 ? GlassSession.TransparentColor : Color.FromArgb(Mode==1 ? (byte)183 : (byte)137,5,9,16));
        var edge=new LinearGradientBrush(Color.FromArgb(198,255,255,255),Color.FromArgb(34,255,255,255),65);
        dc.DrawRoundedRectangle(tint, Mode==0 ? null : new Pen(edge,Mode==2 ? 1.4 : .75),pill,radius,radius);
        if(Mode==2)
            dc.DrawRoundedRectangle(null,new Pen(new LinearGradientBrush(Colors.Transparent,Colors.LightCyan,78),.8),
                new Rect(pill.X+2,pill.Y+2,pill.Width-4,height-4),radius-2,radius-2);
        double size=Math.Round(height*.49);
        var cover=new Rect(pill.Left+radius-size/2+1,cy-size/2,size,size);
        dc.DrawRoundedRectangle(new LinearGradientBrush(Colors.PeachPuff,Colors.Indigo,66),null,cover,size*.23,size*.23);
        dc.DrawEllipse(Brushes.MistyRose,null,new Point(cover.X+size*.63,cy-size*.12),size*.145,size*.145);
        double center=pill.Right-radius-2;
        Equalizer.DrawMiniature(dc,center,cy,Settings.Dots,Settings.Prism);
        dc.Pop();
    }
}
