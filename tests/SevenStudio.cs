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

internal static class GuideProbe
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
    internal static int Run(string[] args)
    {
        var window = new MainWindow { IsolatedVisualProbe = true, ShowActivated = false, Topmost = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = SystemParameters.VirtualScreenLeft - 4096,
            Top = SystemParameters.VirtualScreenTop - 4096 };
        MethodInfo M(string name) => typeof(MainWindow).GetMethod(name, Private)!;
        FieldInfo F(string name) => typeof(MainWindow).GetField(name, Private)!;
        object? Call(string name, params object?[] parameters) => M(name).Invoke(window,parameters);
        string FieldName(string name) => F(name).GetValue(window)?.ToString() ?? "(null)";
        void Set(string name, object value) => F(name).SetValue(window,value);
        void Panel(string name) => Call("ShowPanel", Enum.Parse(F("_panel").FieldType,name));
        FrameworkElement Page(string name) => (FrameworkElement)((System.Collections.IDictionary)F("_views").GetValue(window)!)[Enum.Parse(F("_view").FieldType,name)]!;
        T Part<T>(string page, string name) where T: FrameworkElement => (T)Page(page).FindName(name);
        string View() => FieldName("_view");
        
        void Settle(int ms = 640) { Pump(ms); window.UpdateLayout(); }
        string outDir = Path.Combine(Environment.CurrentDirectory, "out", "WelcomeQA");
        outDir=Path.Combine(Environment.CurrentDirectory,"out","Seven");
        void Shot(string name)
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
            var bmp = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(scene);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var stream = File.Create(Path.Combine(outDir,name+".png")); encoder.Save(stream);
        }
        // Sample text must work before Appearance has ever been opened and follow the pending guide language.
        foreach(var locale in WelcomeLanguages.All)
        {
            Set("_pendingWelcomeLanguage",locale.Tag);
            for(int i=0;i<3;i++)Check((string?)Call("GuideSample",(long)i)==locale.Strings["welcome.line"+i],"early guide sample "+locale.Tag+" "+i);
        }
        Set("_pendingWelcomeLanguage","en");
        window.Loaded -= M("OnLoaded").CreateDelegate<RoutedEventHandler>(window);
        window.Root.Opacity=1;
        try
        {
            window.Show();
            Call("UpdateTargets");
            Call("StartShapeLoop");
            Settle();
        Check(WelcomeLanguages.All.Length==44,"44 locales");
            foreach(var language in WelcomeLanguages.All)

        Check(language.Strings.Keys.Count(k=>k.StartsWith("welcome."))>=70 && WelcomeLanguages.Resolve([language.Tag],out _)==language.Tag,language.Tag);
        Check(WelcomePolicy.Setup(null,false)==WelcomePolicy.Pending && WelcomePolicy.Setup(null,true)==WelcomePolicy.Complete,"new and old profile");
        Check(Settings.UiLanguage=="en" && !Settings.FollowWindows && Settings.NeedsWelcome,"fresh English manual locale");
        Check(WelcomePolicy.Locale(null,false,"ru-RU")=="en" && WelcomePolicy.Locale(null,true,"ja-JP")=="ru" &&
            WelcomePolicy.Locale("ja",true,"ru-RU")=="ja","locale fallback and saved language");
        Set("_rehearsal",true);Set("_seasonHandoff",true);
        Panel("Welcome");
        Settle(300);
        var handoffInk=Part<WelcomeHandwriting>("Welcome","HelloInk");
        var seasonGeometryField=typeof(WelcomeHandwriting).GetField("_seasonHello",Private)!;
        var handoffGeometry=seasonGeometryField.GetValue(handoffInk);
        Check(handoffGeometry!=null,"native seasonal vector present");
        Shot("00-handoff");
        Settle(1650);
        if(window.CurrentStage==0)Settle(850);
        Settle(700);
        Check(window.CurrentStage==1 && ReferenceEquals(handoffGeometry,seasonGeometryField.GetValue(handoffInk)) &&
             handoffInk.Progress==1,"seasonal Hello survives language pose without redrawing");
        Shot("00-handoff-language");
        var handoffWheel=Part<ClockWheel>("Welcome","LanguageWheel");
        Check(handoffWheel.Value==WelcomeLanguages.Index("en"),"English wheel initially selected");
        handoffWheel.Value=WelcomeLanguages.Index("ja");Settle(40);
        handoffWheel.Value=WelcomeLanguages.Index("en");Settle(220);
        Check(ReferenceEquals(handoffGeometry,seasonGeometryField.GetValue(handoffInk))&&handoffInk.Progress==1,"quick return to English preserves seasonal geometry");
        handoffWheel.Value=WelcomeLanguages.Index("ja");Settle(40);
        handoffWheel.Value=WelcomeLanguages.Index("ru");Settle(40);
        handoffWheel.Value=WelcomeLanguages.Index("ja");Settle(2450);
        Check(handoffInk.WordIndex==6 && handoffInk.Progress==1,"quick wheel picks settle on latest greeting");
        Click(Part<Button>("Welcome","SetupLater"));Settle(850);
        Check(View()!="Welcome" && seasonGeometryField.GetValue(handoffInk)==null &&
            Part<StackPanel>("Welcome","SetupControls").Children.Count==0,"welcome returns to normal island and releases hidden controls");
        var before=(Settings.Scale,Settings.Glass,Settings.MiniComponents,Settings.MiniWeatherSeparate,Settings.UiLanguage,Settings.Gap,Settings.Clock24Hour,Settings.LyricChange);
        Panel("Menu");Settle(650);Shot("menu");
        Check(Page("Menu").FindName("TestGuideRow")==null,"no rehearsal item in production menu");
        Call("BeginGuideRehearsal");Settle(780);
        void Right(){
            foreach(var method in new[]{"Root_PreviewMouseDown","Root_PreviewMouseUp","Root_MouseRightButtonUp"}){
                var ev=new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Right);
                ev.RoutedEvent=method switch {"Root_PreviewMouseDown"=>Mouse.PreviewMouseDownEvent,"Root_PreviewMouseUp"=>Mouse.PreviewMouseUpEvent,_=>UIElement.MouseRightButtonUpEvent};
                if(method=="Root_MouseRightButtonUp")window.Root.RaiseEvent(ev);
                else Part<Button>("Welcome","WelcomeNext").RaiseEvent(ev);
                Check(ev.Handled && View()=="Welcome","right click stays in guide "+method);
            }
        }
        Right();
            Button B(string name)=>Part<Button>("Welcome",name);
            void Next(){Set("_nextWelcomeClick",0L);Click(B("WelcomeNext"));Settle(410);}
            void Stable(int stage)=>Check(Math.Abs(window.Pill.Clip.Bounds.Height-250)<1 && Math.Abs(window.Pill.Clip.Bounds.Width-346)<1,"stable guide "+stage);
        Stable(0);
        var ink=Part<WelcomeHandwriting>("Welcome","HelloInk");
        for(int i=0;i<WelcomeHandwriting.Words.Length;i++){
            ink.ShowGreeting(i,false);Settle(40);Shot("ink"+i);
        }
        ink.ShowGreeting(0,false);Settle(40);Shot("01");
            if(window.CurrentStage==0)Next();
            Settle(600);
            Check(window.CurrentStage==1,"language");
            var wheel=Part<ClockWheel>("Welcome","LanguageWheel");
            wheel.Value=WelcomeLanguages.Index("ja");Settle(2150);Shot("ja");Check(ink.WordIndex==6,"Japanese handwriting");
            wheel.Value=WelcomeLanguages.Index("ru");Settle(2100);Stable(1);Shot("02");
        var search=Part<TextBox>("Welcome","GuideSearch");
        search.Text="zzznotfound";
        Check(!B("WelcomeNext").IsEnabled,"empty search blocks next");
        search.Text="Русский";
        Check(B("WelcomeNext").IsEnabled,"language search recovers");
            Next();
            StackPanel Rows()=>Part<StackPanel>("Welcome","SetupControls");
            void Pick(Grid group,int index)=>Click((Button)((UniformGrid)group.Children[1]).Children[index]);
            for(int stage=2;stage<8;stage++){
                Check(window.CurrentStage==stage,"stage "+stage);

        if(stage==2){
            void Option(int row,int choice)=>Pick((Grid)((Grid)Rows().Children[row]).Children[2],choice);
            Option(1,1);Settle(400);Shot("inside");
            var clockPair=(StackPanel)((Grid)Rows().Children[0]).Children[1];
            var digits=(Digits)((StackPanel)((Border)clockPair.Children[0]).Child).Children[0];
            Check(!digits.Text.Contains(" "),"24h clock");
            Option(1,0);Settle(400);Shot("twelve");Check(digits.Text.Contains(" "),"12h clock");
            Option(1,1);Option(2,1);Settle(340);
            var pair=(StackPanel)((Grid)Rows().Children[0]).Children[1];
            Check(((Border)pair.Children[0]).ActualWidth>=118,"full size clock");
            Check(((Border)pair.Children[0]).ActualWidth>((Border)pair.Children[1]).ActualWidth,"separate weather smaller than clock");
            Right();
        }
        if(stage==3){
            Scrubber SizeBar()=>((Grid)((Button)Rows().Children[1]).Content).Children.OfType<Scrubber>().Single();
            void Adjust(int value){var bar=SizeBar();bar.GetType().GetMethod("MoveTo",Private)!.Invoke(bar,[(value-85)/45d]);}
                    Pick((Grid)Rows().Children[0],2);
            Click(B("GuideReset"));Settle(300);
            Check(SizeBar().Value==100,"reset appearance");
            Pick((Grid)Rows().Children[0],2);
            Adjust(85);Settle(400);Shot("small");
            Adjust(130);Settle(350);Stable(stage);Adjust(115);Settle(400);
            var gap=((Grid)((Button)Rows().Children[2]).Content).Children.OfType<Scrubber>().Single();
            gap.GetType().GetMethod("MoveTo",Private)!.Invoke(gap,[1d]);
            Check(gap.Value==24 && ((Spring)F("_topGap").GetValue(window)!).Target==24,"edge slider max");
            void Release(Scrubber bar,int index){
                typeof(Scrubber).GetField("_dragging",Private)!.SetValue(bar,true);
                var up=new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left){RoutedEvent=UIElement.PreviewMouseLeftButtonUpEvent};
                ((Button)Rows().Children[index]).RaiseEvent(up);
            }
            Release(SizeBar(),1);Settle(90);Shot("closing");Settle(470);Shot("pill");
            Check(Math.Abs(((Spring)F("_userScale").GetValue(window)!).Target-1.15)<.001,"live scale");
            Check(Part<Border>("Welcome","DemoArt").Width==22,"compact artwork");
            Check(Math.Abs(window.Pill.Clip.Bounds.Height-34)<1 && Math.Abs(window.Pill.Clip.Bounds.Width-210)<1,"compact player geometry");
            Settle(2200);Stable(stage);
            Release(gap,2);Settle(530);
            Check(FieldName("_peeking")=="True","gap release peeks");
            Settle(2200);Stable(stage);
            Check(window.CurrentStage==3 && SizeBar().Value==115 && gap.Value==24,"returns to same settings");
                }
        if(stage==4){
            Check(((UniformGrid)Rows().Children[0]).Children.Count==4,"four backgrounds");
            var tile=(RadioButton)((UniformGrid)Rows().Children[0]).Children[3];
            tile.IsChecked=true;tile.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,tile));
            Settle(450);Shot("player");
            var eq=Part<Equalizer>("Welcome","DemoTail");
            Check(!eq.Dots&&!eq.Prism,"ordinary bars");var beforeBeat=eq.Level(1);Settle(420);
            Check(!SystemParameters.ClientAreaAnimation || Math.Abs(eq.Level(1)-beforeBeat)>.00001,"equalizer follows preview");
            Click(B("DemoPill"));Settle(500);Shot("mini");
            Check(!Part<BackdropPreview>("Welcome","GuideBackground").IsVisible,"compact player has no expanded background");
            Click(B("DemoPill"));Settle(400);
        }
        Stable(stage);

        if(stage==5){
            var strip=(UniformGrid)Rows().Children[0];
            Check(strip.Children.Count==3,"three line effects");
            Right();
            foreach(RadioButton button in strip.Children){
                button.IsChecked=true;button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,button));
                    Settle(630);
                    var meter=Part<Equalizer>("Welcome","DemoTail");
                    var effect=((LyricPreview)button.Content).Change;
                    Shot("peek"+effect);
                    Check(FieldName("_peeking")=="True" && meter.IsVisible && meter.ActualWidth>0,"visible mini meter");
                    double low=meter.Level(1),high=low;
                    for(int t=0;t<10;t++){ Settle(100);low=Math.Min(low,meter.Level(1));high=Math.Max(high,meter.Level(1)); }
                    Console.WriteLine($"mini {effect} range {low}..{high}");
                    Check(high-low>.03,"moving bars");
                    Shot("mid"+effect);
                    Check(FieldName("_peekIndex")=="1","second line");
                    Settle(1450);Shot("end"+effect);
                    Check(FieldName("_peekIndex")=="2","third line");
                    Settle(1800);Stable(stage);
                    Check(FieldName("_peeking")=="False" && button.IsChecked==true,"returned to selection");
                Check(Part<LyricPreview>("Welcome","GuideLine").Change==((LyricPreview)button.Content).Change,"selected transition matches");
            }
            var stamp=FieldName("_guideLineNumber");
            Settle(2650);
            Check(!SystemParameters.ClientAreaAnimation||stamp!=FieldName("_guideLineNumber"),"automatic line transition");
            Settle(600);
        }
        if(stage==7){
            Shot("gestures");
            Click((Button)((UniformGrid)Rows().Children[0]).Children[0]);Settle(400);Stable(stage);Shot("expanded");
            Right();Check(FieldName("_guideMenu")=="True" && Part<UniformGrid>("Welcome","DemoMenu").IsVisible,"demo menu");
        }
                Settle(270);Shot("0"+(stage+1));Next();
            }
            Settle(850);Shot("09-finished");
            Check(View()!="Welcome" && FieldName("_panel")=="None","finish uses regular current mini target");
            Panel("Menu");Settle(750);Shot("menu");
            Call("BeginGuideRehearsal");Settle(550);
            if(window.CurrentStage==0)Next();
            wheel.Value=WelcomeLanguages.Index("ar");Settle(690);Shot("ar");
            Next();Next();
            Check(window.CurrentStage==3,"second walkthrough reached selected step");
            Set("_forcedView",Enum.Parse(F("_view").FieldType,"Loading"));Call("UpdateView");Settle(480);
            Check(View()=="Loading" && FieldName("_guideSuspended")=="True","guide yielded to forced view");
            F("_forcedView").SetValue(window,null);Call("UpdateView");Settle(850);
            Check(View()=="Welcome" && window.CurrentStage==3 && FieldName("_rehearsal")=="True","replay resumes stage without turning into first-run");
            Click(B("SetupLater"));Settle(600);

        Check(((Spring)F("_topGap").GetValue(window)!).Target==Settings.Gap && Math.Abs(((Spring)F("_userScale").GetValue(window)!).Target-Settings.Scale/100d)<.001,"restored gap and scale");
        Check(!((FrameLoop)F("_guideLoop").GetValue(window)!).Running && F("_guideRhythm").GetValue(window)==null && F("_returnGuide").GetValue(window)==null && Part<StackPanel>("Welcome","SetupControls").Children.Count==0,"preview loop, data, return timer and dynamic controls released");
        Check(before==(Settings.Scale,Settings.Glass,Settings.MiniComponents,Settings.MiniWeatherSeparate,Settings.UiLanguage,Settings.Gap,Settings.Clock24Hour,Settings.LyricChange)&&Settings.GuideGlass==null,"replay preserves settings");
            return 0;
        }
        finally{window.Close();}
    }
}
