using DynamicIsland;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class HolidayProbe
{
    static int CheckSettingsDomain(MainWindow w,Action<string> panel,Func<string,FrameworkElement> page,Action<string> shot)
    {
        MethodInfo M(string n,params Type[] p)=>typeof(MainWindow).GetMethod(n,Private,null,p,null)!;
        var displays=new[]
        {
            new DisplayInfo("LocaleQA.A",new Rect(0,0,1920,1080),true),
            new DisplayInfo("LocaleQA.B",new Rect(1920,0,1920,1080),false)
        };
        typeof(MainWindow).GetField("_displays",Private)!.SetValue(w,displays);
        Settings.InitializeMonitorVisibility(displays);
        Settings.SetLanguage("en",false);
        panel("Look");Pump(700);
        var look=page("Look");
        TextBlock Text(FrameworkElement p,string name)=>(TextBlock)p.FindName(name);
        w.UpdateLayout();
        Check(look.IsVisible,"appearance appeared");
        Settings.Backdrop=Backdrop.MatrixAndStars;
        Settings.LyricChange=LyricChange.Wave;
        var refresh=M("ApplyShellLanguage");
        refresh.Invoke(w,null);
        var backdrop=Text(look,"BackdropText");
        var lyric=Text(look,"LyricChangeText");
        var accent=Text(look,"AccentText");
        var compare=(System.Collections.IDictionary)typeof(MainWindow).GetField("_views",Private)!.GetValue(w)!;
        int viewCount=compare.Count;
        var samples=new[]{"en","ru","fr","ar","he","ja","zh-Hant","kn","ml"};
        foreach(var locale in WelcomeLanguages.All)
        {
            Settings.SetLanguage(locale.Tag,false);refresh.Invoke(w,null);Pump(1);
            var expected=locale.Rtl?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
            Check(backdrop.Text==IslandLocale.Text("settings.matrixStars","UNKNOWN",locale.Tag) &&
                lyric.Text==IslandLocale.Text("settings.lyricWave","UNKNOWN",locale.Tag) &&
                backdrop.FlowDirection==expected && lyric.FlowDirection==expected &&
                accent.ToolTip is string tip && tip.Contains(IslandLocale.Text("settings.accentTrackArtist","UNKNOWN",locale.Tag)) &&
                backdrop.TextTrimming==TextTrimming.CharacterEllipsis && compare.Count==viewCount,
                "appearance value, tooltip, direction and existing pages: "+locale.Tag);
            if(samples.Contains(locale.Tag))shot("local-appearance-"+locale.Tag);
        }
        panel("MiniSettings");Pump(550);
        var mini=page("MiniSettings");
        var clock=mini.FindName("MiniClockFormatRow");
        Settings.Clock24Hour=true;
        foreach(var id in new[]{"ru","en","ja","ar"})
        {
            Settings.SetLanguage(id,false);refresh.Invoke(w,null);Pump(1);
            Check(AutomationProperties.GetName((DependencyObject)clock)==
                IslandLocale.Text("welcome.format","UNKNOWN",id)+": "+IslandLocale.Text("welcome.hour24","UNKNOWN",id),
                "mini clock format accessibility: "+id);
        }
        panel("Flex");Pump(550);
        var flex=page("Flex");
        M("PickScreen").Invoke(w,null);Pump(650);
        foreach(var id in samples)
        {
            Settings.SetLanguage(id,false);refresh.Invoke(w,null);Pump(100);
            var entry=WelcomeLanguages.Map[id];
            var display=entry.Strings["welcome.screen"].Replace("{number}","1",StringComparison.Ordinal);
            var picker=(Button)flex.FindName("ScreenPickerBack");
            Check(AutomationProperties.GetName(picker).StartsWith(display,StringComparison.Ordinal) &&
                picker.Content is string title && title.Replace("\u200E","",StringComparison.Ordinal).Contains("1920 × 1080"),
                "localized monitor name preserves size: "+id);
            Check(((FrameworkElement)flex.FindName("DisplayDiagramOptions")).ToolTip is string angle &&
                angle.Contains(IslandLocale.Text("settings.windowsRotationUnknown","UNKNOWN",id)),
                "localized Windows rotation status: "+id);
            var cards=(Panel)flex.FindName("ScreenOptions");
            Check(cards.Children.OfType<UIElement>().Any(c=>AutomationProperties.GetName(c)==entry.Strings["welcome.weather"]),
                "cached monitor role card rebuilt in "+id);
            w.UpdateLayout();shot("local-monitor-"+id);
        }
        M("StartSeason",typeof(bool)).Invoke(w,new object[]{false});Pump(750);
        var card=(SeasonEnvelope)page("Season").FindName("Envelope");
        Check(card.IsVisible && w.SeasonVideoStatus=="Envelope" && w.SeasonVideoFrameCount==0,
            "native folded card opens without starting video");
        try
        {
            foreach(var id in samples)
            {
                Settings.SetLanguage(id,false);
                card.RefreshLocale();Pump(60);w.UpdateLayout();
                shot("local-envelope-"+id);
                var cache=typeof(SeasonEnvelope).GetField("_labels",Private)!.GetValue(card)!;
                var keys=(System.Collections.IEnumerable)cache.GetType().GetProperty("Keys")!.GetValue(cache)!;
                var expected=IslandLocale.Text("settings.seasonHappy","UNKNOWN",id);
                Check(keys.Cast<System.Runtime.CompilerServices.ITuple>().Any(k=>Equals(k[0],expected))
                    && card.ActualWidth>300 && card.ActualHeight>100,"folded card drew localized title: "+id);
            }
        }
        finally { panel("Settings");Pump(500); }
        return 0;
    }
}