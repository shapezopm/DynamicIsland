using System.Diagnostics;
using System.Runtime.InteropServices;
using DynamicIsland;
using Microsoft.Win32;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static partial class HolidayProbe
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
    static int checks;
    static void Check(bool yes, string name)
    {
        if(!yes)Console.WriteLine("FAIL "+name);
        if (!yes) throw new InvalidOperationException(name);
        Console.WriteLine($"PASS {++checks:00} {name}");
    }
    static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
    static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));

    // Appearance and New Year share a spring-driven viewport rather than ScrollViewer.
    static void RevealRow(MainWindow window,FrameworkElement page,FrameworkElement row,string scrollMethod)
    {
        for(int i=0;i<8;i++){
            window.UpdateLayout();
            var box=row.TransformToAncestor(page).TransformBounds(new Rect(row.RenderSize));
            if(box.Top>=-.5 && box.Bottom<=page.ActualHeight+.5)return;
            typeof(MainWindow).GetMethod(scrollMethod,Private)!.Invoke(window,new object[]{box.Top<0?-1:1});
            Pump(460);
        }
        throw new InvalidOperationException("Row outside the settings viewport: "+row.Name);
    }

    // Map this test process only to an empty registry branch, including comparison fallback reads.
    [DllImport("advapi32.dll")]
    static extern int RegOverridePredefKey(nint key, nint replacement);

    internal static int Run(string[] args)
    {
        bool verify=args.Contains("--verify-holiday");
        var id=verify?Guid.ParseExact(args[^1],"N"):Guid.NewGuid();
        var path=@"Software\IslandHolidayQA\"+id.ToString("N");
        using var sandbox=Registry.CurrentUser.CreateSubKey(path);
        var hkcu=unchecked((nint)(int)0x80000001);
        if(RegOverridePredefKey(hkcu,sandbox.Handle.DangerousGetHandle())!=0)
            throw new InvalidOperationException("Failed to isolate registry");
        try
        {
            // The persistence probe remaps ALL HKCU to this unique hive first.
            // Use the real keys there to exercise Windows Run as well as app settings.
            bool persistence=args.Contains("--guide-persistence")||args.Contains("--verify-guide-persistence");
            AppContext.SetSwitch("DynamicIsland.Comparison",!persistence);
            if(args.Contains("--verify-guide-persistence"))return VerifyGuidePersistence();
            if(args.Contains("--season-policy"))return CheckSeasonPolicy();
            if(verify && args.Contains("--verify-system-locale")){Check(Settings.FollowWindows && Settings.UiLanguage==WelcomeLanguages.SystemChoice.Tag,"Windows system mode reloaded");return 0;}
            if(verify && args.Contains("--verify-language")){Check(Settings.UiLanguage=="ja"&&!Settings.FollowWindows,"Japanese manual language reloaded");return 0;}
            if(verify){
                Check(Settings.MidnightShown,"firework persisted across restart");
                Check(!Settings.Holiday.Enabled && Settings.Holiday.Trim==2 && Settings.Holiday.Intensity==37 &&
                    Settings.Holiday.Wind && Settings.Holiday.Glow==1,"saved choices after process restart");
                return 0;
            }
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            try{ if(args.Contains("--guide-persistence"))return CheckGuidePersistence(id); if(args.Contains("--season-edit-check"))return CheckSeasonEdit(args); if(args.Contains("--media-locale"))return MediaLocaleProbe.Run(); if(args.Contains("--pacing-math"))return CheckClockMath(); if(args.Contains("--core-geometry"))return GooCoreProbe.Run(); if(args.Contains("--guide-check"))return GuideProbe.Run(args); if(args.Contains("--guide-profile"))return ProbeGuideProfile(args[^1]); return Inspect(id); }finally{app.Shutdown();}
        }
        finally
        {
            if(RegOverridePredefKey(hkcu,0)!=0)throw new InvalidOperationException("Restoring registry");
            if(!verify)Registry.CurrentUser.DeleteSubKeyTree(path,false);
        }
    }

    static IEnumerable<T> Children<T>(DependencyObject root) where T:DependencyObject
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
            var child=VisualTreeHelper.GetChild(root,i);
            if(child is T item)yield return item;
            foreach(var descendant in Children<T>(child))yield return descendant;
        }
    }

    static int Inspect(Guid id)
    {
        Settings.UiLanguage="ru";
        Settings.GuideGlass=0;
        Check(!Settings.Holiday.Enabled,"default theme off");
        Check(WelcomeLanguages.All.All(l=>l.Strings.TryGetValue("holiday",out var row)&&row.Split('|').Length==24 && row.Split('|').All(s=>!string.IsNullOrWhiteSpace(s))),"translations");
        var window = new MainWindow { IsolatedVisualProbe = true, ShowActivated = false, Topmost = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = SystemParameters.VirtualScreenLeft - 4096,
            Top = SystemParameters.VirtualScreenTop - 4096 };
        MethodInfo M(string name) => typeof(MainWindow).GetMethod(name, Private)!;
        FieldInfo F(string name) => typeof(MainWindow).GetField(name, Private)!;
        object? Call(string name, params object?[] parameters) => M(name).Invoke(window,parameters);
        string FieldName(string name) => F(name).GetValue(window)?.ToString() ?? "(null)";
        void Set(string name, object? value) => F(name).SetValue(window,value);
        void Panel(string name) => Call("ShowPanel", Enum.Parse(F("_panel").FieldType,name));
        FrameworkElement Page(string name) => (FrameworkElement)((System.Collections.IDictionary)F("_views").GetValue(window)!)[Enum.Parse(F("_view").FieldType,name)]!;
        T Part<T>(string page, string name) where T: FrameworkElement => (T)Page(page).FindName(name);
        string View() => FieldName("_view");
        
        void Settle(int ms = 640) { Pump(ms); window.UpdateLayout(); }
        string outDir = Path.Combine(Environment.CurrentDirectory, "out", "HolidayQA");
        void Shot(string name,int dpi=96)
        {
            Directory.CreateDirectory(outDir);
            var root = (FrameworkElement)window.Content;
            Rect clip = window.Pill.TransformToAncestor(root).TransformBounds(window.Pill.Clip.Bounds);
            clip.Inflate(12,10);
            if (clip.IsEmpty || clip.Width<24 || clip.Height<24) throw new InvalidOperationException($"invalid capture crop {clip}");
            int width=(int)Math.Ceiling(clip.Width), height=(int)Math.Ceiling(clip.Height);
            var brush = new VisualBrush(root) { ViewboxUnits=BrushMappingMode.Absolute, Viewbox=clip,
                ViewportUnits=BrushMappingMode.Absolute, Viewport=new Rect(0,0,width,height), Stretch=Stretch.Fill,
                TileMode=TileMode.None, AlignmentX=AlignmentX.Left, AlignmentY=AlignmentY.Top };
            var scene = new DrawingVisual();
            using(var drawing=scene.RenderOpen()) drawing.DrawRectangle(brush,null,new Rect(0,0,width,height));
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(width*dpi/96d),(int)Math.Ceiling(height*dpi/96d),dpi,dpi,PixelFormats.Pbgra32);
            bmp.Render(scene);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var stream = File.Create(Path.Combine(outDir,name+".png")); encoder.Save(stream);
        }
        window.Loaded -= M("OnLoaded").CreateDelegate<RoutedEventHandler>(window);
        window.Root.Opacity=1;
        try
        {
            window.Show();
            Call("UpdateTargets");
            Call("StartShapeLoop");
            Settle();
            if(Environment.GetCommandLineArgs().Contains("--language-globe"))return CheckLanguageGlobe(window,Panel,Page,k=>Shot(k,144));
            if(Environment.GetCommandLineArgs().Contains("--time-weather-locales"))return CheckTimeWeatherLocale(window,Panel,Page,k=>Shot(k,144));
            if(Environment.GetCommandLineArgs().Contains("--settings-domain"))return CheckSettingsDomain(window,Panel,Page,k=>Shot(k));
            if(Environment.GetCommandLineArgs().Contains("--system-locale"))return CheckSystemLocale(window,Panel,Page,Shot);
            if(Environment.GetCommandLineArgs().Contains("--xaml-locales"))return CheckStaticLocale(window,Panel,Page,k=>Shot(k,120));
            if(Environment.GetCommandLineArgs().Contains("--locale-runtime"))return CheckLocaleRuntime(window,id,Panel,Page);
            if(Environment.GetCommandLineArgs().Contains("--shell-locales"))return CheckShellLocales(window,Panel,Page,k=>Shot(k));
            if(Environment.GetCommandLineArgs().Contains("--language-page"))return CheckLanguagePage(window,id,Panel,Page,k=>Shot(k,144));
            if(Environment.GetCommandLineArgs().Contains("--core-app")){
                var original=Settings.Scale;
                try
                {
                    foreach(int scale in new[]{85,100,115,130})
                    foreach(int side in new[]{0,1,2,3})
                    {
                        Settings.Scale=scale;
                        ((Spring)F("_userScale").GetValue(window)!).Snap(scale/100d);
                        Set("_dockSide",side);
                        Settings.GuideGlass=(scale+side)%4;
                        // Ordinary page command and real spring; reverse twice before either settles.
                        Panel("Menu"); Settle(48); Panel("Look"); Settle(60); Panel("Menu"); Settle(46); Panel("Look"); Settle(780);
                        var actual=window.Body.PillInside;
                        var expected=window.Pill.Clip.Bounds;
                        Check(View()=="Look" && expected.Width>280 && expected.Height>300 && actual.Radius>0 &&
                            Math.Abs(expected.Width-actual.Box.Width-2)<.1 && Math.Abs(expected.Height-actual.Box.Height-2)<.1,
                            "core route settled to shared shell at scale "+scale+" side "+side);
                        Check(Math.Abs(window.RootSize.ScaleX-scale/100d)<.01, "configured scale is honored");
                        Check(Math.Abs(window.DockTurn.Angle)%90<.1, "dock cardinal angle");
                    }
                    return 0;
                }
                finally { Settings.Scale=original;Settings.GuideGlass=0; }
            }
            if(Environment.GetCommandLineArgs().Contains("--snow-cadence"))return CheckSnowCadence(window,Panel,k=>Shot(k));
            using var proc=Process.GetCurrentProcess();
            Settle(1800); // exclude startup work from the idle measurement
            void Profile(string scenario,Action? action=null)
            {
                var intervals=new List<double>();
                var watch=Stopwatch.StartNew();
                double last=0;
                void Frame(object? s,EventArgs e)
                {
                    var ms=watch.Elapsed.TotalMilliseconds;
                    if(last>0)intervals.Add(ms-last);
                    last=ms;
                }
                proc.Refresh();
                var start=proc.TotalProcessorTime;
                CompositionTarget.Rendering+=Frame;
                try{action?.Invoke();Pump(1600);}finally{CompositionTarget.Rendering-=Frame;}
                proc.Refresh();
                var cpu=(proc.TotalProcessorTime-start).TotalMilliseconds/watch.Elapsed.TotalMilliseconds*100;
                intervals.Sort();
                Console.WriteLine($"METRIC {scenario} privateMiB={proc.PrivateMemorySize64/1048576d:F1} WS={proc.WorkingSet64/1048576d:F1} CPU_one_core={cpu:F1}% frames={intervals.Count} p50ms={intervals.ElementAtOrDefault(intervals.Count/2):F1} p95ms={intervals.ElementAtOrDefault((int)(.95*intervals.Count)):F1}");
            }
            void Refresh(int ms=500){Call("RefreshHoliday");Settle(ms);}
            void Tap(string name,int delay=450)
            {
                var control=Part<FrameworkElement>("Holiday","Holiday"+name);
                RevealRow(window,Page("Holiday"),control,"ScrollHoliday");Settle(40);
                Check(control.IsVisible && control.IsEnabled,"visible "+name);
                if(control is RadioButton option)option.IsChecked=true;
                control.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,control));Settle(delay);
            }
            void Look(){Panel("Menu");Settle();Click(Children<Button>(Page("Menu")).First(b=>b.Tag as string=="Look"));Settle();}
            void Enter(){
                var row=Part<Button>("Look","HolidayRow");
                RevealRow(window,Page("Look"),row,"ScrollLook");Settle(80);Click(row);Settle();
                Check(View()=="Holiday","Look -> Holiday");
            }
            if(Environment.GetCommandLineArgs().Contains("--holiday-visual-parity")){ RunVisualParity(window,outDir); return 0;}
            if(Environment.GetCommandLineArgs().Contains("--holiday-step-check")){ RunHolidayStep(window); return 0; }
            if(Environment.GetCommandLineArgs().Contains("--holiday-locale-check")){
                Look(); Enter();
                string[] labelKeys=["Enabled","Tinsel","Lights","Snow","Weather","Intensity","Speed","Wind","Fireworks"];
                foreach(var locale in WelcomeLanguages.All){
                    Settings.UiLanguage=locale.Tag;
                    typeof(MainWindow).GetMethod("SyncHoliday",Private,null,new[]{typeof(bool)},null)!.Invoke(window,new object[]{false});window.UpdateLayout();
                    var words=locale.Strings["holiday"].Split('|');
                var scope=locale.Strings["holiday.scope"].Split('|');
                string[] scopeNames=["Scope","Main","WeatherIsland","Discord","Clock","Obs"];
                Check(scope.Length==scopeNames.Length && scopeNames.Select((key,index)=>
                    Part<TextBlock>("Holiday","Holiday"+key+"Label").Text==scope[index]).All(valid=>valid),
                    "locations "+locale.Tag);
                    Check(Part<Button>("Holiday","HolidayBack").Content?.ToString()==words[0].ToUpperInvariant(),"header "+locale.Tag);
                    for(int i=0;i<labelKeys.Length;i++){
                        var label=Part<TextBlock>("Holiday","Holiday"+labelKeys[i]+"Label");
                        Check(label.Text==words[i+1],"label "+locale.Tag+"/"+labelKeys[i]);
                    }
                    Check(Part<TextBlock>("Holiday","HolidayTrimValue").Text==words[10+Settings.Holiday.Trim],"choice "+locale.Tag);
                    Check(Part<TextBlock>("Holiday","HolidayWeatherValue").Text==words[19+Settings.Holiday.Weather],"weather "+locale.Tag);
                }
                foreach(string tag in new[]{"ru","en","ar","ja","de","zh-Hans"}){
                    Settings.UiLanguage=tag;
                    Panel("Look");Settle();
                    var row=Part<Button>("Look","HolidayRow");
                    var label=(TextBlock)((Grid)row.Content).Children[1];
                    var expected=WelcomeLanguages.Map[tag].Strings["holiday"].Split('|')[0];
                    Console.WriteLine($"ROW {tag}: {label.Text} expected {expected}");
                    Check(label.Text==expected,"cached Look row updates "+tag);
                    Enter();
                }
                return 0;
            }
            if(Environment.GetCommandLineArgs().Contains("--holiday-preview-policy"))return CheckHolidayPreviewPolicy(window,Panel,Look,Enter,k=>Tap(k),Page,k=>Shot(k));
            if(Environment.GetCommandLineArgs().Contains("--holiday-scope")){
            Directory.CreateDirectory(outDir);RunScope(window,outDir);return 0;
        }
        if(Environment.GetCommandLineArgs().Contains("--holiday-motion")){
            CheckWinterMotion(outDir);
            Settings.Holiday.Enabled=true;
            Refresh(900);
            for(int i=0;i<5;i++){Shot("motion-mini"+i);Pump(270);}
            Panel("Menu");Settle();Shot("motion-menu");
            for(int i=0;i<2;i++){
                Panel("None");Pump(135);Panel("Menu");Pump(135);
            }
            Settle();Panel("None");Settle(850);
            Check(Math.Abs(window.Pill.Clip.Bounds.Height-34)<1,"compact recovered");
            return 0;
        }
        if(Environment.GetCommandLineArgs().Contains("--holiday-profile")){
                Panel("Menu");Settle(1350);
                var config=Settings.Holiday;
                config.Trim=2;config.Glow=1;config.Weather=3;config.Intensity=77;
                foreach(var mode in new[]{"plain","tinsel","snow","lights","tinsel+snow","snow+lights","all","none"}){
                    config.Enabled=mode!="plain"&&mode!="none";
                    config.Snow=mode.Contains("snow")||mode=="all";
                    config.Lights=mode.Contains("lights")||mode=="all";
                    config.Tinsel=mode.Contains("tinsel")||mode=="all";
                    Refresh(650);Profile(mode);
                }
                return 0;
            }
            var idle=window.Pill.Clip.Bounds;
            Shot("idle");Profile("idle");
            Look();Shot("look");Enter();Shot("disabled-panel");
            Tap("Enabled");Check(Settings.Holiday.Enabled,"enabled by click");
            Shot("settings");
            foreach(string name in new[]{"Trim","Glow","Flake"}){
                Tap(name);Shot("choices-"+name);
                bool Enabled()=>name switch{"Trim"=>Settings.Holiday.Tinsel,"Glow"=>Settings.Holiday.Lights,_=>Settings.Holiday.Snow};
                var card=Part<RadioButton>("Holiday","Holiday"+name+"2");
                if(card.IsChecked!=true)Tap(name+"2");
                Tap(name+"2");
                Check(!Enabled() && card.IsChecked==false && Part<TextBlock>("Holiday","Holiday"+name+"Value").Text=="Выкл",name+" off");
                Shot("off-"+name);
                Tap(name+"2");
                Check(Enabled() && card.IsChecked==true,name+" on");
                Check((name=="Trim"?Settings.Holiday.Trim:name=="Glow"?Settings.Holiday.Glow:Settings.Holiday.Flake)==2,name+" choice");
            }
            Tap("Weather");Tap("Weather3");Check(Settings.Holiday.Weather==3,"blizzard preset");
            Tap("Weather3");
            Check(Settings.Holiday.Weather==4 && Settings.Holiday.Intensity==95 && Settings.Holiday.Speed==88 &&
                Part<RadioButton>("Holiday","HolidayWeather3").IsChecked==false,"weather off");
            Tap("Weather3");
            foreach(string name in new[]{"Intensity","Speed"}){
                var slider=Part<Scrubber>("Holiday","Holiday"+name);
                RevealRow(window,Page("Holiday"),slider,"ScrollHoliday");Settle(80);
                void Wheel(int delta,int expected){
                    var e=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta){RoutedEvent=Mouse.PreviewMouseWheelEvent};
                    slider.RaiseEvent(e);
                    Check(e.Handled && slider.Value==expected && (name=="Speed"?Settings.Holiday.Speed:Settings.Holiday.Intensity)==expected,name+" wheel "+expected);
                }
                int initial=(int)slider.Value;
                int next=(initial/5+1)*5; Wheel(120,Math.Min(100,next));
                Check(Settings.Holiday.Weather==4,"wheel clears preset");
                Wheel(-120,Math.Max(0,Math.Min(100,next)-5));
                Wheel(12000,100);Wheel(120,100);Wheel(-12000,0);Wheel(-120,0);
                typeof(Scrubber).GetMethod("MoveTo",Private)!.Invoke(slider,new object[]{.43d});
                Check(Settings.Holiday.Weather==4,"custom "+name);
            }
            Call("ScrollHoliday",100);Settle();Shot("settings-bottom");
            Tap("Fireworks");Tap("Fireworks");Tap("Wind");Tap("Wind");
            Tap("Back",640);Check(View()=="Look","Holiday -> Look");Enter();
            Panel("Look");Pump(90);Panel("Holiday");Pump(90);Panel("None");Settle(950);
            Settings.UiLanguage="en";Look();Enter();Shot("english");
            Settings.UiLanguage="ru";Panel("None");Settle(800);
            Settings.Holiday.Lights=false;Settings.Holiday.Snow=false;
            for(int i=0;i<3;i++){Settings.Holiday.Trim=i;Refresh();Shot("trim"+i);}
            Settings.Holiday.Tinsel=false;Settings.Holiday.Lights=true;Settings.Holiday.Glow=0;Refresh();Shot("lights");
            Settings.Holiday.Lights=false;Settings.Holiday.Snow=true;Settings.Holiday.Wind=false;Settings.Holiday.Intensity=77;Refresh();Shot("snow");
            Settings.Holiday.Wind=true;Refresh();Shot("wind-enabled");
            Settings.Holiday.Lights=true;Settings.Holiday.Glow=1;Settings.Holiday.Tinsel=true;Refresh();Shot("all-mini");Profile("snow-mini");
            Check(Math.Abs(window.Pill.Clip.Bounds.Width-idle.Width)<1 && Math.Abs(window.Pill.Clip.Bounds.Height-idle.Height)<1,"compact geometry unchanged");
            Profile("open-transition",()=>Panel("Menu"));Shot("all-menu");Profile("snow-menu");
            foreach(int scale in new[]{85,130,100}){
                Call("SetScale",scale);Call("StartShapeLoop");Settle();Shot("scale"+scale);
            }
            Shot("render144",144);Shot("render192",192);
            for(int mode=0;mode<4;mode++){
                Settings.GuideGlass=mode;Call("ApplyLook");Settle();Shot("glass-setting"+mode);
            }
            Settings.GuideGlass=0;Call("ApplyLook");Settle();
            for(int edge=0;edge<4;edge++)foreach(bool inverted in new[]{false,true}){
                Set("_dockSide",edge);Set("_dockInverted",inverted);
                Call("UpdateTargets");Call("StartShapeLoop");Settle(220);
                Shot("edge"+edge+"-"+inverted);
            }
            Set("_dockSide",0);Set("_dockInverted",false);
            Panel("None");Settle(1000);
            Settings.Holiday.Fireworks=true;Refresh();
            var midnight=new DateTime(2027,1,1);
            void Tick(DateTime time)=>Call("TickHoliday",time);
            Panel("Menu");Settle();
            Set("_ringing",true);Tick(midnight.AddSeconds(-1));Tick(midnight);Set("_ringing",false);
            Check(!Settings.MidnightShown,"alarm suppresses burst");
            Set("_doNotDisturb",true);Tick(midnight.AddSeconds(-1));Tick(midnight);Set("_doNotDisturb",false);
            Check(!Settings.MidnightShown,"DND suppresses burst");
            Tick(midnight.AddSeconds(-5));Tick(midnight.AddSeconds(3));
            Check(!Settings.MidnightShown,"long gap skips burst");
            Tick(midnight.AddSeconds(-1));Check(FieldName("_holidayFired")=="False","no early fireworks");
            Tick(midnight);Settle(740);Shot("midnight");
            Check(FieldName("_holidayFired")=="True","midnight fireworks");
            Settle(2600);Tick(midnight.AddSeconds(4));Shot("after-midnight");
            var burstDecor=F("_festive").GetValue(window)!;
            Tick(midnight.AddSeconds(-1));Tick(midnight);
            Check((double)burstDecor.GetType().GetField("burst",Private)!.GetValue(burstDecor)!<0,"no second firework");
            Panel("None");Settle(950);Settings.Holiday.Enabled=false;Refresh();Shot("off");Profile("off");
            var festive=F("_festive").GetValue(window)!;
            var loop=(FrameLoop)festive.GetType().GetField("loop",Private)!.GetValue(festive)!;
            Check(!loop.Running,"theme loop stopped");
            Settings.Holiday.Intensity=37;Settings.Holiday.Save();
            var startInfo=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
            if(Path.GetFileNameWithoutExtension(Environment.ProcessPath)=="dotnet")startInfo.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            foreach(string argument in new[]{"--holiday-check","--verify-holiday",id.ToString("N")})startInfo.ArgumentList.Add(argument);
            using var child=Process.Start(startInfo)!;
            Check(child.WaitForExit(15000)&&child.ExitCode==0,"restart verification");
            return 0;
        }
        finally{window.Close();}
    }
}


