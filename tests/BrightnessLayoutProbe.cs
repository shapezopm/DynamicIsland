using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

// Offscreen copy of the production HUD rows. The MainWindow is never shown,
// so this probe neither registers shell hooks nor reads/writes device levels.
internal static class BrightnessLayoutProbe
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static int Run()
    {
        using var id = new Mutex(true, "DynamicIsland.BrightnessLayoutProbe.SingleInstance", out bool own);
        if (!own) throw new InvalidOperationException("Another layout probe is running");
        var w = new MainWindow();
        void Call(string method, params object[] args) => typeof(MainWindow).GetMethod(method,F)!.Invoke(w,args);
        Spring SpringOf(string field) => (Spring)typeof(MainWindow).GetField(field,F)!.GetValue(w)!;
        void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
            Console.WriteLine("OK " + label);
        }

        Check(w.VolText.Text == "0" && w.BrightText.Text == w.VolText.Text, "compact startup labels have the same units");
        Call("ApplyBrightnessReading",100);
        w.VolText.Text = "100"; // input normally supplied by PollVolume
        Check(w.BrightText.Text == w.VolText.Text, "at 100 compact brightness has the same digits as volume");
        Call("OvershootVolume",true);
        Call("PushBrightnessBar");

        Border Isolate(Grid view)
        {
            if (VisualTreeHelper.GetParent(view) is not Panel parent) throw new InvalidOperationException("Unknown HUD parent");
            parent.Children.Remove(view);
            view.Visibility = Visibility.Visible;
            view.Opacity = 1;
            var host = new Border { Width=250, Height=34, Background=Brushes.Black, Child=view };
            TextElement.SetFontFamily(host,w.FontFamily);
            TextElement.SetForeground(host,Brushes.White);
            host.Measure(new Size(250,34));
            host.Arrange(new Rect(0,0,250,34));
            host.UpdateLayout();
            return host;
        }

        w.VolFill.BeginAnimation(FrameworkElement.WidthProperty,null);
        w.BrightFill.BeginAnimation(FrameworkElement.WidthProperty,null);
        w.VolFill.Width=w.BrightFill.Width=162;
        var vol=Isolate(w.VolumeView);
        var bright=Isolate(w.BrightnessView);
        double Gap(Border host, FrameworkElement fill, FrameworkElement digits)
        {
            var label=digits.TransformToAncestor(host).TransformBounds(new Rect(digits.RenderSize));
            var bar=fill.TransformToAncestor(host).TransformBounds(new Rect(fill.RenderSize));
            return label.Left - bar.Right;
        }

        (int gap,byte[] pixels) Render(Border host, double scale)
        {
            int width=(int)Math.Ceiling(250*scale), height=(int)Math.Ceiling(34*scale);
            var bmp=new RenderTargetBitmap(width,height,96*scale,96*scale,PixelFormats.Pbgra32);
            bmp.Render(host);
            var pixels=new byte[width*height*4];
            bmp.CopyPixels(pixels,width*4,0);
            // The icon is intentionally different. Inspect the actual rasterized
            // white fill and the first antialiased digit, not just XAML dimensions.
            bool Lit(int x,int y) => pixels[(y*width+x)*4]>110;
            int barEnd=(int)(120*scale);
            int ymid=(int)(17*scale);
            while(barEnd<width-1 && Lit(barEnd+1,ymid)) barEnd++;
            int labelStart=barEnd+1;
            while(labelStart<width && !Enumerable.Range((int)(10*scale),(int)(15*scale)).Any(y=>Lit(labelStart,y))) labelStart++;
            if(barEnd<190*scale || labelStart>=245*scale || labelStart==width)
                throw new InvalidOperationException($"HUD raster lacks bar or label: {barEnd}/{labelStart} at {scale}x");
            // Compare all pixels from the track start rightward; warmup/layout
            // and the sun/speaker regions are not part of this visual contract.
            int crop=(int)Math.Ceiling(42*scale);
            var stripe=new byte[(width-crop)*height*4];
            for(int y=0;y<height;y++) Buffer.BlockCopy(pixels,(y*width+crop)*4,stripe,y*(width-crop)*4,(width-crop)*4);
            return (labelStart-barEnd-1,stripe);
        }

        foreach(var sample in new[]{(name:"rest",push:0d),(name:"mid",push:3.5),(name:"cap",push:7d),(name:"spring peak",push:8.3),(name:"rebound",push:-0.8)})
        {
            SpringOf("_volumeOvershoot").Snap(sample.push); SpringOf("_brightnessOvershoot").Snap(sample.push);
            Call("StretchVolumeBar"); Call("StretchBrightnessBar");
            double a=Gap(vol,w.VolFill,w.VolText), b=Gap(bright,w.BrightFill,w.BrightText);
            Check(Math.Abs(a-b)<1e-6 && b>0,$"{sample.name}: geometry gap brightness={b:F2}, volume={a:F2} DIP");
            foreach(double scale in new[]{1d,1.5d})
            {
                var v=Render(vol,scale); var l=Render(bright,scale);
                Check(v.gap==l.gap && l.gap>0 && l.pixels.AsSpan().SequenceEqual(v.pixels),
                    $"{sample.name} {scale}x: matching track + digits pixels; clear gap {l.gap}px");
            }
        }
        return 0;
    }
}