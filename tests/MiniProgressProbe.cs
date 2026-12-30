using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;
using Microsoft.Win32;

sealed partial class WindowProbe
{
    // --mini-progress-probe [--max-scale], entirely inside a temporary WPF host/profile.
    int MiniProgressProbe()
    {
        Settings.Glass=false;
        Settings.Lyrics=false;
        var host=PlaylistSurface();
        var type=Field("_view").FieldType;
        var media=(MediaService)Field("_media").GetValue(window)!;
        var loop=(FrameLoop)Field("_miniProgressLoop").GetValue(window)!;
        var collapse=(DelayedAction)Field("_collapseTimeout").GetValue(window)!;
        int n=0;
        void Check(bool yes,string what)
        {
            if(!yes) throw new Exception("Mini progress: "+what);
            Console.WriteLine("OK "+what);
            n++;
        }
        void Go(string name)
        {
            Method("MorphTo").Invoke(window,[Enum.Parse(type,name)]);
            collapse.Cancel();
            RenderFor(570);
        }
        static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
        void Shade(Color c) => typeof(MediaService).GetProperty("Palette")!.SetValue(media,CoverPalette.Around(c));
        Color Tint() => ((SolidColorBrush)window.MiniProgressLine.Background).Color;
        double Fill() => window.MiniProgressScale.ScaleX;
        void Refresh() => Method("UpdateMiniProgress").Invoke(window,null);
        void SetPosition(double seconds,double duration)
        {
            media.ApplyTimeline(TimeSpan.Zero,TimeSpan.FromSeconds(duration),TimeSpan.FromSeconds(seconds),DateTimeOffset.UtcNow);
            Refresh();
        }
        Spring Animated(Segments selector,string name) =>
            (Spring)typeof(Segments).GetField(name,Flags)!.GetValue(selector)!;

        host.Show();
        try
        {
            Check(Tint()==Colors.White && Settings.MiniProgressAccent==Colors.White &&
                window.MiniProgressLine.Opacity==.55,"no saved choice preserves the actual white line and opacity");
            Go("Menu");
            var appearance=PackDescendants<Button>(window.MenuView).Single(b=>PackDescendants<TextBlock>(b).Any(x=>x.Text=="Оформление"));
            Click(appearance); collapse.Cancel(); RenderFor(560);
            var look=window.LookView;
            var target=(Segments)look.FindName("ColorTarget");
            var buttons=((UniformGrid)look.FindName("ColorTargetButtons")).Children.Cast<Button>().ToArray();
            var holder=(Grid)look.FindName("ColorTargetSurface");
            var progress=(UniformGrid)look.FindName("MiniProgressAccentStrip");
            var colors=PackDescendants<Button>(look).Single(b=>PackDescendants<TextBlock>(b).Any(x=>x.Text=="Цвета"));
            Click(colors); collapse.Cancel(); RenderFor(520);
            Check(Field("_view").GetValue(window)?.ToString()=="Look" && holder.IsVisible &&
                target.Labels=="Обводка|Полоса|Трек|Прогресс" &&
                buttons.All(b=>b.Focusable&&b.ActualWidth>48 && b.ActualHeight>=25) &&
                AutomationProperties.GetName(buttons[3])=="Прогресс в мини-острове","Menu → Appearance → Colors, four labelled keyboard targets");

            var existing=(Settings.Accent,Settings.SeekAccent,Settings.CompactTrackAccent);
            ((IInvokeProvider)new ButtonAutomationPeer(buttons[3]).GetPattern(PatternInterface.Invoke)!).Invoke();
            collapse.Cancel(); RenderFor(420);
            RadioButton Dot(int i)=>(RadioButton)progress.Children[i];
            Check(progress.IsVisible && !window.AccentStrip.IsVisible && !window.SeekAccentStrip.IsVisible &&
                !window.CompactTrackAccentStrip.IsVisible && Dot(1).IsChecked==true,
                "UI Automation selects the Progress segment; untouched profile has white selected");
            Click(Dot(2));
            Check(Tint()==((SolidColorBrush)Dot(2).Background).Color &&
                existing==(Settings.Accent,Settings.SeekAccent,Settings.CompactTrackAccent),
                "progress swatch updates the line immediately and leaves the other three roles unchanged");
            using(var prefs=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey))
                Check(prefs?.GetValue(nameof(Settings.MiniProgressAccent)) is int saved &&
                    saved==(Tint().R<<16 | Tint().G<<8 | Tint().B),
                    "manual progress color stored in the isolated profile");
            Shade(Colors.SteelBlue); Method("SyncTrackAccent").Invoke(window,null);
            Check(Tint()==((SolidColorBrush)Dot(2).Background).Color,"manual swatch survives the next track palette");
            Click(Dot(0));
            Check(Tint()==Colors.SteelBlue && Settings.MiniProgressAccent==null,"auto uses the current original cover palette");
            using(var prefs=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey))
                Check(prefs?.GetValue(nameof(Settings.MiniProgressAccent)) is int auto && auto==-1,
                    "auto is persisted explicitly, distinct from legacy white");
            Shade(Colors.CornflowerBlue); Method("SyncTrackAccent").Invoke(window,null);
            Check(Tint()==Colors.CornflowerBlue,"automatic color follows the next track");

