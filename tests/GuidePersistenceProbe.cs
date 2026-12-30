using DynamicIsland;
using Microsoft.Win32;
using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

internal static partial class HolidayProbe
{
    static int VerifyGuidePersistence()
    {
        Settings.InitializeWelcome();
        using var key=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey)!;
        Check(!Settings.NeedsWelcome && (int?)key.GetValue("Welcome2026Setup")==2,"completion flag persisted");
        Check(Settings.UiLanguage=="ja"&&!Settings.FollowWindows && key.GetValue("UiLanguage") as string=="ja" &&
            key.GetValue("UiLanguageMode") as string=="manual","language persists as Japanese manual");
        Check(!Settings.Clock24Hour && (int?)key.GetValue("Clock24Hour")==0,"12-hour format persisted");
        Check(Settings.MiniWeatherSeparate && (int?)key.GetValue("MiniWeatherSeparate")==1 &&
            Settings.MiniComponents.HasFlag(MiniComponent.Weather) && Settings.Weather,"separate weather and clock component persisted");
        Check(Settings.Scale==115 && (int?)key.GetValue("Scale")==115,"115% scale persisted");
        Check(Settings.Gap==14 && (int?)key.GetValue("Gap")==14,"14 px edge gap persisted");
        Check(Settings.Glass&&Settings.LiquidGlass&&!Settings.TransparentGlass &&
            (int?)key.GetValue("Glass")==1 && (int?)key.GetValue("LiquidGlass")==1 &&
            (int?)key.GetValue("TransparentGlass")==0,"liquid glass persisted");
        Check(Settings.Backdrop==(Backdrop)3 && (int?)key.GetValue("Backdrop")==3,"matrix & stars persisted");
        Check(Settings.LyricChange==LyricChange.Drum && (int?)key.GetValue("LyricChange")==2,"drum lyric transition persisted");
        Check(!Settings.HideFullscreen && (int?)key.GetValue("HideFullscreen")==0,"fullscreen behavior persisted");
        Check(!Settings.Alerts && (int?)key.GetValue("Alerts")==0,"alert preference persisted");
        Check(Autostart.Enabled,"Windows Run value persisted in isolated hive");
        Check(key.GetValue("GuideDraft1")==null && key.GetValue("WelcomeResult1") is string,"draft replaced by completed result");
        return 0;
    }

    static int CheckGuidePersistence(Guid id)
    {
        Check(!AppProfile.Comparison,"real application/Run keys mapped into unique HKCU test branch");
        using(var absent=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey))Check(absent==null,"no old profile present");
        Settings.InitializeWelcome();
        Check(Settings.NeedsWelcome&&Settings.SeasonAuto&&Settings.UiLanguage=="en","fresh-profile initial routing");
        var window=new MainWindow { IsolatedVisualProbe=true, IsolatedGuideCommitProbe=true,SeasonAudioEnabled=false,
            ShowActivated=false, Topmost=false, WindowStartupLocation=WindowStartupLocation.Manual,
            Left=SystemParameters.VirtualScreenLeft-4096, Top=SystemParameters.VirtualScreenTop-4096 };
        var type=typeof(MainWindow);
        MethodInfo M(string name)=>type.GetMethod(name,Private)!;
        FieldInfo F(string name)=>type.GetField(name,Private)!;
        object? Call(string name,params object?[] values)=>M(name).Invoke(window,values);
        void Set(string name,object value)=>F(name).SetValue(window,value);
        object? Get(string name)=>F(name).GetValue(window);
        void Panel(string name)=>Call("ShowPanel",Enum.Parse(F("_panel").FieldType,name));
        string View()=>Get("_view")!.ToString()!;
        FrameworkElement Page(string name)=>(FrameworkElement)((IDictionary)Get("_views")!)[Enum.Parse(F("_view").FieldType,name)]!;
        T Part<T>(string page,string part) where T:FrameworkElement=>(T)Page(page).FindName(part);
        void Settle(int ms=700){Pump(ms);window.UpdateLayout();}
        void Wait(Func<bool> done,int timeout,string what)
        {
            var timer=Stopwatch.StartNew();
            while(!done()&&timer.ElapsedMilliseconds<timeout)Pump(35);
            Check(done(),what);
        }
        StackPanel Rows()=>Part<StackPanel>("Welcome","SetupControls");
        Button B(string name)=>Part<Button>("Welcome",name);
        void Next(){ Click(B("WelcomeNext"));Settle(); }
        void Pick(Grid group,int index)=>Click((Button)((UniformGrid)group.Children[1]).Children[index]);
        void Option(int row,int choice)=>Pick((Grid)((Grid)Rows().Children[row]).Children[2],choice);
        void Slider(int i,double share)
        {
            var bar=((Grid)((Button)Rows().Children[i]).Content).Children.OfType<Scrubber>().Single();
            typeof(Scrubber).GetMethod("MoveTo",Private)!.Invoke(bar,[share]);
        }
        void Tile(int i)
        {
            var radio=(RadioButton)((UniformGrid)Rows().Children[0]).Children[i];
            radio.IsChecked=true;radio.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,radio));
        }
        void Walk(bool rehearsal)
        {
            Wait(()=>View()=="Welcome",8000,"opens guide");
            Check((bool)Get("_rehearsal")! == rehearsal,"guide has intended persistence mode");
            if(window.CurrentStage==0)Next();
            Check(window.CurrentStage==1,"stage 2 language");
            Part<ClockWheel>("Welcome","LanguageWheel").Value=WelcomeLanguages.Index(rehearsal?"ru":"ja");
            Settle();Next();
            Check(window.CurrentStage==2,"stage 3 clock and weather");
            Option(1,rehearsal?1:0);Option(2,rehearsal?0:1);Next();
            Check(window.CurrentStage==3,"stage 4 appearance");
            Pick((Grid)Rows().Children[0],rehearsal?0:2);
            Slider(1,rehearsal?0:30d/45);
            Slider(2,rehearsal?0:14d/24);
            Next();
            Check(window.CurrentStage==4,"stage 5 background");
            Tile(rehearsal?1:3);Next();
            Check(window.CurrentStage==5,"stage 6 text transition");
            Tile(rehearsal?0:2);
            Wait(()=>!(bool)Get("_peeking")!,7000,"mini transition preview returns before confirmation");Next();
            Check(window.CurrentStage==6,"stage 7 behavior");
            foreach(Button row in Rows().Children)Click(row);
            Next();
            Check(window.CurrentStage==7,"stage 8 gestures");
            var cards=(UniformGrid)Rows().Children[0];
            Click((Button)cards.Children[0]);Settle(400);Click((Button)cards.Children[1]);Settle(400);
            Check((bool)Get("_guidedLeft")!&&(bool)Get("_guidedRight")!,"both real gesture lessons tested");
            Next();
            Wait(()=>View()!="Welcome",6500,"finish button returns to ordinary island");
        }
        window.Loaded-=M("OnLoaded").CreateDelegate<RoutedEventHandler>(window);
        window.Root.Opacity=1;
        try
        {
            window.Show();Call("UpdateTargets");Call("StartShapeLoop");
            Settle();
            Set("_guidePending",Settings.NeedsWelcome);Set("_seasonAutoPending",Settings.SeasonAuto);
            Call("PollSeasonQueue");
            Check(View()=="Season","fresh envelope routed by actual startup policy");
            Click(Part<Button>("Season","SeasonSkip"));
            Walk(false);
            VerifyGuidePersistence();
            Check(!Settings.SeasonAuto&&!Settings.SeasonNoticeAvailable,"confirmed first-run greeting remains seen");
            string before;
            using(var key=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey)!)before=(string)key.GetValue("WelcomeResult1")!;
            Panel("Settings");Settle();
            Click(Part<Button>("Settings","SeasonPreviewRow"));
            Wait(()=>View()=="Season",3000,"separate test action reopens season");
            Click(Part<Button>("Season","SeasonSkip"));
            Walk(true);
            VerifyGuidePersistence();
            using(var key=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey)!)
                Check(Equals(before,key.GetValue("WelcomeResult1")),"test guide cannot replace completed plan");
            var child=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false};
            foreach(var arg in new[]{"--holiday-check","--verify-holiday","--verify-guide-persistence",id.ToString("N")})child.ArgumentList.Add(arg);
            using(var process=Process.Start(child)!)
                Check(process.WaitForExit(20000)&&process.ExitCode==0,"independent process reloaded every actual persisted setting");
            return 0;
        }
        finally{window.Close();}
    }
}
