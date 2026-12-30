using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland;

sealed partial class WindowProbe
{
    static int RunDisplayModesDivider()
    {
        DisplayInfo[] current=[];
        return new WindowProbe(()=>current.ToArray())
            .DisplayModesDivider(ds=>current=ds);
    }

    int DisplayModesDivider(Action<DisplayInfo[]> supply)
    {
        surface=PlaylistSurface();
        surface.Title="DynamicIsland • isolate display settings";
        surface.Show();
        try
        {
            void Check(bool yes,string msg)
            {
                if(!yes) throw new InvalidOperationException(msg);
                Console.WriteLine("OK "+msg);
            }
            void Click(ButtonBase b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
            void Open(string panel)=>Method("ShowPanel").Invoke(window,[Enum.Parse(Field("_panel").FieldType,panel)]);
            bool Shown(int n)=>(bool)Method("IslandShown").Invoke(window,[n])!;
            bool Set(int n,bool visible)=>(bool)Method("SetMonitorPresence").Invoke(window,[n,visible])!;
            int Host()=>(int)Field("_primaryIndex").GetValue(window)!;
            int Chosen()=>(int)Field("_layoutIndex").GetValue(window)!;
            Button Card(int n)=>(Button)window.DisplayMap.Children[n];
            void SelectOnly(int n)=>Method("SelectDisplayOnMap").Invoke(window,[n]);
            void Install(DisplayInfo[] screens)
            {
                supply(screens);
                Method("CenterOnScreen").Invoke(window,null);
                RenderFor(140);
            }
            void VerifyNonEmpty(int count)
            {
                Check(Enumerable.Range(0,count).Any(Shown),"at least one connected display remains enabled");
                Check(Shown(Host()),"full host is on an enabled display");
            }
            // The test runner has already redirected HKCU to an isolated volatile hive.
            using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey,true)!)
            {
                string pinned="MonitorLegacyPinnedQA";
                key.SetValue("MonitorVisibilityExplicit",0);
                key.SetValue("Display",pinned);
                Settings.Layout(pinned,64);
                Settings.InitializeMonitorVisibility([new("MonitorLegacyPrimaryQA",new Rect(-9000,-5000,1000,800),true)]);
                Check(Settings.Layout(pinned)==65,"legacy disconnected explicit pin migrates without losing other activities");
                Settings.Layout(pinned,64);
                Settings.InitializeMonitorVisibility([new(pinned,new Rect(-9000,-5000,1000,800),true)]);
                Check(Settings.Layout(pinned)==64,"migration is never reapplied after explicit change");
            }
            Open("Flex"); RenderFor(450);
            for(int count=1;count<=6;count++)
            {
                Settings.Everywhere=false;
                var screens=Enumerable.Range(0,count).Select(i=>new DisplayInfo(
                    $"MonitorPresence.{count}.{i}",new Rect(-20000+i*1440,-9000,1440,900),i==count-1){Number=i+1}).ToArray();
                foreach(var d in screens) Settings.Layout(d.Id,0);
                Settings.Layout(screens[^1].Id,1);
                Field("_hostDisplayId").SetValue(window,null);
                Install(screens);
                Check(Host()==count-1,"Windows primary is initially chosen even if not display 1");
                if(!window.ScreenPicker.IsVisible) Click(window.FlexDisplayRow);
                else SelectOnly(count-1);
                RenderFor(400);
                Check(window.ScreenPicker.IsVisible && window.DisplayMap.Children.Count==count && window.FlexView.Height==488,
                    $"{count} monitors use the compact picker with no routing row");
                Check(window.FlexView.FindName("LayoutRouting")==null && window.FlexView.FindName("MainCard")==null,
                    "removed routing and hidden old visibility control are absent");
                var selected=Card(count-1);
                int initialFlags=Settings.Layout(screens[^1].Id);
                Click(selected); RenderFor(80);
                var face=(Border)selected.Content;
                Check(!SystemParameters.ClientAreaAnimation || ((ScaleTransform)face.RenderTransform).ScaleX<.999,
                    "last-screen restriction still gives brief compression feedback");
                Check(Settings.Layout(screens[^1].Id)==initialFlags,"blocked last toggle never writes a false saved state");
                RenderFor(180);
                Check(Shown(count-1) && Chosen()==count-1 && ReferenceEquals(selected,Card(count-1)),
                    "clicking the last enabled screen keeps it on and preserves tile for press feedback");
                CaptureIconPage($"monitor-presence-{count}");
                if(count>1)
                {
                    var before=Card(0);
                    var invoke=(IInvokeProvider?)new ButtonAutomationPeer(before).GetPattern(PatternInterface.Invoke);
                    invoke!.Invoke(); RenderFor(230);
                    Check(Shown(0)&&Chosen()==0&&ReferenceEquals(before,Card(0)),
                        "native monitor button invokes one toggle and selects the same editable tile");
                    if(count==2) CaptureIconPage("monitor-both-enabled");
                    int beforeOther=Settings.Layout(screens[^1].Id);
                    SelectOnly(count-1); RenderFor(120);
                    Check(Chosen()==count-1 && Settings.Layout(screens[^1].Id)==beforeOther,
                        "edit-only selection never toggles visibility");
                    Click(Card(count-1)); RenderFor(180);
                    Check(!Shown(count-1)&&Shown(0)&&Host()==0,"disabling primary promotes another enabled display");
                    if(count==2) CaptureIconPage("monitor-primary-disabled-secondary-on");
                    int lastFlags=Settings.Layout(screens[0].Id);
                    Click(Card(0)); RenderFor(85);
                    Check(Settings.Layout(screens[0].Id)==lastFlags && Shown(0),"blocked secondary remains enabled without mutating its saved flag");
                    if(count==2) CaptureIconPage("monitor-last-secondary-pressed");
                    RenderFor(175);
                    Check(Shown(0)&&!Shown(count-1)&&!Set(0,false),"last enabled secondary cannot be switched off");
                    Check(Chosen()==0,"locked last monitor remains editable");
                    VerifyNonEmpty(count);
                    // Explicit opening on secondary transfers the sole full host
                    // without disabling the earlier display.
                    Set(count-1,true); RenderFor(150);
                    Method("OpenOnMonitor").Invoke(window,[screens[^1].Id,Enum.Parse(Field("_panel").FieldType,"ClockFace")]);
                    Check(Host()==count-1&&Shown(0)&&Shown(count-1),"explicit secondary interaction opens on its own screen");
                    Open("Flex"); RenderFor(300);
                    if(!window.ScreenPicker.IsVisible) Click(window.FlexDisplayRow);
                    RenderFor(300);
                    foreach(var _ in Enumerable.Range(0,4))
                    {
                        Click(Card(0)); RenderFor(30);
                        VerifyNonEmpty(count);
                    }
                    Check(Shown(0)&&Shown(count-1),"rapid toggle pairs settle to the requested enabled set");
                    Settings.Layout(screens[0].Id,Settings.Layout(screens[0].Id)|64);
                    SelectOnly(0); RenderFor(120);
                    Check(window.ScreenOptions.Children.Count==6,"six activity cards remain editable");
                    var activity=(ToggleButton)window.ScreenOptions.Children[0];
                    int flags=Settings.Layout(screens[0].Id);
                    activity.IsChecked=activity.IsChecked!=true;
                    Check(Settings.Layout(screens[0].Id)==(flags^2),"one role toggle changes no main bit");
                    activity.IsChecked=activity.IsChecked!=true;
                    Check(Settings.Layout(screens[0].Id)==flags,"role restoration keeps visibility");
                    Settings.Layout(screens[0].Id,flags&~64);
                    if(count==3)
                    {
                        // Offscreen real Window proxies: no production process,
                        // no global hook, no user settings and no visible display.
                        Set(0,true); Set(1,true);
                        Method("BuildScreens").Invoke(window,null);
                        RenderFor(220);
                        var proxies=Application.Current.Windows.Cast<Window>().Where(w=>w.Title=="Dynamic Island · Остров").ToArray();
                        Check(proxies.Length==2 && proxies.All(w=>w.IsVisible),"two isolated secondary HWND proxies appear");
                        var one=proxies[0]; var other=proxies[1];
                        Set(0,false);
                        Method("BuildScreens").Invoke(window,null);
                        if(SystemParameters.ClientAreaAnimation)
                            Check(one.IsVisible && !one.IsHitTestVisible && other.IsVisible,"removing one replica starts a non-interactive fade without recreating the other");
                        Set(0,true); Method("BuildScreens").Invoke(window,null); RenderFor(260);
                        var after=Application.Current.Windows.Cast<Window>().Where(w=>w.Title=="Dynamic Island · Остров").ToArray();
                        Check(after.Length==2 && after.Contains(other) && (!SystemParameters.ClientAreaAnimation || after.Contains(one)),
                            "rapid off/on reuses fading replica and retains unrelated HWND");
                        Set(0,false); Method("BuildScreens").Invoke(window,null); RenderFor(240);
                        Check(!one.IsVisible && other.IsVisible,"removed proxy closes; unrelated proxy stays visible");
                        Method("CloseScreens").Invoke(window,null);
                        Check(!Application.Current.Windows.Cast<Window>().Any(w=>w.Title=="Dynamic Island · Остров"),
                            "closing isolated fixtures leaves no extra secondary HWND");
                        Set(1,false); Set(0,true);
                    }
                    // Move a displayed island via a map drop without toggling
                    // unrelated monitor states (on primary/secondary, same logic).
                    Method("MoveOnMap").Invoke(window,[0,count-1]); RenderFor(150);
                    Check(!Shown(0)&&Shown(count-1),"map drag transfers visibility without a second click");
                    CaptureIconPage($"monitor-presence-{count}-enabled");
                    // Unplug the only enabled screen; the fallback is connected
                    // and never written over the saved disconnected preference.
                    int last=Settings.Layout(screens[^1].Id);
                    Install(screens[..^1]);
                    VerifyNonEmpty(count-1);
                    Check(Settings.Layout(screens[^1].Id)==last && Settings.Layout(screens[0].Id)==0,
                        "unplugging uses a temporary fallback without persisting it");
                    Install(screens);
                    Check(Shown(count-1)&&!Shown(0),"reconnecting restores the saved selection");
                }
                Click(window.ScreenPickerBack); RenderFor(430);
                Check(window.FlexRows.IsVisible && window.DisplayMap.Children.Count==0 && window.FlexView.Height==429,
                    "Back clears the picker and restores parent height");
            }
            return 0;
        }
        finally { Method("CloseScreens").Invoke(window,null); surface.Close(); }
    }
}
