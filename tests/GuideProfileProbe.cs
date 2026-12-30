using DynamicIsland;
using Microsoft.Win32;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

internal static partial class HolidayProbe
{
    static int ProbeGuideProfile(string mode)
    {
        if(mode=="legacy" || mode=="system" || mode.StartsWith("draft"))
        {
            using var key=Registry.CurrentUser.CreateSubKey(AppProfile.SettingsKey);
            if(mode=="system"){
                key.SetValue("UiLanguage","ja");
                key.SetValue("UiLanguageMode","system");
                key.SetValue("Welcome2026Setup",2);
            }
            if(mode.StartsWith("draft")){
                key.SetValue("Welcome2026Setup",1);
                key.SetValue("UiLanguage","en");
                key.SetValue("Weather",1);
                key.SetValue("Scale",100);
                key.SetValue("Gap",8);
                key.SetValue("GuideDraft1",mode=="draft-skip"
                    ? """{"Version":3,"Confirmed":2,"Step":2,"Auto":false,"Language":"ja","Size":130,"Gap":24,"Glass":3}"""
                    : """{"Version":2,"Step":5,"Auto":false,"Language":"ja","Clock24":true,"SeparateWeather":true,"Size":115,"Gap":12,"Glass":2,"Background":2}""");
            }
        }
        Settings.InitializeWelcome();
        if(mode=="legacy"){
            Check(!Settings.NeedsWelcome && Settings.UiLanguage=="ru" && !Settings.FollowWindows,"legacy no-language profile retains Russian");
            return 0;
        }
        if(mode=="system"){
            Check(!Settings.NeedsWelcome && Settings.UiLanguage==WelcomeLanguages.SystemChoice.Tag && Settings.FollowWindows,"explicit returning Windows-locale mode retained");
            return 0;
        }
        var window=new MainWindow{IsolatedVisualProbe=true,ShowActivated=false,Topmost=false,
            WindowStartupLocation=WindowStartupLocation.Manual,Left=SystemParameters.VirtualScreenLeft-4096,
            Top=SystemParameters.VirtualScreenTop-4096};
        MethodInfo M(string name)=>typeof(MainWindow).GetMethod(name,Private)!;
        FieldInfo F(string name)=>typeof(MainWindow).GetField(name,Private)!;
        object? Call(string method,params object?[] args)=>M(method).Invoke(window,args);
        window.Loaded-=M("OnLoaded").CreateDelegate<RoutedEventHandler>(window);
        window.Root.Opacity=1;
        try{
            window.Show();Call("UpdateTargets");Call("StartShapeLoop");Pump(500);
            Call("ShowPanel",Enum.Parse(F("_panel").FieldType,"Welcome"));Pump(650);
            bool skip=mode=="draft-skip";
            Check(window.CurrentStage==(skip?2:5) && F("_pendingWelcomeLanguage").GetValue(window)?.ToString()=="ja","draft route and locale restored");
            Check(Settings.NeedsWelcome && !Settings.FollowWindows && Settings.Weather,"isolated persistent pending profile");
            // Invoke precisely the production commit routine; this process has HKCU
            // remapped, comparison mode, no OnLoaded services, and Weather already enabled.
            Call("PersistGuide");
            using var profile=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey);
            Check(!Settings.NeedsWelcome && Settings.UiLanguage=="ja" && !Settings.FollowWindows &&
                profile?.GetValue("GuideDraft1")==null && profile?.GetValue("WelcomeResult1") is string,"confirmed language saved and draft cleared");
            Check(skip?Settings.Scale==100 && Settings.Gap==8:Settings.Scale==115 && Settings.Gap==12 &&
                Settings.LiquidGlass && Settings.MiniWeatherSeparate && Settings.Backdrop==(Backdrop)2,
                skip?"later leaves unconfirmed appearance unchanged":"version 2 draft migrated and confirmed preferences persisted");
            return 0;
        }finally{window.Close();}
    }
}
