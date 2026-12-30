using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;
using DynamicIsland.Discord;

internal static partial class HolidayProbe
{
    // Called after HolidayProbe has redirected HKCU and detached the real startup services.
    static void RunScope(MainWindow window, string outDir)
    {
        const int main=1, weather=2, voice=4, clocks=16|32, obs=64;
        int[] flags=[main,weather,voice,clocks,obs];
        string[] names=["Main","WeatherIsland","Discord","Clock","Obs"];
        bool bottomMax=Environment.GetCommandLineArgs().Contains("--holiday-scope-bottom");
        if(bottomMax)outDir=Path.Combine(outDir,"bottom-130");
        var o=Settings.Holiday;
        Directory.CreateDirectory(outDir);
        var type=typeof(MainWindow);
        FieldInfo Field(string name)=>type.GetField(name,Private)!;
        object? Call(string name,params object?[] args)=>type.GetMethod(name,Private)!.Invoke(window,args);
        int Areas(string name)=>Convert.ToInt32(type.GetProperty(name,Private)!.GetValue(window));
        static int Mask(Settings.HolidayOptions c)=>(c.Main?main:0)|(c.WeatherIsland?weather:0)|
            (c.Discord?voice:0)|(c.Clock?clocks:0)|(c.Obs?obs:0);
        static void SetProperty(object service,string property,object? value)=>
            service.GetType().GetProperty(property)!.SetValue(service,value);
        void Settle(int ms=500){Pump(ms);window.UpdateLayout();}
        void Panel(string name)=>Call("ShowPanel",Enum.Parse(Field("_panel").FieldType,name));
        void Morph(string name)
        {
            var field=Field("_view");
            if(field.GetValue(window)!.ToString()!=name)Call("MorphTo",Enum.Parse(field.FieldType,name));
            Call("UpdateTargets");
            Settle(740);
        }
        FrameworkElement Page(string name)=>(FrameworkElement)((System.Collections.IDictionary)Field("_views").GetValue(window)!)[Enum.Parse(Field("_view").FieldType,name)]!;
        T Part<T>(string name) where T:FrameworkElement=>(T)Page("Holiday").FindName("Holiday"+name);
        void Tap(string name,int delay=430)
        {
            var button=Part<Button>(name);
            RevealRow(window,Page("Holiday"),button,"ScrollHoliday");Settle(40);
            Check(button.IsVisible && button.IsEnabled,"scope control "+name);
            Click(button);
            Settle(delay);
        }
        void Shot(string name)
        {
            var root=(FrameworkElement)window.Content;
            var bounds=window.Pill.Clip.Bounds;
            foreach(var r in new[]{window.Body.BubbleInside.Box,window.Body.OppositeBubbleInside.Box,window.Body.ClockRailInside.Box})
                if(!r.IsEmpty)bounds.Union(r);
            var clip=window.Island.TransformToAncestor(root).TransformBounds(bounds);
            clip.Inflate(8,8);
            int width=(int)Math.Ceiling(clip.Width),height=(int)Math.Ceiling(clip.Height);
            var brush=new VisualBrush(root){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=clip,Stretch=Stretch.Fill};
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())dc.DrawRectangle(brush,null,new Rect(0,0,width,height));
            var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(visual);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var stream=File.Create(Path.Combine(outDir,"scope-"+name+".png"));
            encoder.Save(stream);
        }
        int all=flags.Sum();
        Check(Mask(o)==all && !o.Enabled,"default destinations without enabling the theme");
        using(var sandbox=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(AppProfile.SettingsKey)){
            sandbox.SetValue("Holiday2027","{\"Enabled\":true,\"Trim\":2,\"Intensity\":63}");
            var migrated=Settings.HolidayOptions.Load();
            Check(Mask(migrated)==all && migrated.Enabled && migrated.Trim==2 && migrated.Intensity==63,
                "pre-location profile keeps enabled theme and choices");
            o.Save();
        }
        Check(WelcomeLanguages.All.All(l=>l.Strings.TryGetValue("holiday.scope",out var row)&&row.Split('|').Length==6&&
            row.Split('|').All(s=>!string.IsNullOrWhiteSpace(s))),"all location labels translated");
        if(bottomMax){
            Settings.Scale=130;
            ((Spring)Field("_userScale").GetValue(window)!).Snap(1.3);
            Field("_dockSide").SetValue(window,1);
            Call("UpdateTargets");
        }
        Panel("Look");Settle(800);
        if(bottomMax)Check(Math.Abs(window.DockTurn.Angle-180)<.01 &&
            Math.Abs(((Spring)Field("_userScale").GetValue(window)!).Value-1.3)<.001,
            "bottom dock at 130%");
        var link=(Button)Page("Look").FindName("HolidayRow");
        RevealRow(window,Page("Look"),link,"ScrollLook");Settle(120);Click(link);Settle(800);
        Tap("Enabled");Check(o.Enabled,"theme enabled");
        Rect Shell()=>window.Pill.TransformToAncestor((FrameworkElement)window.Content)
            .TransformBounds(window.Pill.Clip.Bounds);
        Rect shellBefore=Shell();
        double initialHeight=window.Pill.Clip.Bounds.Height;
        Tap("Scope");
        Check(Part<Border>("ScopeTiles").IsVisible,"locations expanded");
        Shot("settings");
        // Gray code toggles one button at a time, visiting all independent subsets.
        int wanted=all;
        var observed=new HashSet<int>();
        for(int i=0;i<32;i++)
        {
            if(i!=0){
                int bit=System.Numerics.BitOperations.TrailingZeroCount((uint)i);
                wanted^=flags[bit];
                Click(Part<Button>(names[bit]));
                Pump(20);
            }
            var restored=Settings.HolidayOptions.Load();
            if(Mask(o)!=wanted||Mask(restored)!=wanted||Areas("HolidayAreas")!=wanted)
                throw new InvalidOperationException($"Location mismatch at {i}: expected {wanted}, live {Mask(o)}, disk {Mask(restored)}, applied {Areas("HolidayAreas")}");
            string count=Part<Digits>("ScopeValue").Text.Replace(" ","");
            if(count!=$"{flags.Count(f=>(wanted&f)!=0)}/5")throw new InvalidOperationException("Location count: "+count);
            observed.Add(wanted);
            if(wanted==(main|voice|clocks)){Settle(300);Shot("selected");}
        }
        Check(observed.Count==32,"32 location subsets apply and reload, each click changes only one group");
        Tap("Enabled");
        Check(!o.Enabled&&Mask(Settings.HolidayOptions.Load())==wanted,"master off preserves selection");
        Tap("Enabled");
        Check(o.Enabled&&Mask(o)==wanted,"master on restores selection");
        foreach(var i in Enumerable.Range(0,names.Length))if((wanted&flags[i])==0)Tap(names[i],90);
        Check(Mask(o)==all,"all destinations restored");
        void Scroll(int notches){Call("ScrollHoliday",notches);Settle(640);}
        double Overflow()=>(double)type.GetProperty("HolidayOverflow",Private)!.GetValue(window)!;
        var rows=Part<RowList>("Rows");
        var page=Page("Holiday");
        var move=(TranslateTransform)page.FindName("HolidayMove");
        var top=(GradientStop)page.FindName("HolidayEdgeTop");
        var bottom=(GradientStop)page.FindName("HolidayEdgeBottom");
        Check(Overflow()>0,"expanded locations panel overflows");
        Scroll(-100);
        Check(Math.Abs(move.Y)<.5 && top.Color.A==255 && bottom.Color.A<255,"scroll starts with bottom fade");
        Scroll(1);
        Check(move.Y<0 && top.Color.A<255,"upper edge fades after one notch");
        bool NearEdge(FrameworkElement row,bool upper){
            var r=row.TransformToAncestor(page).TransformBounds(new Rect(row.RenderSize));
            return r.Bottom>0 && r.Top<initialHeight && row.ActualHeight>1 &&
                (upper ? r.Top<55 : r.Bottom>initialHeight-55) &&
                row.RenderTransform is ScaleTransform scale && scale.ScaleX<.999 && scale.ScaleX>=.799 &&
                Math.Abs(scale.ScaleY-scale.ScaleX)<.001;
        }
        Check(rows.Children.OfType<FrameworkElement>().Any(row=>NearEdge(row,true)) &&
            rows.Children.OfType<FrameworkElement>().Any(row=>NearEdge(row,false)),
            "visible rows shrink uniformly at both edges");
        Scroll(1);
        Check(Part<RowList>("ScopeRows").Children.OfType<Button>().Any(row=>NearEdge(row,true)),
            "nested destination rows also shrink near the upper edge");
        Shot("scroll");
        Scroll(100);
        var last=Part<Button>("Fireworks");
        Rect final=last.TransformToAncestor(page).TransformBounds(new Rect(last.RenderSize));
        Check(Math.Abs(move.Y+Overflow())<.5 && bottom.Color.A==255 && final.Bottom<=initialHeight+.5 &&
            final.Top>0 && Math.Abs(final.Height-last.ActualHeight)<.2,"bottom row fits at full size");
        Shot("bottom");
        Scroll(-100);
        Tap("Scope");
        foreach(string name in new[]{"Scope","Trim","Glow","Flake","Weather"}){
            double largestChange=0;
            void ObserveShell(object? sender,EventArgs e){
                Rect now=Shell();
                largestChange=Math.Max(largestChange,new[]{Math.Abs(now.Left-shellBefore.Left),
                    Math.Abs(now.Top-shellBefore.Top),Math.Abs(now.Right-shellBefore.Right),
                    Math.Abs(now.Bottom-shellBefore.Bottom)}.Max());
            }
            CompositionTarget.Rendering+=ObserveShell;
            try{Tap(name);}finally{CompositionTarget.Rendering-=ObserveShell;}
            ObserveShell(null,EventArgs.Empty);
            Check(Part<Border>(name+"Tiles").IsVisible && largestChange<.75,
                name+" expands without moving or resizing the shell");
            Scroll(-100);
        }
        Field("_hovered").SetValue(window,true);Call("QueueNavigateBack");Settle();
        Field("_hovered").SetValue(window,false);
        Check(Field("_view").GetValue(window)!.ToString()=="Holiday" && Field("_holidayOpen").GetValue(window)==null,
            "hardware back closes choices");
        // Change direction mid-slide: the same shared scheduler must not leave
        // a stale completion callback hiding the newly reopened option panel.
        var scopeButton=Part<Button>("Scope");
        Click(scopeButton);Pump(70);Click(scopeButton);Pump(60);Click(scopeButton);Settle();
        var scopeTiles=Part<Border>("ScopeTiles");
        var scopeArrow=(Icon)page.FindName("HolidayScopeArrow");
        Check(scopeTiles.IsVisible && Math.Abs(scopeTiles.Height-208)<.5 &&
            Math.Abs(((RotateTransform)scopeArrow.RenderTransform).Angle-90)<.5,
            "rapid open-close-open restores the panel and chevron");
        Click(scopeButton);Settle();
        Check(scopeTiles.Visibility==Visibility.Collapsed &&
            move.Y<=.5 && move.Y>=-Overflow()-.5 &&
            Math.Abs(((RotateTransform)scopeArrow.RenderTransform).Angle)<.5,
            "collapsed scope clamps scroll and resets the chevron");
        Tap("Back");
        Check(Field("_view").GetValue(window)!.ToString()=="Look","header back returns to Look");
        RevealRow(window,Page("Look"),link,"ScrollLook");Click(link);Settle(740);
        Check(!scopeTiles.IsVisible && Math.Abs(move.Y)<.5 &&
            Part<Digits>("ScopeValue").Text=="5 / 5","reentry starts at the top with persisted selection");
        Tap("Back");
        Panel("None");Settle(850);

