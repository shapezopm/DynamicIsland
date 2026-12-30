using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

sealed partial class WindowProbe
{
    // Private volatile profile, independent off-screen HWND. Routed test input/capture only:
    // never send global mouse input or invoke a real media session.
    int KaraokeRailMaterial()
    {
        var p=window.KaraokePage;
        if(p.Parent is Decorator d) d.Child=null;
        else if(p.Parent is Panel panel) panel.Children.Remove(p);
        else if(p.Parent is ContentControl content) content.Content=null;
        double scale=Environment.GetCommandLineArgs().Contains("--max-scale")?1.3:1;
        p.Visibility=Visibility.Visible; p.Opacity=1; p.RenderTransform=Transform.Identity;
        var board=new Border{Child=p,Width=p.Width,Height=p.Height,LayoutTransform=new ScaleTransform(scale,scale),
            Background=new SolidColorBrush(Color.FromRgb(51,50,56))};
        var host=new Window{Resources=window.Resources,Content=board,Width=p.Width*scale,Height=p.Height*scale,
            Left=SystemParameters.VirtualScreenLeft-5000,Top=SystemParameters.VirtualScreenTop-5000,
            WindowStyle=WindowStyle.None, ShowActivated=false,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,
            FontFamily=window.FontFamily,Foreground=Brushes.White, Background=Brushes.Transparent,AllowsTransparency=true};

        int checks=0,commits=0;
        double committed=-1;
        var duration=TimeSpan.FromSeconds(182);
        LyricsService.Line[] lines=[new(TimeSpan.Zero,"Тихо начинается день"),new(TimeSpan.FromSeconds(160),"Свет на стекле")];
        void Require(bool ok,string reason)
        { if(!ok) throw new Exception("Karaoke rail: "+reason); checks++; }
        void Pick(KaraokeRailStyle style){Settings.KaraokeRailStyle=style; p.RefreshRailStyle(); RenderFor(20);}
        void At(double f)=>p.UpdateTime(duration*f,duration);
        void Feed(bool canSeek)
        { p.Update("Утро • Город",canSeek,false,duration,duration*.60,0,lines); At(.60); }
        void MouseButton(RoutedEvent name)
        { p.SeekRail.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Left){RoutedEvent=name}); }
        RenderTargetBitmap Snap(string label)
        {
            double w=p.Width,h=p.Height;
            var full=new RenderTargetBitmap((int)Math.Ceiling(w*scale),(int)Math.Ceiling(h*scale),96,96,PixelFormats.Pbgra32);
            var dv=new DrawingVisual();
            using(var dc=dv.RenderOpen())
                dc.DrawRectangle(new VisualBrush(board){Stretch=Stretch.Fill},null,new Rect(0,0,w*scale,h*scale));
            full.Render(dv);
            var origin=p.Timeline.TranslatePoint(new Point(),p);
            var cut=new Int32Rect((int)Math.Floor(origin.X*scale),(int)Math.Floor(origin.Y*scale),
                  (int)Math.Ceiling(p.Timeline.ActualWidth*scale),(int)Math.Ceiling(p.Timeline.ActualHeight*scale));
            var cropped=new CroppedBitmap(full,cut);
            var bmp=new RenderTargetBitmap(cut.Width,cut.Height,96,96,PixelFormats.Pbgra32);
            var cropDrawing=new DrawingVisual();
            using(var dc=cropDrawing.RenderOpen()) dc.DrawImage(cropped,new Rect(0,0,cut.Width,cut.Height));
            bmp.Render(cropDrawing);
            string? path=Environment.GetEnvironmentVariable("DYNAMICISLAND_KARAOKE_RAIL_QA");
            if(!string.IsNullOrEmpty(path))
            {
                Directory.CreateDirectory(path);
                using var stream=File.Create(Path.Combine(path,$"rail-{scale:0.00}-{label}.png"));
                var enc=new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); enc.Save(stream);
            }
            return bmp;
        }
        try
        {
            Settings.KaraokeProgress=true;
            host.Show(); RenderFor(100); Feed(true);
            p.SeekFraction+=f=>{committed=f;commits++;};
            Pick(KaraokeRailStyle.Ordinary); At(.60);
            Require(!p.Handle.IsVisible && !p.IosHandle.IsVisible && Math.Abs(p.Played.Width-p.SeekRail.ActualWidth*.60)<.01,"ordinary unchanged");
            Pick(KaraokeRailStyle.Md3);
            Require(p.Handle.IsVisible && !p.IosHandle.IsVisible && Math.Abs(p.RemainingMove.X-p.Played.Width-8)<.01,"MD3 retains handle and gap");
            Pick(KaraokeRailStyle.Ios);
            Require(!p.Handle.IsVisible && p.IosHandle.IsVisible && p.IosHandle.Grab==0 &&
                p.RemainingMove.X==0 && p.Remaining.Width==p.SeekRail.ActualWidth,"iOS continuous rail; resting thumb not glass");
            At(0); Require(p.IosHandleMove.X+p.IosHandle.Width*.5-KaraokeIosThumb.RestWidth*.5>=-.001,"start inside bounds");
            At(1); Require(p.IosHandleMove.X+p.IosHandle.Width*.5+KaraokeIosThumb.RestWidth*.5<=p.SeekRail.ActualWidth+.001,"end inside bounds");
            At(.60); RenderFor(30);
            double mid=p.Played.Width;
            var rest=Snap("idle");
            Require(p.SeekRail.CaptureMouse() && p.SeekRail.IsMouseCaptured,"real WPF pointer capture at unchanged playhead");
            RenderFor(350);
            Require(p.IosHandle.Grab>.99,"capture engages glass");
            // Native capture can dispatch the physical cursor's current (out-of-window)
            // coordinate. Exercise the same drag handler at known coordinates without
            // moving the user's actual pointer.
            p.PreviewRailAt(p.SeekRail.ActualWidth*.19); RenderFor(650);
            double previous=p.Played.Width;
            p.PreviewRailAt(mid);
            if(SystemParameters.ClientAreaAnimation && !Settings.GameMode && !Settings.Economy)
                Require(Math.Abs(p.Played.Width-previous)<1,"large captured move does not teleport the thumb");
            RenderFor(900);
            Require(Math.Abs(p.Played.Width-mid)<1,"spring follows the captured pointer and settles");
            var glass=Snap("glass");
            var position=p.IosHandle.TranslatePoint(new Point(p.IosHandle.Width*.5,10),p.Timeline);
            int Y(RenderTargetBitmap bmp,double x,double y)
            {
                var data=new byte[4]; bmp.CopyPixels(new Int32Rect((int)Math.Floor((position.X+x)*scale),
                    (int)Math.Floor((position.Y+y)*scale),1,1),data,4,0);
                return data[2];
            }
            Require(Y(rest,-4,0)>215 && Y(rest,4,0)>215,"opaque idle pill conceals the underlying progress line");
            Require(Y(glass,-4,0)-Y(glass,4,0)>65,"actual captured thumb transmits the played/unplayed boundary");
            Require(Y(rest,0,-3)>Y(glass,0,-3)+100,"captured interior becomes translucent");
            p.SeekRail.ReleaseMouseCapture(); RenderFor(270);
            Require(p.IosHandle.Grab<.01 && commits==0 && Math.Abs((p.Played.Width-KaraokeIosThumb.RestWidth*.5)/(p.SeekRail.ActualWidth-KaraokeIosThumb.RestWidth)-.60)<.01,
                "unexpected capture loss restores real time without seek");
            MouseButton(UIElement.MouseLeftButtonDownEvent);
            Require(p.SeekRail.IsMouseCaptured,"press on seekable track captures");
            MouseButton(UIElement.MouseLeftButtonUpEvent); RenderFor(225);
            Require(!p.SeekRail.IsMouseCaptured && p.IosHandle.Grab<.01 && commits==1 && committed is >=0 and <=1,"release commits exactly once");
            MouseButton(UIElement.MouseLeftButtonDownEvent); Feed(false); RenderFor(225);
            Require(!p.SeekRail.IsMouseCaptured && p.IosHandle.Grab<.01 && commits==1,"loss of seek support cancels capture, no phantom commit");
            MouseButton(UIElement.MouseLeftButtonDownEvent); MouseButton(UIElement.MouseLeftButtonUpEvent);
            Require(!p.SeekRail.IsMouseCaptured && commits==1,"unseekable track does not capture or commit");
            Feed(true); MouseButton(UIElement.MouseLeftButtonDownEvent); p.Visibility=Visibility.Hidden; RenderFor(40);
            Require(!p.SeekRail.IsMouseCaptured && p.IosHandle.Grab<.01 && commits==1,"page hide cancels immediately");
            p.Visibility=Visibility.Visible; Feed(true); RenderFor(50);
            Settings.KaraokeProgress=false; At(.4);
            Require(!p.Timeline.IsVisible && !p.SeekRail.IsMouseCaptured,"progress visibility independent of selected material");
            Console.WriteLine($"PASS {checks} rail material/input assertions at {scale:P0}; offscreen, no shell/media services");
            return 0;
        }
        finally {p.ReleaseRows();host.Close();}
    }
}
