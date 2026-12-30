using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using DynamicIsland;
using Microsoft.Win32;

internal static partial class HolidayProbe
{
    static int CheckLanguagePage(MainWindow window,Guid id,Action<string> panel,Func<string,FrameworkElement> page,Action<string> shot)
    {
        FieldInfo F(string name)=>typeof(MainWindow).GetField(name,Private)!;
        MethodInfo M(string name)=>typeof(MainWindow).GetMethod(name,Private)!;
        string View()=>F("_view").GetValue(window)!.ToString()!;
        void Settle(int ms=580){Pump(ms);window.UpdateLayout();}
        void Select(string tag) {
            var wheel=(ClockWheel)page("LanguageSettings").FindName("SettingsLanguageWheel");
            wheel.Value=Array.FindIndex(WelcomeLanguages.All,e=>e.Tag==tag);
            wheel.BeginLabelDrag(wheel.ActualHeight/2);wheel.EndLabelDrag(wheel.ActualHeight/2);
        }
        void Reenter(){
            panel("Settings");Settle(90);var entry=(Button)page("Settings").FindName("SettingsLanguageRow");Click(entry);Settle(590);
        }
        Check(AppProfile.Comparison && window.IsolatedVisualProbe,"unique isolated profile and off-screen WPF host");
        panel("Menu");Settle();panel("Settings");Settle();
        var entry=(Button)page("Settings").FindName("SettingsLanguageRow");
        var rows=(Panel)entry.Parent;
        Check(rows.Children[rows.Children.IndexOf(entry)+1] is Button {Tag:"MiniSettings"},"ordered immediately before Mini");
        var knownUi=Settings.UiLanguage;
        var knownWelcome=Settings.NeedsWelcome;var systemTag=WelcomeLanguages.SystemChoice.Tag;
        Settings.SetLanguage(systemTag,true);
        var views=(System.Collections.IDictionary)F("_views").GetValue(window)!;
        Check(!views.Keys.Cast<object>().Any(k=>k.ToString()=="LanguageSettings"),"not instantiated by Settings refresh");
        Click(entry);Settle();
        var host=page("LanguageSettings");
        var back=(Button)host.FindName("SettingsLanguageBack");
        var input=(TextBox)host.FindName("SettingsLanguageSearch");
        var wheel=(ClockWheel)host.FindName("SettingsLanguageWheel");
        var empty=(TextBlock)host.FindName("SettingsLanguageEmpty");
        var check=(Icon)host.FindName("SettingsLanguageCheck");
        var value=(TextBlock)page("Settings").FindName("SettingsLanguageValue");
        Console.WriteLine($"geometry: view={View()} actual={host.ActualWidth}x{host.ActualHeight} wheel={wheel.Count}");Check(View()=="LanguageSettings"&&Math.Abs(host.ActualWidth-352)<1.1&&Math.Abs(host.ActualHeight-290)<1.1&&wheel.Count==44,"geometry and all 44 existing catalog entries");
        Check(Settings.FollowWindows && Settings.UiLanguage==systemTag,"browsing preserves automatic profile");
        foreach(var locale in WelcomeLanguages.All){
            Check(MainWindow.FilterSettingsLanguages(locale.Tag)[0].Tag==locale.Tag,"exact tag "+locale.Tag);
            Check(MainWindow.FilterSettingsLanguages(locale.Name).Any(x=>x.Tag==locale.Tag),"endonym "+locale.Tag);
        }
        Check(MainWindow.FilterSettingsLanguages("espanol").Length>=2 && MainWindow.FilterSettingsLanguages("zh_tw")[0].Tag=="zh-Hant","accent-insensitive and BCP aliases");
        input.Text="xxx-no-match-xxx";
        Check(empty.IsVisible&&!wheel.IsVisible && Settings.UiLanguage==systemTag && Settings.FollowWindows,"empty result and filter side-effect free");
        Settle(280);Check(input.IsVisible&&input.Text=="xxx-no-match-xxx"&&empty.Text==WelcomeLanguages.Map[Settings.UiLanguage].Strings["welcome.noResults"]&&empty.ActualWidth>40&&empty.ActualHeight>3,"rendered localized empty caption with intact search field");
        shot("language-empty");
        input.Text="Arabic";
        Check(wheel.Count==1 && Settings.FollowWindows && (check.IsVisible==(Settings.UiLanguage=="ar")),"filtered candidate is not committed");
        // Clicking an already-centered, sole result after filtering must commit it as well.
        wheel.BeginLabelDrag(wheel.ActualHeight/2);wheel.EndLabelDrag(wheel.ActualHeight/2);
        Check(Settings.UiLanguage=="ar"&&!Settings.FollowWindows&&host.FlowDirection==FlowDirection.RightToLeft,"center tap commits + native RTL + manual mode");
        input.Clear();Settle();shot("language-ar");
        var provider=(IRangeValueProvider)UIElementAutomationPeer.CreatePeerForElement(wheel)!.GetPattern(PatternInterface.RangeValue)!;
        for(int i=0;i<WelcomeLanguages.All.Length;i++){
            var locale=WelcomeLanguages.All[i];
            provider.SetValue(i);
            using var k=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey);
            Check(Settings.UiLanguage==locale.Tag && k?.GetValue("UiLanguage") as string==locale.Tag &&
                k.GetValue("UiLanguageMode") as string=="manual" && check.IsVisible &&
                value.Text==locale.Name && back.Content is string title && !string.IsNullOrWhiteSpace(title),"apply/persist/name/check "+locale.Tag);
        }
        Check(Settings.NeedsWelcome==knownWelcome,"does not trigger or complete onboarding");
        Select("en");Settle();shot("language-en");
        Select("ru");Settle();shot("language-ru");
        input.Text="Chinese";Settle();shot("language-filter");
        Click(back);Settle();Check(View()=="Settings"&&value.Text=="Русский","back with visible native name");shot("language-parent");
        Reenter();Check(input.Text==""&&wheel.Count==44&&wheel.Value==WelcomeLanguages.Index("ru"),"clean reentry");
        bool SavedRu()
        {
            using var k=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey);
            return Settings.UiLanguage=="ru" && k?.GetValue("UiLanguage") as string=="ru" &&
                k.GetValue("UiLanguageMode") as string=="manual" && host.FlowDirection==FlowDirection.LeftToRight;
        }
        int prev=wheel.Value;
        var scroll=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,-120){RoutedEvent=Mouse.MouseWheelEvent};
        wheel.RaiseEvent(scroll);
        Check(scroll.Handled&&wheel.Value==prev+1&&SavedRu()&&!check.IsVisible,"wheel browsing without writing or changing locale");
        wheel.BeginLabelDrag(wheel.ActualHeight/2);wheel.MoveLabelDrag(wheel.ActualHeight/2-72);wheel.EndLabelDrag(wheel.ActualHeight/2-72);
        Check(wheel.Value==prev+3&&SavedRu()&&!check.IsVisible,"native clock drag moves two rows without committing");
        wheel.Step(4);
        Check(wheel.Value==prev+7&&SavedRu()&&!check.IsVisible,"browsing crosses RTL without mirroring or changing locale");
        Settle();
        shot("language-browse");
        double tap=wheel.ActualHeight/2+36;
        wheel.BeginLabelDrag(tap);wheel.EndLabelDrag(tap);
        Check(wheel.Value==prev+8&&Settings.UiLanguage==WelcomeLanguages.All[prev+8].Tag&&check.IsVisible,"tap visible neighboring row commits exactly that locale");
        Select("ru");
        Check(SavedRu()&&check.IsVisible,"return to Russian by center tap");
        void KeyToWheel(Key key){
            var ev=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window)!,Environment.TickCount,key){RoutedEvent=Keyboard.KeyDownEvent};
            wheel.RaiseEvent(ev);
            Check(ev.Handled,"native wheel handles "+key);
        }
        KeyToWheel(Key.End);Check(wheel.Value==43,"end clamps to catalog end");
        KeyToWheel(Key.Down);Check(wheel.Value==43,"no wrap across end");
        KeyToWheel(Key.Home);Check(wheel.Value==0,"home clamps to first entry");
        KeyToWheel(Key.Down);Check(wheel.Value==1 && SavedRu(),"keyboard changes highlighted row not persisted language");
        KeyToWheel(Key.Down);Check(wheel.Value==2 && SavedRu(),"next key remains a browsing action");
        void EnterFrom(FrameworkElement element)
        {
            var ev=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window)!,Environment.TickCount,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent};
            element.RaiseEvent(ev);
            Check(ev.Handled,"explicit Enter is handled");
        }
        EnterFrom(wheel);
        Check(Settings.UiLanguage=="zh-Hans"&&check.IsVisible,"Enter on wheel commits Chinese");
        input.Text="Japanese";
        Check(Settings.UiLanguage=="zh-Hans"&&!check.IsVisible,"filtered selection does not commit before Enter");
        EnterFrom(input);
        Check(Settings.UiLanguage=="ja"&&check.IsVisible,"Enter from search commits filtered language");
        input.Clear();Select("ru");
        foreach(int scale in new[]{85,100,130}){
            Settings.Scale=scale;((Spring)F("_userScale").GetValue(window)!).Snap(scale/100d);
            foreach(int edge in new[]{0,1,2,3}){
                F("_dockSide").SetValue(window,edge);F("_dockInverted").SetValue(window,edge%2!=0);
                M("UpdateTargets").Invoke(window,null);M("StartShapeLoop").Invoke(window,null);Settle(165);
                var rect=wheel.TransformToAncestor(host).TransformBounds(new Rect(wheel.RenderSize));
                Check(rect.Left>=0&&rect.Right<=host.ActualWidth+.01&&rect.Top>=0&&rect.Bottom<=host.ActualHeight+.01&&
                    window.Pill.Clip.Bounds.Width>300 && Math.Abs(window.RootSize.ScaleX-scale/100d)<.011,"fits scale="+scale+" edge="+edge);
            }
        }
        panel("Settings");Pump(38);panel("LanguageSettings");Pump(40);panel("Settings");Settle();
        Check(View()=="Settings","rapid reversal ends on settings");
        F("_dockSide").SetValue(window,0);F("_dockInverted").SetValue(window,false);
        Reenter();input.Text="Japanese";wheel.BeginLabelDrag(wheel.ActualHeight/2);wheel.EndLabelDrag(wheel.ActualHeight/2);
        Check(Settings.UiLanguage=="ja","one Japanese search commit");
        var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
        if(Path.GetFileNameWithoutExtension(Environment.ProcessPath)=="dotnet")start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        foreach(var arg in new[]{"--holiday-check","--verify-language","--verify-holiday",id.ToString("N")})start.ArgumentList.Add(arg);
        using var child=Process.Start(start)!;Check(child.WaitForExit(15000)&&child.ExitCode==0,"separate process reloads language without onboarding");
        return 0;
    }
}