using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

internal static partial class HolidayProbe
{
    static int CheckLanguageGlobe(MainWindow window,Action<string> panel,Func<string,FrameworkElement> page,Action<string> shot)
    {
        static byte[] Pixels(double t)
        {
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen()){dc.PushTransform(new ScaleTransform(4,4));OriginalIconArt.Draw(dc,Brushes.White,Glyph.Globe,t);dc.Pop();}
            var bmp=new RenderTargetBitmap(96,96,96,96,PixelFormats.Pbgra32);
            bmp.Render(v);var pixels=new byte[96*96*4];bmp.CopyPixels(pixels,384,0);return pixels;
        }
        byte[] idle=Pixels(0);
        Check(idle.Any(x=>x!=0),"globe visible");
        foreach(double t in new[]{.25,.4,.6,.8,1,1.2,1.4})
            Check(!Pixels(t).SequenceEqual(idle),"continents rotate at "+t);
        Check(Pixels(OriginalIconArt.Duration).SequenceEqual(idle),"full turn returns to exact starting view");
        var root=(DependencyObject)typeof(MainWindow).GetField("_iconPackRoot",Private)!.GetValue(window)!;
        panel("Settings");Pump(700);window.UpdateLayout();
        var row=(Button)page("Settings").FindName("SettingsLanguageRow");
        var icon=((Grid)row.Content).Children.OfType<Icon>().First();
        Check(icon.Kind==Glyph.Globe,"actual Language row uses dedicated globe");
        foreach(var pack in Enum.GetValues<IslandIconPack>())
        {
            IconPackTheme.SetPack(root,pack);Pump(1800);window.UpdateLayout();
            Check(IconPackTheme.GetPack(icon)==pack,"Language row inherits "+pack);
            Check(!icon.IsPackMotionActive,"no forever loop "+pack);
            shot("language-globe-"+pack);
            if(pack==IslandIconPack.Animated)
            {
                row.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=System.Windows.Input.Mouse.MouseEnterEvent});
                Check(icon.IsPackMotionActive,"actual row hover starts native cue");
                Pump(350);shot("language-globe-rotating");
                panel("Menu");Pump(650);Check(!icon.IsPackMotionActive,"leaving page stops native cue");
                panel("Settings");Pump(650);Check(icon.IsPackMotionActive,"re-enter starts native cue");
                Pump(1300);Check(!icon.IsPackMotionActive,"animation finishes");
            }
        }
        var board=new DrawingVisual();
        double[] times=[0,.24,.48,.72,.96,1.2,1.44,OriginalIconArt.Duration];
        using(var dc=board.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black,null,new Rect(0,0,480,240));
            for(int i=0;i<times.Length;i++)
            {
                dc.PushTransform(new TranslateTransform(i%4*120+12,i/4*120+12));
                dc.PushTransform(new ScaleTransform(4,4));
                OriginalIconArt.Draw(dc,Brushes.White,Glyph.Globe,times[i]);
                dc.Pop();dc.Pop();
            }
        }
        var image=new RenderTargetBitmap(480,240,96,96,PixelFormats.Pbgra32);image.Render(board);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        Directory.CreateDirectory("out/HolidayQA");using(var file=File.Create("out/HolidayQA/globe-rotation.png"))png.Save(file);
        return 0;
    }
}
