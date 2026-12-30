using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using DynamicIsland;

// Executed only within HolidayProbe's process-private registry and isolated,
// nonactivated visual window. Mock data, no weather/media/Discord/OBS services.
internal static partial class HolidayProbe
{
    static int CheckSnowCadence(MainWindow window,Action<string> panel,Action<string> shot)
    {
        object? Read(object? o,string n)=>o?.GetType().GetField(n,Private)!.GetValue(o);
        object? Field(string n)=>Read(window,n);
        object? Call(string n,params object[] args)=>typeof(MainWindow).GetMethod(n,Private)!.Invoke(window,args);
        void Settle(int ms=640){Pump(ms);window.UpdateLayout();}

        window.Left=SystemParameters.WorkArea.Left+8;
        window.Top=SystemParameters.WorkArea.Top+Math.Min(SystemParameters.WorkArea.Height*.40,280);
        window.IsHitTestVisible=false;
        window.Topmost=false;
        Settings.Mode=IslandMode.Normal;
        Settings.Scale=100;
        Settings.GuideGlass=0;
        var config=Settings.Holiday;
        config.Enabled=config.Tinsel=config.Lights=config.Snow=true;
        config.Main=config.Clock=config.WeatherIsland=config.Discord=config.Obs=true;
        config.Trim=0;config.Glow=2;config.Flake=1;config.Speed=52;config.Intensity=99;config.Weather=4;config.Wind=false;
        Settings.MiniWeatherSeparate=true;Settings.MiniComponents|=MiniComponent.Weather;Settings.Weather=true;
        var weather=Field("_weather")!;
        weather.GetType().GetProperty("Now")!.SetValue(weather,new WeatherService.Report(-7,-9,4,Sky.Snow,false,[]));
        weather.GetType().GetProperty("State")!.SetValue(weather,WeatherService.Stage.Ready);
        panel("None");Call("UpdateTargets");Call("RefreshHoliday");Settle(1800);
        using var process=Process.GetCurrentProcess();
        void Measure(string label,bool moving,bool economical=false){
            Call("RefreshHoliday");Settle(800);
            var surface=Read(Field("_festive"),"main");
            var dust=Read(surface,"dust");
            var items=(Array)Read(dust,"items")!;
            var phaseField=items.GetType().GetElementType()!.GetField("Phase")!;
            var depthField=items.GetType().GetElementType()!.GetField("Depth")!;
            double Phase()=>(double)phaseField.GetValue(items.GetValue(0))!;
            double initial=Phase(),last=initial,depth=(double)depthField.GetValue(items.GetValue(0))!;
            int updates=0,frames=0;
            TimeSpan? renderTime=null;
            double compact=Math.Clamp((106-window.Pill.Clip.Bounds.Height)/72,0,1);
            process.Refresh();
            var start=process.TotalProcessorTime;var watch=Stopwatch.StartNew();
            void Frame(object? o,EventArgs e){
                if(e is RenderingEventArgs r){
                    if(renderTime==r.RenderingTime)return;
                    renderTime=r.RenderingTime;
                }
                frames++;double p=Phase();if(p!=last){updates++;last=p;}
            }
            CompositionTarget.Rendering+=Frame;
            try{Pump(3600);}finally{CompositionTarget.Rendering-=Frame;}
            process.Refresh();double sec=watch.Elapsed.TotalSeconds;
            double speed=(Phase()-initial)/((.6+depth)*(1-.32*compact)*sec);
            Console.WriteLine($"CADENCE {label} shape={window.Pill.Clip.Bounds} satellite={window.Body.BubbleInside.Box} cpu={(process.TotalProcessorTime-start).TotalMilliseconds/sec/10:F1}% private={process.PrivateMemorySize64/1048576d:F1}MiB callbacks={frames/sec:F1}/s snow-updates={updates/sec:F1}/s sim-speed={speed:F3} wall={sec:F2}s");
            if(!moving||!SystemParameters.ClientAreaAnimation)
                Check(updates==0 && speed==0,label+" stops");
            else{
                Check(speed>.85 && speed<1.15,label+" real-time fall speed");
                if(economical)Check(updates/sec<=14 && updates>0,label+" power-saving cadence");
                else Check(updates>0 && updates>=Math.Max(1,frames-3)*.90,label+" follows delivered compositor frames");
            }
            if(label!="hidden")shot(label);
        }
        Check(!window.Body.BubbleInside.Box.IsEmpty,"separate synthetic weather pill");
        Measure("compact-normal",true);Settings.Mode=IslandMode.Economy;Measure("compact-economy",true,true);
        Settings.Mode=IslandMode.Normal;config.Snow=false;Measure("compact-static",false);
        config.Snow=true;PanelMenu();Settle(850);Measure("expanded-normal",true);
        Settings.Mode=IslandMode.Economy;Measure("expanded-economy",true,true);
        Settings.Mode=IslandMode.Normal;panel("None");Settle(700);
        window.Hide();Settle();Measure("hidden",false);
        return 0;
        void PanelMenu()=>panel("Menu");
    }
}