        void Filter(int selected,int expected,string name)
        {
            o.Main=(selected&main)!=0;o.WeatherIsland=(selected&weather)!=0;o.Discord=(selected&voice)!=0;
            o.Clock=(selected&clocks)!=0;o.Obs=(selected&obs)!=0;
            Call("RefreshHoliday");Settle(180);
            int visible=Areas("VisibleHolidayAreas");
            if((visible&clocks)!=0)visible|=clocks;
            Check(visible==expected,$"{name} shows {visible}, expected {expected}");
        }
        // Feed the normal placement path local data; no Discord, OBS, weather or alarm service is started.
        o.Glow=0;o.Snow=false;o.Tinsel=o.Lights=true;
        Settings.ClockActivitiesInline=false;
        Settings.ClockActivityPlacement=0;
        var weatherService=Field("_weather").GetValue(window)!;
        var recording=Field("_obs").GetValue(window)!;
        var countdown=(Countdown)Field("_countdown").GetValue(window)!;
        var stopwatch=(Stopwatch)Field("_clockStopwatch").GetValue(window)!;
        var discord=Field("_discord").GetValue(window)!;
        Settings.MiniWeatherSeparate=true;Settings.MiniComponents|=MiniComponent.Weather;
        Settings.Weather=true;
        var report=new WeatherService.Report(-7,-9,4,Sky.Snow,false,[]);
        SetProperty(weatherService,"Now",report);
        SetProperty(weatherService,"State",WeatherService.Stage.Ready);
        countdown.Start(TimeSpan.FromMinutes(8));window.BubbleText.Text="8:00";
        Morph("Idle");
        Check(!window.Body.BubbleInside.Box.IsEmpty && !window.Body.ClockRailInside.Box.IsEmpty,"weather and clock occupy separate rails");
        Filter(all,main|weather|clocks,"clock and weather");
        Shot("weather-timer");
        Filter(weather,weather,"weather alone");Shot("weather-only");
        Filter(clocks,clocks,"clock alone");Shot("timer-only");
        Filter(0,0,"empty selection");
        SetProperty(recording,"Recording",true);
        window.BubbleRecordText.Text="1:23";
        Morph("Idle");
        Filter(obs,obs,"recording within shared bubble");Shot("obs-only");
        Filter(weather,weather,"weather within shared bubble");Shot("shared-weather");
        Filter(all,main|weather|obs|clocks,"all shared segments");Shot("shared");
        SetProperty(recording,"Recording",false);
        SetProperty(weatherService,"Now",null);Settings.MiniWeatherSeparate=false;
        Settings.ClockActivityPlacement=1;Morph("Idle");
        Filter(clocks,clocks,"below timer");
        Settings.ClockActivitiesInline=true;Morph("Idle");
        Filter(clocks,clocks,"inline timer");Shot("inline-timer");
        Filter(main,main,"inline main");Shot("inline-main");
        Settings.ClockActivitiesInline=false;Settings.ClockActivityPlacement=0;
        countdown.Stop();
        stopwatch.Start();Call("UpdateCompactStopwatch");Morph("Idle");
        Filter(clocks,clocks,"stopwatch in clock group");Shot("stopwatch");
        stopwatch.Reset();
        var alarm=Field("_nextClockAlarm");
        var ctor=alarm.FieldType.GetConstructors().First();
        var due=DateTimeOffset.Now.AddHours(2);
        object?[] alarmValues=[Guid.NewGuid(),TimeOnly.FromDateTime(due.LocalDateTime),"Test",due,
            ..ctor.GetParameters().Skip(4).Select(p=>p.DefaultValue)];
        alarm.SetValue(window,ctor.Invoke(alarmValues));Call("UpdateCompactAlarm");Morph("Idle");
        Filter(clocks,clocks,"alarm in clock group");Shot("alarm");
        alarm.SetValue(window,null);
        var oldVoice=discord.GetType().GetProperty("Voice")!.GetValue(discord);
        Settings.DiscordEnabled=Settings.DiscordVoice=Settings.DiscordMusicBubble=true;
        var peers=new[]{new VoiceMember("1","Ada",null,false,false,false,false,false,false,false,false,null,false),
                        new VoiceMember("2","Alex",null,true,false,false,false,false,false,false,false,null,false)};
        SetProperty(discord,"Voice",new VoiceState(new VoiceChannel("1","Test",null,null,2),peers,false,false));
        Call("SyncVoiceCompact",new object?[]{null});
        Field("_lastCallTrackAt").SetValue(window,DateTime.UtcNow);
        Morph("Media");Call("UpdateCallVoiceTarget");Call("UpdateTargets");Settle(700);
        Check(!window.Body.OppositeBubbleInside.Box.IsEmpty,"detached Discord strip present");
        Filter(voice,voice,"Discord strip alone");Shot("discord-only");
        Filter(main,main,"media without Discord");Shot("media-only");
        Settings.DiscordMusicBubble=false;Call("UpdateCallVoiceTarget");Morph("Voice");
        Filter(voice,voice,"compact voice");Shot("voice");
        SetProperty(discord,"Voice",oldVoice);
        foreach(var (view,role) in new[]{("IdleBig",clocks),("TimerBig",clocks),("ClockAlarm",clocks),("ClockStopwatch",clocks),
            ("RecordBig",obs),("VoiceBig",voice),("Weather",weather),("Menu",main)}){
            Morph(view);
            Filter(role,role,view);Shot("expanded-"+view);
            Filter(all^role,0,view+" excluded");
        }
        o.Enabled=false;
        Call("RefreshHoliday");
    }
}