            void Enter(int i)=>buttons[i].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
            void Leave()=>holder.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent});
            var allow=target.AllowMotion;
            var pos=Animated(target,"_hoverAt");
            var opacity=Animated(target,"_hoverOpacity");
            target.AllowMotion=()=>true;
            Enter(0); RenderFor(380); Enter(2);
            Check(pos.Value<1 && pos.Target==2 && opacity.Target==1 &&
                progress.IsVisible,"hover travels independently between cells without activating a segment");
            RenderFor(410);
            Check(Math.Abs(pos.Value-2)<.02 && opacity.Value>.97 &&
                (int)typeof(Segments).GetField("_picked",Flags)!.GetValue(target)! == 3,"hover arrives over Track while Progress stays selected");
            string? shots=Environment.GetEnvironmentVariable("DYNAMICISLAND_MINI_PROGRESS_QA");
            if(!string.IsNullOrEmpty(shots))
            {
                double scale=Environment.GetCommandLineArgs().Contains("--max-scale") ? 1.30 : 1;
                var tile=window.AccentTiles;
                var bmp=new RenderTargetBitmap((int)Math.Ceiling(tile.ActualWidth*scale),
                    (int)Math.Ceiling(tile.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
                var art=new DrawingVisual();
                using(var dc=art.RenderOpen())
                {
                    var r=new Rect(tile.RenderSize);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(25,25,29)),null,r,14,14);
                    dc.DrawRectangle(new VisualBrush(tile),null,r);
                }
                bmp.Render(art);
                var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
                Directory.CreateDirectory(shots);
                using var output=File.Create(Path.Combine(shots,$"appearance-colors-progress-{Math.Round(scale*100)}.png"));
                png.Save(output);
            }
            Leave(); RenderFor(400);
            Check(opacity.Value==0 && progress.IsVisible,"soft hover disappears without touching selection");
            target.AllowMotion=()=>false;
            Enter(1);
            Check(pos.Value==1 && opacity.Value==1,"reduced motion moves the hover immediately");
            Leave(); Check(opacity.Value==0,"reduced motion also clears the hover immediately");
            target.AllowMotion=allow;
            Click(colors); RenderFor(70); Click(colors); RenderFor(450);
            Check(progress.IsVisible && Dot(0).IsChecked==true,"rapid collapse/reopen retains the persisted swatch");
            Go("Menu"); Click(appearance); collapse.Cancel(); RenderFor(570);
            if(!holder.IsVisible) { Click(colors); RenderFor(450); }
            Check(progress.IsVisible && Dot(0).IsChecked==true,"back and reopen preserves target and color");

            Go("Media");
            Settings.MiniProgress=true;
            media.UpdateTrackMetadata("Fixture A","","");
            media.ApplyPlayback(true,1);
            SetPosition(10,110);
            double[] frames=new double[8];
            for(int i=0;i<frames.Length;i++) { RenderFor(46); frames[i]=Fill(); }
            Check(loop.Running && frames.Zip(frames.Skip(1),(a,b)=>b-a).Count(d=>d>0)>=6 &&
                Math.Abs(Fill()-media.Progress)<.002,"visible playing line advances in smoothly sampled sub-300ms increments");
            Check(media.TryConfirmSeek(TimeSpan.FromSeconds(60),media.BeginSeekRequest()),"seek fixture accepted");
            Refresh();
            Check(Math.Abs(Fill()-60.0/110)<.002,"forward seek snaps directly");
            Check(media.TryConfirmSeek(TimeSpan.FromSeconds(3),media.BeginSeekRequest()),"backward seek fixture accepted");
            Refresh();
            Check(Math.Abs(Fill()-3.0/110)<.002,"backward seek snaps directly");

            media.ApplyPlayback(false,1); Refresh();
            double paused=Fill(); RenderFor(170);
            Check(!loop.Running && Fill()==paused,"pause freezes the fill and stops frame callbacks");
            media.ApplyPlayback(true,1); Refresh(); RenderFor(110);
            Check(loop.Running && Fill()>paused,"resume wakes the frame callbacks");
            Field("_sentAway").SetValue(window,true); RenderFor(180);
            Check(!loop.Running,"hidden compact island drops the frame callback");
            Field("_sentAway").SetValue(window,false); Refresh(); RenderFor(50);
            Check(loop.Running && Math.Abs(Fill()-media.Progress)<.002,"return from hiding lands on the current position");
            Settings.MiniProgress=false; Refresh();
            Check(!loop.Running && Fill()==0,"disabling current progress clears and stops the line");
            Settings.MiniProgress=true; Refresh();

            media.UpdateTrackMetadata("Fixture B","",""); Refresh();
            Check(Fill()==0 && !loop.Running,"new track with no timeline clears the preceding fill");
            media.ApplyPlayback(true,1); SetPosition(99.95,100); RenderFor(170);
            Check(Fill()==1 && !loop.Running,"end of track stops rendering at exactly full");
            media.UpdateTrackMetadata("Fixture C","",""); media.ApplyPlayback(true,1); SetPosition(10,100);
            Check(loop.Running,"fresh track restarts visible progress");
            Go("Menu"); Check(!loop.Running,"leaving compact Media stops progress immediately");
            Console.WriteLine($"PASS {n} mini progress assertions");
            return 0;
        }
        finally { loop.Stop(); host.Close(); media.StopWatching(); }
    }
}
