using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

sealed partial class WindowProbe
{
    // --icon-packs-probe --karaoke-rail-preview-probe [--max-scale]
    int KaraokeRailPreviewAnimation()
    {
        Settings.Glass = false;
        Settings.Lyrics = false;
        Settings.Mode = IslandMode.Normal;
        var host = PlaylistSurface();
        var collapse=(DelayedAction)Field("_collapseTimeout").GetValue(window)!;
        var scale=Environment.GetCommandLineArgs().Contains("--max-scale")?1.30:1;
        int checks=0;
        void Require(bool ok,string detail)
        {
            if(!ok) throw new Exception("Karaoke animated preview: "+detail);
            checks++;
        }
        static void Click(ButtonBase b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
        void Shot(FrameworkElement element,string name)
        {
            string? shots=Environment.GetEnvironmentVariable("DYNAMICISLAND_KARAOKE_PREVIEW_QA");
            if(string.IsNullOrEmpty(shots))return;
            double w=element.ActualWidth,h=element.ActualHeight;
            var bmp=new RenderTargetBitmap((int)Math.Ceiling(w*scale),(int)Math.Ceiling(h*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            var art=new DrawingVisual();
            using(var dc=art.RenderOpen())
            {
                var rect=new Rect(0,0,w,h);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(25,25,29)),null,rect,14,14);
                dc.DrawRectangle(new VisualBrush(element),null,rect);
            }
            bmp.Render(art);
            var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
            Directory.CreateDirectory(shots);
            using var output=File.Create(Path.Combine(shots,$"karaoke-card-motion-{scale*100:0}-{name}.png"));
            png.Save(output);
        }

        host.Show();
        try
        {
            Method("MorphTo").Invoke(window,[Enum.Parse(Field("_view").FieldType,"Menu")]);
            collapse.Cancel(); RenderFor(530);
            var appearance=PackDescendants<Button>(window.MenuView).Single(b=>
                PackDescendants<TextBlock>(b).Any(x=>x.Text=="Оформление"));
            Click(appearance); collapse.Cancel(); RenderFor(530);
            var row=(Button)window.LookView.FindName("KaraokeStyleRow");
            var tiles=window.KaraokeStyleTiles;
            var cards=window.KaraokeStyleStrip.Children.Cast<RadioButton>().ToArray();
            var previews=cards.Select(x=>(KaraokeRailPreview)x.Content).ToArray();
            Require(previews.All(x=>!x.IsPreviewAnimating),"closed strip has no frame work");
            Click(row); collapse.Cancel(); RenderFor(40);
            if(!SystemParameters.ClientAreaAnimation)
            {
                Require(previews.All(x=>!x.IsPreviewAnimating && x.Sample.Lift==0),"Windows reduced motion remains still");
                Console.WriteLine($"PASS {checks} karaoke preview reduced-motion assertions");
                return 0;
            }
            Require(previews.All(x=>x.IsPreviewAnimating),"all three animate upon open");
            var initial=previews.Select(x=>x.Sample).ToArray();
            RenderFor(1450);
            Require(previews[0].Sample.Fraction>initial[0].Fraction+.12 && previews[1].Sample.Fraction>initial[1].Fraction+.12,
                "ordinary and MD3 progress visibly at the track preview pace");
            Require(previews[2].Sample.Lift>.95 && previews[2].Sample.Stretch>.015,"iOS lifts into glass and stretches while in motion");
            Require(previews.All(x=>x.IsPreviewAnimating), "a preview is still running where the old 1.5-second clip would end");
            for (double t=.25; t<SeekPreview.ProgressSwing; t+=.25)
            {
                double expected=SeekPreview.ProgressFraction(t);
                Require(KaraokeRailPreview.SampleAt(t, false).Fraction==expected &&
                    KaraokeRailPreview.SampleAt(t, true).Fraction==expected, "all styles share the existing track preview timebase");
            }
            Require(KaraokeRailPreview.SampleAt(2.24, false).Fraction > .849 &&
                Math.Abs(KaraokeRailPreview.SampleAt(4.49, false).Fraction - .50) < .001,
                "one sweep goes from center to peak at about 2.24 seconds and settles at 4.49 seconds");
            Shot(window.KaraokeStyleStrip,"moving");
            RenderFor(3650);
            Require(previews.All(x=>!x.IsPreviewAnimating)&&Math.Abs(previews[2].Sample.Lift)<.01,"previews settle without an ongoing loop");
            Shot(window.KaraokeStyleStrip,"settled");
            cards[2].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=UIElement.MouseEnterEvent});
            RenderFor(170);
            Require(previews[2].IsPreviewAnimating&&!previews[0].IsPreviewAnimating&&!previews[1].IsPreviewAnimating,
                "hover replays only the hovered card");
            Settings.Mode=IslandMode.Economy; RenderFor(104);
            Require(previews.All(x=>!x.IsPreviewAnimating&&x.Sample.Lift==0),"Economy stops and resets active animation");
            Click(row); RenderFor(400); Click(row); collapse.Cancel(); RenderFor(410);
            Require(previews.All(x=>!x.IsPreviewAnimating),"Economy suppresses animation on reveal");
            Settings.Mode=IslandMode.Game;
            cards[2].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=UIElement.MouseEnterEvent});
            RenderFor(150);
            Require(previews.All(x=>!x.IsPreviewAnimating),"Game suppresses hover animations");
            Settings.Mode=IslandMode.Normal;
            Click(row); RenderFor(380); Click(row); collapse.Cancel(); RenderFor(100);
            Require(previews.All(x=>x.IsPreviewAnimating),"normal mode restarts after reopening");
            Click(row); collapse.Cancel(); RenderFor(430);
            Require(!tiles.IsVisible&&previews.All(x=>!x.IsPreviewAnimating&&x.Sample.Lift==0),"closing releases animation immediately on hide");
            Click(row); collapse.Cancel(); RenderFor(125);
            Require(previews.Any(x=>x.IsPreviewAnimating),"preview reopens and plays");
            Method("MorphTo").Invoke(window,[Enum.Parse(Field("_view").FieldType,"Menu")]);
            collapse.Cancel(); RenderFor(470);
            Require(previews.All(x=>!x.IsPreviewAnimating),"leaving the page releases frame callbacks");
            Console.WriteLine($"PASS {checks} karaoke preview assertions at {scale:P0}");
            return 0;
        }
        finally { host.Close(); }
    }
}
