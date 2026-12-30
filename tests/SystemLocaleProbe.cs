using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using DynamicIsland;
internal static partial class HolidayProbe {
    static int CheckSystemLocale(MainWindow w, Action<string> panel, Func<string,FrameworkElement> page, Action<string,int> shot) {
        var refresh=typeof(MainWindow).GetMethod("ApplyShellLanguage",Private, null,Type.EmptyTypes,null)!;
        var redact=typeof(MainWindow).GetMethod("RedactTask",BindingFlags.NonPublic|BindingFlags.Static)!;
        var original=new LiveTask("private-日本語.mp4","private subtitle","8%",8,true);
        const string fixture="\"appid\" \"123\" \"name\" \"Echte Übung\" \"BytesToDownload\" \"2097152\" \"BytesDownloaded\" \"1048576\" \"StateFlags\" \"1024\"";
        foreach(var locale in WelcomeLanguages.All) {
            Settings.SetLanguage(locale.Tag,false); Check(IslandLocale.F("system.driveConnected","broken","Q:").Contains("Q:")&&new[]{"obsError","recStartErr","recStopErr","recPauseErr","nightLight","airplane","usb","open"}.All(k=>IslandLocale.T("system."+k,"<missing>")!= "<missing>"),"system HUD / USB / OBS "+locale.Tag);
            var task=(LiveTask)redact.Invoke(null,[original])!;
            var raw=ActivityService.FromCaption("explorer","private-4219.pdf — 17%")!;
            var steam=SteamDownloads.Parse(fixture)!;
            var marked=IslandLocale.F("system.self","!","Test名");
            Check(task.Name==IslandLocale.Text("system.down","",locale.Tag)&&task.Subtitle==IslandLocale.T("system.running","")&&!task.Name.Contains("private")&&original.Name=="private-日本語.mp4","privacy redaction "+locale.Tag);
            Check(raw.Subtitle=="private-4219.pdf — 17%"&&raw.Name==IslandLocale.T("system.files","")&&raw.Percent==17&&steam.Name=="Echte Übung"&&steam.AppId==123&&steam.Waiting&&steam.RunningSubtitle!=steam.Subtitle&&marked.Contains("Test名"),"metadata, Steam, Discord "+locale.Tag);
        }
        foreach(var tag in new[]{"en","de","ja","ar"}) {
            Settings.SetLanguage(tag,false);refresh.Invoke(w,null);
            panel("Activities");Pump(500);var acts=(ActivitiesView)page("Activities");acts.Refresh([]);Pump(150);
            var hint=(TextBlock)acts.FindName("Hint");
            Check(hint.Text==IslandLocale.T(!Settings.Activities?"system.actEnable":Settings.GameMode?"system.gamePause":"system.actEmpty","!"),"actual empty state "+tag);
            shot("system-activities-"+tag,120);
            panel("Menu");Pump(300);
        }
        return 0;
    }
}