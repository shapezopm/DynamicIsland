using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using System.IO;
using DynamicIsland;

internal static partial class HolidayProbe
{
    // WPF geometry and particle samples, independent of the installed user's clock,
    // settings and media. Sample both directions, including early reversals.
    static void CheckWinterMotion(string directory)
    {
        Directory.CreateDirectory(directory);
        var border=new WinterBorder();
        double worstGap=0, worstMotion=0;
        var seen=new Dictionary<int,double[]>();
        int stable=0;
        var shape=new Rect(0,0,320,350);
        for(int frame=0;frame<=320;frame++){
            int t=frame<=160?frame:320-frame;
            double height=34+t*2.7;
            var box=new Rect(0,0,320,height);
            border.Build(box,Math.Min(34,height/2),true);
            var positions=Enumerable.Range(0,border.LampCount).Select(i=>border.LampRect(i))
                .Where(r=>r.Top+r.Height*.5>height-9 && Math.Abs(r.Left+r.Width*.5-160)<82)
                .Select(r=>r.Left+r.Width*.5-160).OrderBy(n=>n).ToArray();
            if(positions.Length==0) throw new InvalidOperationException("No lights on lower edge");
            worstGap=Math.Max(worstGap,positions.Min(Math.Abs));
            if(frame<=160)seen[t]=positions;
            else if(seen[t].SequenceEqual(positions))stable++;
            if(t>0 && frame<=160){
                var previous=seen[t-1];
                foreach(double p in positions.Where(x=>Math.Abs(x)<50))
                    worstMotion=Math.Max(worstMotion,previous.Min(x=>Math.Abs(x-p)));
            }
        }
        Console.WriteLine($"Lower edge: nearest centre lamp max offset {worstGap:F2} DIP, drift per step {worstMotion:F2} DIP, identical return {stable}/160");
        Check(worstGap<.01 && worstMotion<.01 && stable==160,"lower centre anchor fixed through 160 opening and closing sizes");
        // Compare rendered fibres, not just lamp coordinates. Once thickness
        // is capped, resizing both dimensions must preserve these exact pixels.
        var patch=new RenderTargetBitmap(80,10,96,96,PixelFormats.Pbgra32);
        var view=new DrawingVisual();
        byte[] reference=new byte[80*10*4],current=new byte[80*10*4];
        int maxChanged=0;
        for(int frame=0;frame<81;frame++){
            int t=frame<41?frame:80-frame;
            var bounds=new Rect(0,0,254+2*t,310+3*t);
            border.Build(bounds,34,true);
            using(var dc=view.RenderOpen()){
                dc.PushTransform(new TranslateTransform(40-bounds.Width*.5,10-bounds.Height));
                border.Fibres(dc,0);dc.Pop();
            }
            patch.Clear();patch.Render(view);patch.CopyPixels(current,80*4,0);
            if(frame==0){Array.Copy(current,reference,current.Length);continue;}
            int changed=0;
            for(int i=0;i<current.Length;i+=4)
                if(Math.Abs(current[i+1]-reference[i+1])>2 || Math.Abs(current[i+3]-reference[i+3])>2)changed++;
            maxChanged=Math.Max(maxChanged,changed);
        }
        Console.WriteLine($"Lower fibre patch: {maxChanged}/800 pixels shifted beyond 2/255; opaque={reference.Where((v,i)=>i%4==3&&v>0).Count()}");
        Check(maxChanged<4 && reference.Where((v,i)=>i%4==3&&v>0).Count()>100,"rendered bottom-centre fibre pattern stays locked in both dimensions");
        var shapes=Enumerable.Range(0,80).Select(i=>new Rect(0,0,110+2.7*i,34+5.6*i)).Select(b=>(b,g:Squircle.Of(b,Math.Min(34,b.Height*.5)))).ToArray();
        for(int pass=0;pass<2;pass++){
            var startBytes=GC.GetAllocatedBytesForCurrentThread();
            var timer=Stopwatch.StartNew();
            for(int n=0;n<6;n++)foreach(var pair in shapes)border.Build(pair.b,Math.Min(34,pair.b.Height*.5),true);
            timer.Stop();
            if(pass==1)Console.WriteLine($"Geometry build only, per frame: {timer.Elapsed.TotalMilliseconds/480:F3} ms; {(GC.GetAllocatedBytesForCurrentThread()-startBytes)/480} managed bytes");
        }

        foreach(int width in new[]{76,108,210,346}){
            var dust=new SnowDust();
            var box=new Rect(0,0,width,34);
            var outline=Squircle.Of(box,17);
            var surface=new DrawingVisual();
            var target=new RenderTargetBitmap(width,34,96,96,PixelFormats.Pbgra32);
            var pixels=new byte[width*34*4];
            var sectors=new int[12];
            int full=0, occupied=0;
            for(int frame=0;frame<100;frame++){
                dust.Step(.033,box,40,1,false,45);
                using(var dc=surface.RenderOpen()){
                    dc.PushClip(outline);dust.Paint(dc,box,2,45);dc.Pop();
                }
                target.Clear();target.Render(surface);target.CopyPixels(pixels,width*4,0);
                int hits=0;
                for(int y=1;y<33;y++)for(int x=0;x<width;x++){
                    if(pixels[(y*width+x)*4+3]<17)continue;
                    hits|=1<<(4*(y*3/34)+x*4/width);
                }
                if(((hits|hits>>4|hits>>8)&15)==15)full++;
                for(int k=0;k<12;k++)if((hits&(1<<k))!=0){occupied++;sectors[k]++;}
            }
            Check(full>=95 && occupied>=800 && sectors.Min()>=40,$"snow fills width and height at {width} DIP");
            Console.WriteLine($"Snow {width}: all four columns visible {full}%, mean occupied cells {occupied*.01:F2}/12, minimum cell visibility {sectors.Min()}%");
        }
        CheckSatelliteMotion();
    }

