using DynamicIsland;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Reflection;
using System.IO;

static class GlassProbe
{
    static void Pump(int ms){
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
        timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
        timer.Start(); Dispatcher.PushFrame(frame);
    }
    public static int Run(MainWindow window)
    {
        var path=Path.Combine(AppContext.BaseDirectory,"GlassLab");
        Directory.CreateDirectory(path);
        foreach(var file in Directory.GetFiles("publish/GlassLab"))File.Copy(file,Path.Combine(path,Path.GetFileName(file)),true);
        window.Show(); Pump(600);
        if(Environment.GetCommandLineArgs().Contains("--glass-bench"))return GlassBench.Run(window,Pump);
        window.GlassStrip.Measure(new Size(310,64));
        GlassSession.Open(window, window.Body);
        Pump(1800);
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Static;
        object? Field(string name)=>typeof(GlassSession).GetField(name,flags)!.GetValue(null);
        try{
            if(Field("values") is not double[] a)throw new Exception("Glass Lab did not connect");
            Console.WriteLine("Connected, tiles: "+window.GlassStrip.Children.Count);
            if(!GlassSession.NativeGlass || Field("background")!=null || (bool)Field("capturing")!)
                throw new Exception("Lab did not start with native glass");
            if(Environment.GetCommandLineArgs().Contains("--glass-background")){
                a=System.Text.Json.JsonSerializer.Deserialize<double[]>(File.ReadAllText(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DynamicIsland","GlassLab","0.json")))!;
                typeof(GlassSession).GetMethod("Apply",flags)!.Invoke(null,[a]);
                Pump(900);
            }
            if(Environment.GetCommandLineArgs().Contains("--glass-background")){
                var first=((System.Collections.IDictionary)Field("images")!).Keys.Cast<Rect>().MaxBy(b=>b.Width);
                var dpi=VisualTreeHelper.GetDpi(window);
                var marker=new Window{Topmost=true,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,
                    ResizeMode=ResizeMode.NoResize,Background=Brushes.Red,
                    Left=(first.X+first.Width/2)/dpi.DpiScaleX-220,Top=Math.Max(0,first.Top/dpi.DpiScaleY-80),Width=440,Height=510};
                try{
                    marker.Show();
                    window.Topmost=false;window.Topmost=true;
                    int ReadPixel(){
                        var area=(Rect)Field("screenArea")!;
                        var source=(BitmapSource)Field("background")!;
                        int[] pixel=new int[1];
                        source.CopyPixels(new Int32Rect((int)((first.X+first.Width/2-area.X)*source.PixelWidth/area.Width),
                            (int)((first.Y+first.Height/2-area.Y)*source.PixelHeight/area.Height),1,1),pixel,4,0);
                        return pixel[0]&0xffffff;
                    }
                    Pump(600);
                    var red=ReadPixel();
                    marker.Background=Brushes.Blue;
                    Pump(600);
                    var blue=ReadPixel();
                    typeof(MainWindow).GetMethod("ToggleOpen",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,null);
                    Pump(210);
                    var expanded=ReadPixel();
                    Console.WriteLine($"Background {red:X6} -> {blue:X6} -> {expanded:X6}");
                    if((red>>16)<(red&255)+50 || (blue&255)<(blue>>16)+50 || Math.Abs((expanded&255)-(blue&255))>2)
                        throw new Exception("Background tracking failed");
                    // Sample the rendered top strip during both directions of the morph.
                    var samples=new List<int>();
                    void SampleBand(double position){
                        var box=window.Body.PillInside.Box;
                        var visual=new DrawingVisual();
                        using(var dc=visual.RenderOpen()){
                            dc.DrawRectangle(new VisualBrush(window.Body){
                                ViewboxUnits=BrushMappingMode.Absolute,
                                Viewbox=new Rect(Math.Floor(box.X+box.Width/2),Math.Ceiling(box.Top)+3+Math.Floor((box.Height-7)*position),1,1)
                            },null,new Rect(0,0,1,1));
                        }
                        var bmp=new RenderTargetBitmap(1,1,96,96,PixelFormats.Pbgra32);
                        bmp.Render(visual);
                        var pixel=new int[1];
                        bmp.CopyPixels(pixel,4,0);
                        samples.Add(pixel[0]&255);
                    }
                    var show=typeof(MainWindow).GetMethod("ShowPanel",BindingFlags.NonPublic|BindingFlags.Instance)!;
                    foreach(string name in new[]{"Menu","Settings","Look","None","Menu","None"}){
                        show.Invoke(window,[Enum.Parse(show.GetParameters()[0].ParameterType,name)]);
                        foreach(int ms in new[]{45,55,80,140,300}){Pump(ms);SampleBand(0);SampleBand(.5);SampleBand(1);}
                    }
                    Console.WriteLine($"Top/middle/bottom blue {samples.Min()}..{samples.Max()} target {blue&255} over {samples.Count} samples");
                    if(samples.Any(x=>Math.Abs(x-(blue&255))>4))throw new Exception("Top edge changed brightness");
                    var split=new LinearGradientBrush(Colors.Red,Colors.Blue,0);
                    split.GradientStops[0].Offset=.5;
                    split.GradientStops[1].Offset=.5;
                    marker.Background=split;
                    Pump(650);
                    samples.Clear();
                    foreach(string name in new[]{"Menu","Settings","Look","None","Menu","None"}){
                        show.Invoke(window,[Enum.Parse(show.GetParameters()[0].ParameterType,name)]);
                        foreach(int ms in new[]{40,50,65,90,120,190,300}){Pump(ms);SampleBand(.5);}
                    }
                    Console.WriteLine($"Split background blue {samples.Min()}..{samples.Max()} over {samples.Count} samples");
                    if(samples.Max()-samples.Min()>12)throw new Exception("Background edge shifted");
                    marker.Background=Brushes.White;
                    marker.Content=new TextBlock{
                        Text=string.Join("\n",Enumerable.Repeat("Текст  HTML  012345  Текст  HTML  012345",14)),
                        FontSize=24,FontWeight=FontWeights.Bold,Foreground=Brushes.Black,
                        TextAlignment=TextAlignment.Center,LineHeight=38,LineStackingStrategy=LineStackingStrategy.BlockLineHeight
                    };
                    if(Environment.GetCommandLineArgs().Contains("--sharp-text")){
                        var sharp=(double[])a.Clone();
                        sharp[4]=1;
                        typeof(GlassSession).GetMethod("Apply",flags)!.Invoke(null,[sharp]);
                    }
                    Pump(750);
                    var rows=new List<byte[]>();
                    int width=Math.Min(88,(int)(first.Width/dpi.DpiScaleX)-32);
                    const int height=16;
                    var anchor=window.Body.PointToScreen(new Point(window.Body.PillInside.Box.X+window.Body.PillInside.Box.Width/2,
                        window.Body.PillInside.Box.Top+6));
                    var fixedBox=new Rect(anchor.X-width*dpi.DpiScaleX/2,anchor.Y,width*dpi.DpiScaleX,height*dpi.DpiScaleY);
                    foreach(string name in new[]{"Menu","Settings","Look","None","Menu","None"}){
                        show.Invoke(window,[Enum.Parse(show.GetParameters()[0].ParameterType,name)]);
                        foreach(int ms in new[]{40,60,90,120,190,300,300}){
                            Pump(ms);
                            var view=new Rect(window.Body.PointFromScreen(fixedBox.TopLeft),window.Body.PointFromScreen(fixedBox.BottomRight));
                            var visual=new DrawingVisual();
                            using(var dc=visual.RenderOpen())dc.DrawRectangle(new VisualBrush(window.Body){
                                ViewboxUnits=BrushMappingMode.Absolute,Viewbox=view
                            },null,new Rect(0,0,width,height));
                            var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
                            bmp.Render(visual);
                            var row=new byte[width*height*4];
                            bmp.CopyPixels(row,width*4,0);
                            rows.Add(row);
                        }
                    }
                    var sheet=BitmapSource.Create(width,height*rows.Count,96,96,PixelFormats.Pbgra32,null,rows.SelectMany(x=>x).ToArray(),width*4);
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(sheet));
                    Directory.CreateDirectory("out/GlassBench");
                    using(var output=File.Create("out/GlassBench/text.png"))encoder.Save(output);
                    var diffs=rows.Select(row=>Enumerable.Range(0,width*height).Average(i=>Math.Abs(row[i*4]-rows[0][i*4]))).ToArray();
                    Console.WriteLine($"Text {width}x{height}, {rows.Count} frames, worst mean delta {diffs.Max():F2}");
                    if(diffs.Max()>3)throw new Exception("Text shifted");
                }finally{marker.Close();}
            }
            for(int i=0;i<9;i++){
                var v=(double[])a.Clone();v[0]=i;
                typeof(GlassSession).GetMethod("Apply",flags)!.Invoke(null,[v]);
                Pump(420);
                var count=((System.Collections.IDictionary)Field("images")!).Count;
                Console.WriteLine($"Mode {i} frames {count}");
                if(!GlassSession.Active||i!=6&&i!=8&&count==0 || i==8&&count!=0)throw new Exception("Missing frame");
            }
            ((System.Diagnostics.Process)Field("lab")!).CloseMainWindow();
            Pump(650);
            if(GlassSession.Active||window.GlassStrip.Children.OfType<RadioButton>().Last().IsChecked!=(Settings.Glass && Settings.TransparentGlass))throw new Exception("Restore failed");
            Console.WriteLine("Restored");
            return 0;
        }finally{GlassSession.Stop();window.Close();}
    }
}
