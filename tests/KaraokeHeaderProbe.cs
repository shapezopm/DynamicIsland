using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

sealed partial class WindowProbe
{
    // Use the production page, templates and button event handlers but never start a media session,
    // a global hook, or an active desktop window. Run via --icon-packs-probe --karaoke-header-probe.
    int KaraokeHeader()
    {
        var p = window.KaraokePage;
        if (p.Parent is Panel parent) parent.Children.Remove(p);
        else if (p.Parent is ContentControl content) content.Content = null;
        else if (p.Parent is Decorator decorator) decorator.Child = null;
        var scale=Environment.GetCommandLineArgs().Contains("--max-scale")?1.30:1;
        p.Visibility=Visibility.Visible; p.Opacity=1; p.RenderTransform=Transform.Identity;
        double width=p.Width, height=p.Height;
        var board=new Border{Child=p, Background=new SolidColorBrush(Color.FromRgb(19,21,24)),
            CornerRadius=new CornerRadius(25), Width=width, Height=height, LayoutTransform=new ScaleTransform(scale,scale)};
        var host=new Window{Resources=window.Resources, Content=board, Width=width*scale, Height=height*scale,
            Left=SystemParameters.VirtualScreenLeft-5000,Top=SystemParameters.VirtualScreenTop-5000,
            WindowStyle=WindowStyle.None, ShowActivated=false,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,
            FontFamily=window.FontFamily, Foreground=Brushes.White, Background=Brushes.Transparent, AllowsTransparency=true};
        int checks=0;
        void Require(bool ok,string detail) { if(!ok)throw new Exception("Karaoke header: "+detail); checks++; }
        string[] phrases=["Город ещё спит","Свет в окне","Тихо загорается рассвет","Новый день","Смотрю на облака","Иду за тобой"];
        var lines=Enumerable.Range(0,40).Select(i=>new LyricsService.Line(TimeSpan.FromSeconds(i*3),phrases[i%phrases.Length])).ToArray();
        var duration=TimeSpan.FromSeconds(125);
        void Feed(int i=14)
        {
            p.Update("Утро • Город",true,false,duration,lines[i].Time,i,lines);
            p.UpdateTime(lines[i].Time,duration);
        }
        int WarmLyricPixels()
        {
            int w=(int)Math.Ceiling(p.Scroll.ActualWidth), h=(int)Math.Ceiling(p.Scroll.ActualHeight);
            var view=new Rect(0,0,p.Scroll.ActualWidth,p.Scroll.ActualHeight);
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            var drawing=new DrawingVisual();
            using(var dc=drawing.RenderOpen())
                dc.DrawRectangle(new VisualBrush(p.Scroll){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=view,Stretch=Stretch.Fill},null,view);
            bmp.Render(drawing);
            var pixels=new byte[w*h*4]; bmp.CopyPixels(pixels,w*4,0);
            int count=0;
            for(int i=0;i<pixels.Length;i+=4)
                if(pixels[i+2]>65 && pixels[i+2]>pixels[i+1]+30 && pixels[i+2]>pixels[i]+30) count++;
            return count;
        }

        int revealedInk=-1;
        void Shot(string state)
        {
            var target=Environment.GetEnvironmentVariable("DYNAMICISLAND_KARAOKE_PROBE_OUTPUT");
            if(string.IsNullOrEmpty(target))return;
            Directory.CreateDirectory(target);
            int w=(int)Math.Ceiling(width*scale),h=(int)Math.Ceiling(height*scale);
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            var dv=new DrawingVisual();
            using(var dc=dv.RenderOpen()) dc.DrawRectangle(new VisualBrush(board){Stretch=Stretch.Fill},null,new Rect(0,0,w,h));
            bmp.Render(dv);
            var pixel=new byte[w*h*4];bmp.CopyPixels(pixel,w*4,0);
            int Ink(double l,double t,double r,double b)
            {
                int count=0;
                for(int yy=(int)(t*scale);yy<Math.Min(h,(int)(b*scale));yy++)
                  for(int xx=(int)(l*scale);xx<Math.Min(w,(int)(r*scale));xx++)
                    if(pixel[(yy*w+xx)*4+2]>90)count++;
                return count;
            }
            Require(Ink(0,0,width*.5,50)>50 && Ink(10,65,width-20,height-50)>150,"nonempty rendered title/lyrics");
            int ink=Ink(width-155,4,width-10,46);
            if(state=="revealed"){revealedInk=ink; Require(ink>30,"timing/return pixels visible");}
            else if(state=="idle") Require(revealedInk-ink>20,"header fades out in pixels as well as automation");
            var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
            using var stream=File.Create(Path.Combine(target,$"karaoke-{(int)Math.Round(scale*100)}-{state}.png"));png.Save(stream);
        }
        try
        {
            host.Show(); RenderFor(140);
            p.SyncControls.Visibility=Visibility.Visible; Feed(); p.FollowCurrent(); RenderFor(280);
            var header=p.Track.Foreground;
            p.SetSynchronizedTextColor(Colors.White); RenderFor(40);
            int neutral=WarmLyricPixels();
            p.SetSynchronizedTextColor(Color.FromRgb(255,65,33)); RenderFor(45);
            Require(WarmLyricPixels()==neutral,"input color does not tint any glyph before the cue is sung");
            var at=lines[14].Time;
            p.Fill(at+TimeSpan.FromSeconds(1.35)); RenderFor(45);
            int partial=WarmLyricPixels();
            Require(partial>30,"sung prefix uses the chosen color");
            Shot("sung-prefix");
            p.Fill(at+TimeSpan.FromSeconds(2.95)); RenderFor(45);
            Require(WarmLyricPixels()>partial+35,"unsung suffix gains color only as the fill reaches it");
            Require(ReferenceEquals(p.Track.Foreground,header) && header==window.FindResource("Dim"),"artist/track header remains neutral");
            p.Fill(at); RenderFor(45);
            Require(WarmLyricPixels()==neutral,"seeking back removes the colored fill");
            p.Fill(at+TimeSpan.FromSeconds(1.35)); RenderFor(45);
            p.SetSynchronizedTextColor(Colors.White); RenderFor(45);
            Require(WarmLyricPixels()==neutral,"switching back to white removes accent without rebuilding rows");

            // Check the actual wrapped control: only the first visual row should
            // contain any warm pixels while the front is around its middle.
            var wrapped = new KaraokeLyric("Тихо загорается рассвет над старым городом", karaoke: true,
                textBrush: new SolidColorBrush(Color.FromRgb(255,65,33))) { Unsung=0.64 };
            var size=new Size(220,100);
            wrapped.Measure(size); wrapped.Arrange(new Rect(0,0,size.Width,wrapped.DesiredSize.Height));
            Require(wrapped.ActualHeight>=48,"fixture wraps");
            int WarmWrapped(bool below)
            {
                var bmp = new RenderTargetBitmap(220, (int)wrapped.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(wrapped);
                var pixels=new byte[220*4*bmp.PixelHeight]; bmp.CopyPixels(pixels,220*4,0);
                int count=0;
                for(int y=below?24:0;y<(below?bmp.PixelHeight:24);y++)
                    for(int i=y*220*4;i<(y+1)*220*4;i+=4)
                        if(pixels[i+2]>65 && pixels[i+2]>pixels[i+1]+30 && pixels[i+2]>pixels[i]+30) count++;
                return count;
            }
            wrapped.Progress=.27;
            Require(WarmWrapped(false)>25 && WarmWrapped(true)==0,"wrapped fill advances in row order");
            wrapped.Progress=1;
            Require(WarmWrapped(true)>25,"wrapped suffix eventually fills");
            Require(p.Follow.Visibility==Visibility.Collapsed && p.HeaderTools.Opacity<.01 && !p.HeaderTools.IsHitTestVisible,"initial chrome hidden; no return");
            Require(p.Later.GetAutomationPeerName()=="Показать текст позже" && p.Earlier.GetAutomationPeerName()=="Показать текст раньше","timing semantics preserved");
            double h=p.Scroll.ActualHeight; double y=p.Timeline.TranslatePoint(new Point(),p).Y;
            var wheel=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,-120){RoutedEvent=Mouse.PreviewMouseWheelEvent};
            p.Scroll.RaiseEvent(wheel);RenderFor(245);
            Require(wheel.Handled && p.Follow.IsVisible && p.Follow.GetAutomationPeerName()=="Вернуться к строке","wheel reveals accessible return button");
            Require(p.HeaderTools.IsHitTestVisible && p.HeaderTools.Opacity>.99 && Math.Abs(p.HeaderTools.Opacity-p.Gutter.Opacity)<.001,"scrollbar and controls fade together");
            Require(p.Follow.ActualWidth>=24 && p.Follow.ActualHeight>=24 && p.Follow.Content is not TextBlock,"icon-only target at least 24 DIP");
            Require(p.Follow.TranslatePoint(new Point(p.Follow.ActualWidth,0),p).X<=p.SyncControls.TranslatePoint(new Point(),p).X,"return to left of timing pill");
            Require(p.Scroll.ActualHeight==h && p.Timeline.TranslatePoint(new Point(),p).Y==y,"no lyrics/timeline shift");
            Require(p.Follow.Focusable && p.Later.Focusable && p.Earlier.Focusable && p.OffsetLabel.Focusable,"all actionable controls keyboard reachable");
            Shot("revealed"); RenderFor(1300);
            Require(p.HeaderTools.Opacity<.01 && p.Gutter.Opacity<.01 && !p.HeaderTools.IsHitTestVisible,"idle synced fade; no invisible clicks");
            Shot("idle");
            var peer=new ButtonAutomationPeer(p.Follow);
            ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
            RenderFor(180);
            Require(p.Follow.Visibility==Visibility.Collapsed,"return action restores auto-follow");
            p.Update("Intro",true,false,duration,TimeSpan.Zero,-1,lines); p.ScrollBy(90); RenderFor(40);
            Require(!p.Follow.IsVisible,"pre-first-line no target");
            p.Update("No sync",false,false,TimeSpan.Zero,TimeSpan.Zero,-1,[]); p.SyncControls.Visibility=Visibility.Collapsed; RenderFor(30);
            Require(!p.Follow.IsVisible && !p.SyncControls.IsVisible && !p.Gutter.IsHitTestVisible,"empty lines have no ghost targets");
            p.Visibility=Visibility.Hidden; RenderFor(20);
            Require(p.Gutter.Opacity==0 && !p.HeaderTools.IsHitTestVisible,"closed page cancels animation/reveal timer");
            Console.WriteLine($"PASS {checks} karaoke header assertions at {scale:P0}; offscreen, no shell/media services");
            return 0;
        }
        finally {p.ReleaseRows();host.Close();}
    }
}
static class KaraokeHeaderNames
{
    internal static string GetAutomationPeerName(this Button btn)=>new ButtonAutomationPeer(btn).GetName();
}