    // True WPF satellite HWNDs, offscreen, with no monitor/service changes.
    // The test runner already isolated HKCU and detached startup services.
    static void CheckSatelliteMotion()
    {
        var host=Application.Current.Windows.OfType<MainWindow>().Single();
        var type=typeof(MainWindow);
        var screens=(System.Collections.IList)type.GetField("_screens",Private)!.GetValue(host)!;
        var ctor=screens.GetType().GetGenericArguments()[0].GetConstructors().Single();
        var kind=ctor.GetParameters()[1].ParameterType;
        var sync=type.GetMethod("RefreshHoliday",Private)!;
        var areas=type.GetProperty("VisibleHolidayAreas",Private)!;
        var config=Settings.Holiday;
        var labels=new[]{"Main","Weather","Discord","Clock","Timer","Record"};
        var rims=new List<(string Label,Window Window,System.Windows.Controls.Border Border)>();
        var objects=new List<object>();
        var savedOpacity=host.Root.Opacity;
        void Sync()=>sync.Invoke(host,null);
        try{
            config.Enabled=config.Tinsel=config.Lights=true;
            config.Main=config.WeatherIsland=config.Discord=config.Clock=config.Obs=true;
            foreach(string name in labels){
                var text=new System.Windows.Controls.TextBlock{Text=name};
                var grid=new System.Windows.Controls.Grid();grid.Children.Add(text);
                var b=new System.Windows.Controls.Border{Padding=new Thickness(13,0,13,0),BorderThickness=new Thickness(1),
                    BorderBrush=Brushes.Silver,CornerRadius=new CornerRadius(17),Child=grid};
                var w=new Window{Left=SystemParameters.VirtualScreenLeft-4096,Top=SystemParameters.VirtualScreenTop-4096,
                    Width=118,Height=34,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
                    ShowActivated=false,AllowsTransparency=true,Background=Brushes.Transparent,Content=b};
                w.Show();w.UpdateLayout();
                var sat=ctor.Invoke(new object?[]{null,Enum.Parse(kind,name),w,text,IntPtr.Zero,0,false,false});
                screens.Add(sat);objects.Add(sat);rims.Add((name,w,b));
            }
            Sync();
            Check(rims.All(s=>s.Border.BorderBrush==null),"all six remote surface roles receive tinsel");
            host.Root.Opacity=0;Sync();
            Check(rims.All(s=>s.Border.BorderBrush==null),"hiding only the home surface leaves visible satellites decorated");
            config.Main=config.Discord=config.WeatherIsland=config.Obs=false;Sync();
            Check(rims.All(s=>(s.Border.BorderBrush==null)==(s.Label is "Timer" or "Clock")),"clock setting selects remote clock and timer only");
            foreach(var item in rims)item.Window.Hide();
            Sync();
            Check(Convert.ToInt32(areas.GetValue(host))==0 && rims.All(s=>s.Border.BorderBrush!=null),"hiding all satellites suspends their independent rims");
            rims[2].Window.Show();config.Discord=true;Sync();
            Check(rims[2].Border.BorderBrush==null && Convert.ToInt32(areas.GetValue(host))==Convert.ToInt32(Enum.Parse(kind,"Discord")),"remote Discord resumes without waking local surface");
            config.Enabled=false;Sync();
            Check(rims.All(s=>s.Border.BorderBrush!=null),"master off restores every original remote border");
        }finally{
            foreach(var sat in objects)screens.Remove(sat);
            foreach(var item in rims)item.Window.Close();
            host.Root.Opacity=savedOpacity;
            config.Enabled=false;config.Main=config.WeatherIsland=config.Discord=config.Clock=config.Obs=true;
            Sync();
        }
    }
}
