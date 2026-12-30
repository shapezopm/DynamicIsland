using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Text.Json;
using Microsoft.Win32;

namespace DynamicIsland;

public partial class MainWindow
{
    const int LastGuideStep=7;
    sealed record SetupPlan
    {
        public int Version {get;set;}=3;
        public int Confirmed {get;set;}
        public LyricChange Transition {get;set;}=Settings.LyricChange;
        public int Step {get;set;}
        public bool Auto {get;set;}=Settings.FollowWindows;
        public string Language {get;set;}=Settings.UiLanguage;
        public bool SeparateWeather {get;set;}=Settings.MiniWeatherSeparate;
        public bool Clock24 {get;set;}=Settings.Clock24Hour;
        public int Gap {get;set;}=Settings.Gap;
        public int Background {get;set;}=(int)Settings.Backdrop;
        public int Glass {get;set;}=Settings.Glass?(Settings.TransparentGlass?3:Settings.LiquidGlass?2:1):0;
        public int Size {get;set;}=Settings.Scale;
        public bool Start {get;set;}
        public bool Full {get;set;}=Settings.HideFullscreen;
        public bool Alerts {get;set;}=Settings.Alerts;
    }
    SetupPlan _plan=new(),_saved=new();
    double _guideWidth=346,_guideHeight=250;
    bool _rehearsal,_guideSuspended,_introBack,_peeking,_guideExpanded,_guideMenu,_guidedLeft,_guidedRight;
    string _guideQuery="";
    WelcomeLanguages.Entry[] _matching=WelcomeLanguages.All;
    DispatcherTimer? _returnGuide;
    // The viewer gets four seconds *in the compact player*, not four seconds from the button click.
    const double LinePreviewSeconds=4, LineCueSeconds=1.30;
    void CancelPeekReturn()
    {
        if(_returnGuide is {} timer){timer.Stop();timer.Tick-=ReturnToGuide;_returnGuide=null;}
    }
    void ArmPeekReturn(double seconds)
    {
        CancelPeekReturn();
        _returnGuide=new DispatcherTimer {Interval=TimeSpan.FromSeconds(seconds)};
        _returnGuide.Tick+=ReturnToGuide;
        _returnGuide.Start();
    }
    void ReturnToGuide(object? sender,EventArgs e)
    {
        if(!ReferenceEquals(sender,_returnGuide))return;
        CancelPeekReturn();
        if(_view==View.Welcome && _peeking)Peek(false);
    }
    internal int CurrentStage=>_guideStep;
    void GuideResetClick(object sender,RoutedEventArgs e)
    {
        e.Handled=true;
        switch(_guideStep){
            case 2:_plan.SeparateWeather=false;_plan.Clock24=true;break;
            case 3:_plan.Glass=0;_plan.Size=100;_plan.Gap=8;break;
            case 4:_plan.Background=0;break;
            case 5:_plan.Transition=LyricChange.Wave;break;
            case 6:_plan.Start=false;_plan.Full=_plan.Alerts=true;break;
            default:return;
        }
        BuildGuideControls();LayoutGuide();
    }
    // Internal rehearsal entry point for isolated QA only; not exposed in the user menu.
    void BeginGuideRehearsal()
    {
        if(_panel!=Panel.Menu)return;
        _guidePending=false;_guideSuspended=false;_rehearsal=true;_guideStep=0;
        ShowPanel(Panel.Welcome);
    }
    T Part<T>(string name) where T:FrameworkElement=>WelcomePart<T>(_views[View.Welcome],name);
    string Tr(string key)=>WelcomeLanguages.Map[_pendingWelcomeLanguage].Strings["welcome."+key];
    static Viewbox Fit(string label,double size=13)=>new(){StretchDirection=StretchDirection.DownOnly,
        Margin=new Thickness(4,0,4,0),Child=new TextBlock{Text=label,FontSize=size,FontWeight=FontWeights.SemiBold}};
    void BeginGuide(FrameworkElement page)
    {
        _introBack=_peeking=_guideExpanded=_guideMenu=_guidedLeft=_guidedRight=false;
        _helloIndex=1;_welcomeVisualStep=-1;_drawnChooserLanguage="";_nextWelcomeClick=0;
        bool resumed=_guideSuspended;
        _guideSuspended=false;
        if(!resumed)_plan=new SetupPlan { Start=Autostart.Enabled };
        if(!resumed && !_rehearsal)
        {
            try
            {
                using var key=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey);
                if(key?.GetValue("GuideDraft1") is string raw && JsonSerializer.Deserialize<SetupPlan>(raw) is {Version:1 or 2 or 3} draft)
                {
                    if(draft.Version==1 && draft.Step is 5 or 6)draft.Step++;
                if(draft.Version<3)draft.Confirmed=(1<<Math.Clamp(draft.Step,1,LastGuideStep))-2;
                    draft.Confirmed&=(1<<LastGuideStep)-2;
                    draft.Version=3;
                if(!Enum.IsDefined(draft.Transition))draft.Transition=LyricChange.Wave;
                _plan=draft;
                    if(draft.Auto)_plan.Language=WelcomeLanguages.SystemChoice.Tag;
                    else if(!WelcomePolicy.IsLocale(draft.Language))_plan.Language=Settings.UiLanguage;
                _plan.Glass=Math.Clamp(draft.Glass,0,3);
                _plan.Background=draft.Background is >=0 and <4?draft.Background:0;
                _plan.Gap=Math.Clamp(draft.Gap/2*2,0,24);
                _plan.Size=Math.Clamp((draft.Size/5)*5,85,130);
                    _guideStep=draft.Step is >=1 and <=LastGuideStep?draft.Step:1;
                }
            }catch(Exception ex){App.Log(ex);}
        }
        if(!resumed)
        {
            _pendingWelcomeLanguage=_plan.Language;
            _saved=_plan with {};
        }
        _guideQuery="";_matching=WelcomeLanguages.All;
        Part<TextBox>("GuideSearch").Clear();
    }

    // Only the isolated registry persistence probe opts in; all other visual
    // probes remain read-only and the production rehearsal never persists.
    internal bool IsolatedGuideCommitProbe {get;init;}
    bool GuideWritesEnabled=>!_rehearsal && (!IsolatedVisualProbe || IsolatedGuideCommitProbe);
    void SaveStage()
    {
        if(!GuideWritesEnabled)return;
        _saved.Step=Math.Max(1,_guideStep);
        using var key=Registry.CurrentUser.CreateSubKey(AppProfile.SettingsKey);
        key.SetValue("GuideDraft1",JsonSerializer.Serialize(_saved));
    }

    void ConfirmStage()
    {
        switch(_guideStep)
        {
            case 1:
                if(_matching.Length==0)return;
                if(_guideQuery.Length>0)ChooseGuideLanguage();
                _plan.Language=_pendingWelcomeLanguage;_saved.Language=_plan.Language;_saved.Auto=_plan.Auto;break;
            case 2:_saved.SeparateWeather=_plan.SeparateWeather;_saved.Clock24=_plan.Clock24;break;
            case 3:_saved.Size=_plan.Size;_saved.Glass=_plan.Glass;_saved.Gap=_plan.Gap;break;
            case 4:_saved.Background=_plan.Background;break;
            case 5:_saved.Transition=_plan.Transition;break;
            case 6:_saved.Start=_plan.Start;_saved.Full=_plan.Full;_saved.Alerts=_plan.Alerts;break;
            case LastGuideStep: FinishWelcome();return;
        }
        _saved.Confirmed|=1<<_guideStep;
        _guideStep++;_guideMenu=_guideExpanded=false;
        SaveStage();
        RefreshLanguageFace(_views[View.Welcome],true,false);
    }
    void SetupLaterClick(object sender,RoutedEventArgs e){e.Handled=true;if(_view==View.Welcome)FinishWelcome();}
    void FinishWelcome()
    {
        if(GuideWritesEnabled)
        {
            try
            {
                PersistGuide();
            }catch(Exception ex){App.Log(ex);Part<Button>("WelcomeNext").Content=Fit(Tr("retry"));Part<TextBlock>("StepNumber").ToolTip=Tr("saveError");return;}
        }
        _guidePending=false;
        ShowPanel(Panel.None);
    }
    void PersistGuide()
    {
        SaveStage();
        using var key=Registry.CurrentUser.CreateSubKey(AppProfile.SettingsKey);
        bool Confirmed(int stage)=>(_saved.Confirmed&(1<<stage))!=0;
        if(Confirmed(1))
        {
            Settings.SetLanguage(_saved.Language,_saved.Auto);
            ApplyShellLanguage();
        }
        if(Confirmed(2))
        {
            Settings.Clock24Hour=_saved.Clock24;
            Settings.MiniWeatherSeparate=_saved.SeparateWeather;
            Settings.MiniComponents|=MiniComponent.Weather;
            if(!Settings.Weather){if(IsolatedVisualProbe)Settings.Weather=true;else SetWeather(true);}
            UpdateClock();
        }
        if(Confirmed(3))
        {
            Settings.Scale=_saved.Size;
            Settings.Gap=_saved.Gap;
            Settings.Glass=_saved.Glass!=0;
            Settings.LiquidGlass=_saved.Glass==2;
            Settings.TransparentGlass=_saved.Glass==3;
        }
        if(Confirmed(4))Settings.Backdrop=(Backdrop)_saved.Background;
        if(Confirmed(5))Settings.LyricChange=_saved.Transition;
        if(Confirmed(6))
        {
            Settings.Alerts=_saved.Alerts;Settings.HideFullscreen=_saved.Full;
            if(!AppProfile.Comparison && _saved.Start!=Autostart.Enabled)Autostart.Set(_saved.Start);
        }
        _userScale.Target=Settings.Scale/100d;
        UpdateSwitches(false);
        key.SetValue("WelcomeResult1",JsonSerializer.Serialize(_saved));
        Settings.CompleteWelcome();
        key.DeleteValue("GuideDraft1",false);
    }
    void StopGuide()
    {
        CancelPeekReturn();_peeking=false;_peekStart=0;_peekLine=null;
        var zone=Part<Grid>("PreviewZone");zone.BeginAnimation(OpacityProperty,null);zone.Opacity=1;
        _guideLoop?.Stop();_guideTiles.Clear();_refreshGuideClock=null;
        _guideRhythm=null;_guideTime=0;Array.Clear(_guideBands);
        _topGap.Target=Settings.Gap;_userScale.Target=Settings.Scale/100d;
        Part<Grid>("SetupContent").RowDefinitions[0].Height=new GridLength(29);
        Part<Grid>("SetupContent").RowDefinitions[2].Height=new GridLength(38);
        if(_textEntryOpen)SetTextEntry(false);
        if(Settings.GuideGlass!=null){
            Settings.GuideGlass=null;
            SyncGuideGlass();
        }
        Part<BackdropPreview>("GuideBackground").SetVisible(false);
        if(!_guideSuspended)_rehearsal=false;
    }

    void ReleaseWelcomeContent(FrameworkElement page)
    {
        WelcomePart<StackPanel>(page,"SetupControls").Children.Clear();
        WelcomePart<WelcomeHandwriting>(page,"HelloInk").ShowGreeting(1,false);
        WelcomePart<TextBox>(page,"GuideSearch").Clear();
    }

    void PrepareGuidePage(FrameworkElement page)
    {
        bool change=_welcomeVisualStep!=_guideStep;
        if(_guideStep!=2)_refreshGuideClock=null;
        var locale=WelcomeLanguages.Map[_pendingWelcomeLanguage];
        var flow=locale.Rtl?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        foreach(var name in new[]{"SetupHeader","SetupControls","GuideFooter"})Part<FrameworkElement>(name).FlowDirection=flow;
        string title=Tr(new[]{"title","language","mini","appearance","backdrops","lineChange","behavior","guideTitle"}[_guideStep]);
        var reset=Part<Button>("GuideReset");
        reset.SetVisible(_guideStep is >=2 and <=6);
        reset.ToolTip=Tr("defaults");
        AutomationProperties.SetName(reset,Tr("defaults"));
        var back=Part<Button>("WelcomeBack");back.Content=Fit((_guideStep==0?"":locale.Rtl?"›  ":"‹  ")+title,13);
        back.IsHitTestVisible=back.Focusable=_guideStep!=0;
        AutomationProperties.SetName(back,Tr("back")+" · "+title);
        Part<TextBlock>("StepNumber").Text=$"0{_guideStep+1}  /  {LastGuideStep+1:00}";
        AutomationProperties.SetName(Part<TextBlock>("StepNumber"),Tr("step").Replace("{step}",(_guideStep+1).ToString()).Replace("{total}",(LastGuideStep+1).ToString()));
        Part<Grid>("HelloFace").SetVisible(_guideStep<=1);

        if(_guideStep==0)Part<WelcomeHandwriting>("HelloInk").SetVisible(true);
        var go=Part<Button>("WelcomeNext");
        Grid.SetColumn(go,_guideStep==LastGuideStep?0:1);
        Grid.SetColumnSpan(go,_guideStep==LastGuideStep?2:1);
        string label=Tr(_guideStep==0?"start":_guideStep==LastGuideStep?"done":"continue");
        go.Content=Fit(label);AutomationProperties.SetName(go,label);
        var later=Part<Button>("SetupLater");later.SetVisible(_guideStep!=LastGuideStep);later.Content=Fit(Tr("later"));AutomationProperties.SetName(later,Tr("later"));
        var wheel=Part<ClockWheel>("LanguageWheel");
        _syncingLanguage=true;
        try{
            if(change&&_guideStep==1)
            {
                _matching=WelcomeLanguages.All;_guideQuery="";
                Part<TextBox>("GuideSearch").Clear();
                wheel.Labels=WelcomeLanguages.Labels;
                wheel.SetVisible(true);Part<TextBlock>("LanguageCaption").SetVisible(false);
                wheel.ShowValue(LocaleWheelValue(_pendingWelcomeLanguage),false);
            }
        }finally{_syncingLanguage=false;}
        var search=Part<TextBox>("GuideSearch");Part<TextBlock>("SearchHint").Text=Tr("search");
        Part<TextBlock>("SearchHint").SetVisible(search.Text.Length==0);
        Part<Button>("WelcomeNext").IsEnabled=_guideStep!=1||_matching.Length>0;
        search.ToolTip=Tr("search");AutomationProperties.SetName(search,Tr("search"));
        AutomationProperties.SetName(wheel,Tr("language"));
        Part<StackPanel>("GuideFace").SetVisible(_guideStep>=2);
        if(change&&_guideStep>=2)BuildGuideControls();
        LayoutGuide();
    }
    void GuideSearchChanged(object sender,TextChangedEventArgs e)
    {
        if(_syncingLanguage||_view!=View.Welcome||_guideStep!=1)return;
        _guideQuery=((TextBox)sender).Text.Trim();
        _matching=WelcomeLanguages.All.Where(a=>string.Join(' ',a.Tag,a.Name,a.Search).Contains(_guideQuery,StringComparison.OrdinalIgnoreCase)).OrderByDescending(a=>string.Equals(a.Tag,_guideQuery,StringComparison.OrdinalIgnoreCase)).ToArray();
        var wheel=Part<ClockWheel>("LanguageWheel");
        Part<TextBlock>("SearchHint").SetVisible(Part<TextBox>("GuideSearch").Text.Length==0);
        Part<Button>("WelcomeNext").IsEnabled=_matching.Length>0;
        wheel.SetVisible(_matching.Length>0);
        var caption=Part<TextBlock>("LanguageCaption");caption.Text=Tr("noResults");caption.SetVisible(_matching.Length==0);
        if(_matching.Length==0)return;
        _syncingLanguage=true;
        try{wheel.Labels=string.Join('|',_matching.Select(a=>a.Name));wheel.Value=Math.Max(0,Array.FindIndex(_matching,a=>a.Tag==_pendingWelcomeLanguage));}
        finally{_syncingLanguage=false;}
    }
    void GuideWheelRelease(object sender,MouseButtonEventArgs e)
    {
        if(_matching.Length==1 && _guideQuery.Length>0)ChooseGuideLanguage();
    }
    void SetupKeyDown(object sender,KeyEventArgs e)
    {
        if(_peeking&&e.Key==Key.Escape){Peek(false);e.Handled=true;return;}
        if(_guideStep==1)
        {
            var search=Part<TextBox>("GuideSearch");
            if(e.Key==Key.F&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){search.Focus();e.Handled=true;}
            if(search.IsFocused&&e.Key==Key.Enter)
            {
                if(_matching.Length>0)ChooseGuideLanguage();
                e.Handled=true;return;
            }
        }
        if(e.Key==Key.Enter&&!e.IsRepeat&&e.OriginalSource is not ButtonBase)NextWelcome_Click(sender,e);
    }
    void ChooseGuideLanguage()
    {
        if(_view!=View.Welcome||_guideStep!=1||_matching.Length==0)return;
        _pendingWelcomeLanguage=_matching[Part<ClockWheel>("LanguageWheel").Value].Tag;_plan.Auto=false;
        Part<TextBox>("GuideSearch").Clear();
        RefreshLanguageFace(_views[View.Welcome],true,true);
        Part<ClockWheel>("LanguageWheel").Focus();
    }
    Button GuideButton(string title,Action action)
    {
        var b=new Button{Content=Fit(title,12),Style=(Style)FindResource("ChipButton"),Focusable=true,Height=32,Background=Brushes.Transparent};
        AutomationProperties.SetName(b,title);
        b.Click+=(_,e)=>{e.Handled=true;action();};
        return b;
    }
    Grid Choices(string id,string[] titles,int value,Action<int> change)
    {
        var g=new Grid{Height=34,Margin=new Thickness(0,2,0,2),Tag=id};
        var track=new Segments{ShowLabels=false,Labels=new string('|',titles.Length-1),IsHitTestVisible=false};
        track.Set(value,false);g.Children.Add(track);
        var cells=new UniformGrid{Rows=1};
        for(int i=0;i<titles.Length;i++)
        {
            int n=i;
            var b=GuideButton(titles[i],()=>{
                track.Set(n,true);
                foreach(Button item in cells.Children)item.Opacity=ReferenceEquals(item,cells.Children[n])?1:.73;
                change(n);
            });
            b.Opacity=value==i?1:.73;b.Margin=default;
            
            cells.Children.Add(b);
        }
        g.Children.Add(cells);
        return g;
    }
    Button GuideSlider(string key,Glyph icon,int min,int max,int step,int value,string unit,Action<int> change)
    {
        var grid=new Grid();
        var row=new Button{Style=(Style)FindResource("RowButton"),Content=grid,Height=33,Focusable=true,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        grid.Children.Add(new Icon{Kind=icon,Style=(Style)FindResource("RowIcon")});
        var label=Fit(Tr(key));label.HorizontalAlignment=HorizontalAlignment.Left;label.Margin=new Thickness(28,0,168,0);
        grid.Children.Add(label);
        var digits=new Digits{Text=value+unit,Foreground=(Brush)FindResource("Dim"),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
        var slider=new Scrubber{Style=(Style)FindResource("RowSlider"),Minimum=min,Maximum=max,Step=step,FlowDirection=FlowDirection.LeftToRight};
        slider.Set(value,false);
        void Set(int next){
            value=Math.Clamp(next,min,max);digits.Text=value+unit;
            if(slider.Value!=value)slider.Set(value,true);
            AutomationProperties.SetName(row,Tr(key)+" "+digits.Text);
            change(value);LayoutGuide();
        }
        slider.Changed+=(_,_)=>Set((int)slider.Value);
        slider.DragReleased+=(_,_)=>{
            // Finish ButtonBase capture before hiding the source row.
            Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
                if(_view==View.Welcome && _guideStep==3 && row.IsVisible && !_peeking)Peek(true);
            }));
        };
        row.PreviewMouseWheel+=(_,e)=>{e.Handled=true;Set(value+step*Math.Sign(e.Delta));};
        row.PreviewKeyDown+=(_,e)=>{
            if(e.Key is Key.Left or Key.Right){e.Handled=true;Set(value+(e.Key==Key.Right?step:-step));}
        };
        AutomationProperties.SetName(row,Tr(key)+" "+digits.Text);
        grid.Children.Add(slider);grid.Children.Add(digits);return row;
    }

    // Five normalized frequency bands at 30 Hz. No playback or system audio capture.
    Action? _refreshGuideClock;
    readonly double[] _guideBands=new double[5];
    readonly List<BackdropPreview> _guideTiles=[];
    FrameLoop? _guideLoop;
    double _guideTime;
    byte[]? _guideRhythm;
    void SyncGuideRhythm()
    {
        if(_guideStep<3){_guideLoop?.Stop();return;}
        if(_guideRhythm==null){
            using var stream=typeof(MainWindow).Assembly.GetManifestResourceStream("GuideRhythm.bin")!;
            _guideRhythm=new byte[stream.Length];stream.ReadExactly(_guideRhythm);
        }
        _guideLoop??=new FrameLoop(AdvanceGuideRhythm,1d/30);
        if(!_guideLoop.Running)AdvanceGuideRhythm(1d/30);
        if(SystemParameters.ClientAreaAnimation||_peeking)_guideLoop.Start();else _guideLoop.Stop();
    }
    bool AdvanceGuideRhythm(double dt)
    {
        if(_view!=View.Welcome || _guideStep<3 || _guideRhythm==null)return false;
        if(!Root.IsVisible || Root.Opacity<.01)return true;
        int frames=_guideRhythm.Length/_guideBands.Length;
        _guideTime=(_guideTime+dt)%(frames/30d);
        int start=(int)(_guideTime*30)*_guideBands.Length;
        for(int i=0;i<_guideBands.Length;i++){
            double target=.07+.93*_guideRhythm[start+i]/255d;
            _guideBands[i]+=(target-_guideBands[i])*(1-Math.Exp(-dt/(target>_guideBands[i]?.024:.106)));
        }
        Part<Equalizer>("DemoTail").FollowPreviewBands(_guideBands,dt);
        if(_peeking){
            AdvancePeekLine(dt);
            var progress=Part<Border>("GuideProgress");
            if(progress.IsVisible && progress.RenderTransform is ScaleTransform scale){
                if(scale.IsFrozen)progress.RenderTransform=scale=scale.Clone();
                scale.ScaleX=_guideTime*30/frames;
            }
        }else if(_guideStep==4){
            Part<BackdropPreview>("GuideBackground").GuideFrame(_guideBands,_guideTime);
            foreach(var tile in _guideTiles)tile.GuideFrame(_guideBands,_guideTime);
        }else if(_guideStep==5){
            AdvanceGuideLyrics(dt);
        }
        return true;
    }

    void BuildGuideControls()
    {
        var host=Part<StackPanel>("SetupControls");
        host.Children.Clear();_guideExpanded=_guideMenu=false;
        void Add(UIElement content)=>host.Children.Add(content);
        var zone=Part<Grid>("PreviewZone");
        zone.SetVisible(_guideStep is >=3 and <=LastGuideStep);
        _guideTiles.Clear();
        var bg=Part<BackdropPreview>("GuideBackground");
        bg.SetVisible(_guideStep==4);
        if(_guideStep==2)BuildWeatherChoice(host);
        if(_guideStep==3)
        {
            Add(Choices("material",[Tr("off"),Tr("standard"),Tr("liquid"),Tr("clear")],_plan.Glass,n=>{_plan.Glass=n;PaintMaterial();}));
            Add(GuideSlider("size",Glyph.Size,85,130,5,_plan.Size,"%",v=>_plan.Size=v));
            Add(GuideSlider("gap",Glyph.Gap,0,24,2,_plan.Gap," px",v=>_plan.Gap=v));
        }
        if(_guideStep==4)
        {
            var tiles=new UniformGrid{Rows=1,Height=64,Margin=new Thickness(0,6,0,0)};
            Color[] palette=[Color.FromRgb(255,154,91),Color.FromRgb(136,83,194),Color.FromRgb(81,148,195)];
            void Pick(int n){
                _plan.Background=n;bg.Kind=(Backdrop)n;bg.Tint(palette);
            }
            Pick(_plan.Background);
            var names=new[]{"glow","matrix","stars","mix"}.Select(Tr).ToArray();
            for(int i=0;i<names.Length;i++){
                int n=i;
                var preview=new BackdropPreview{Kind=(Backdrop)n};preview.Tint(palette);
                preview.GuideFrame(_guideBands,_guideTime);_guideTiles.Add(preview);
                var tile=new RadioButton{Style=(Style)FindResource("PreviewTile"),Tag=names[n],Content=preview,IsChecked=_plan.Background==n};
                AutomationProperties.SetName(tile,names[n]);
                tile.Click+=(_,e)=>{e.Handled=true;Pick(n);};
                tiles.Children.Add(tile);
            }
            Add(tiles);
        }
        if(_guideStep==5)BuildGuideLyrics(host);
        if(_guideStep==6)
        {
            void Opt(string name,bool value,Action<bool> apply)
            {
                var t=new Toggle{Style=(Style)FindResource("RowSwitch")};t.Set(value,false);
                var b=GuideButton(Tr(name),()=>{value=!value;t.Set(value,true);apply(value);});
                b.Height=34;b.Style=(Style)FindResource("RowButton");b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var g=new Grid();var label=Fit(Tr(name));label.HorizontalAlignment=HorizontalAlignment.Left;label.Margin=new Thickness(30,0,61,0);
                g.Children.Add(new Icon{Kind=name=="autostart"?Glyph.Windows:name=="fullscreen"?Glyph.Expand:Glyph.Bell,
                    Width=15,Height=15,Fill=Brushes.White,Opacity=.8,Margin=new Thickness(6,0,0,0),HorizontalAlignment=HorizontalAlignment.Left});
                g.Children.Add(label);g.Children.Add(t);b.Content=g;b.ToolTip=Tr(name+"Hint");Add(b);
            }
            Opt("autostart",_plan.Start,v=>_plan.Start=v);
            Opt("fullscreen",_plan.Full,v=>{_plan.Full=v;if(v&&SystemParameters.ClientAreaAnimation)Part<Button>("DemoPill").BeginAnimation(OpacityProperty,new DoubleAnimation(1,.05,Motion.Ms(310)){AutoReverse=true,FillBehavior=FillBehavior.Stop});});
            Opt("alerts",_plan.Alerts,v=>{_plan.Alerts=v;ShowDemo();if(v)Part<TextBlock>("DemoText").Text=Tr("alerts");});
        }
        if(_guideStep==LastGuideStep)
        {
            BuildGestureCards(host);
        }
        if(SystemParameters.ClientAreaAnimation)host.BeginAnimation(OpacityProperty,new DoubleAnimation(.2,1,Motion.Ms(210)){FillBehavior=FillBehavior.Stop});
        ShowDemo();
    }
    void PaintMaterial()
    {
        if(IsolatedVisualProbe)return;
        int mode=_guideStep<3?0:_plan.Glass;
        if(Settings.GuideGlass==mode)return;
        Settings.GuideGlass=mode;
        SyncGuideGlass();
    }
    void SyncGuideGlass()
    {
        if(IsolatedVisualProbe || _exiting)return;
        GlassSession.Stop();Body.InvalidateVisual();SyncGlass(true);UpdateTargets();
    }
    void LayoutGuide()
    {
        var page=_views[View.Welcome];
        int size=_guideStep>=3?_plan.Size:100;
        var mini=PillShapes[View.Media];
        _guideWidth=_peeking?mini.Width:346;
        _guideHeight=_peeking?mini.Height:250;
        _userScale.Target=(_peeking?size:Settings.Scale)/100d;
        _topGap.Target=_guideStep>=3?_plan.Gap:Settings.Gap;
        Part<Grid>("GuideBody").Margin=_peeking?default:new Thickness(2,2,2,4);
        page.Width=_guideWidth;page.Height=_guideHeight;
        Part<Grid>("SetupContent").Margin=_peeking?default:new Thickness(16,11,16,13);
        Part<Grid>("SetupHeader").SetVisible(!_peeking);
        Part<Grid>("GuideFooter").SetVisible(!_peeking);
        Part<StackPanel>("SetupControls").SetVisible(!_peeking);
        var spot=MediaSpots[View.Media];
        var track=Part<Grid>("DemoTrack");
        track.Width=_peeking?mini.Width:_guideStep==5?270:double.NaN;
        track.Height=_peeking?mini.Height:46;
        track.Margin=_peeking?default:new Thickness(7,0,7,0);
        var art=Part<Border>("DemoArt");
        art.Width=art.Height=_peeking?spot.CoverSize:Math.Min(40,33*size/100d);
        art.Margin=_peeking?new Thickness(spot.CoverLeft,0,0,0):default;
        art.CornerRadius=new CornerRadius(_peeking?5:10);
        var eq=Part<Equalizer>("DemoTail");
        eq.Width=spot.BarsWidth;eq.Height=spot.BarsHeight;
        eq.Margin=_peeking?new Thickness(0,0,spot.BarsRight,0):default;
        eq.Dots=false;eq.Prism=false;
        Part<TextBlock>("DemoText").FontSize=_peeking?13:15*size/100d;
        Part<Grid>("PreviewZone").Height=_peeking?mini.Height:_guideStep switch{3=>38,4 or 5=>72,6=>36,LastGuideStep=>58,_=>54};
        Part<BackdropPreview>("GuideBackground").SetVisible(!_peeking&&_guideStep==4);
        Part<Border>("GuideProgress").SetVisible(_peeking&&Settings.MiniProgress);
        SyncGuideRhythm();
        PaintMaterial();
        UpdateTargets();StartShapeLoop();
    }
    void ShowDemo()
    {
        var transport=Part<StackPanel>("DemoTransport");
        bool expanded=_guideExpanded&&!_peeking&&!_guideMenu;
        transport.SetVisible(expanded);
        if(expanded&&SystemParameters.ClientAreaAnimation)transport.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,Motion.Ms(230)){FillBehavior=FillBehavior.Stop});
        var demo=Part<Button>("DemoPill");
        demo.ToolTip=_guideStep==4?Tr("sourceHint"):Tr("preview");
        AutomationProperties.SetName(demo,Tr("preview"));
        Part<Grid>("DemoTrack").SetVisible(!_guideMenu);
        Part<Viewbox>("GuideCaption").SetVisible(!_peeking&&_guideStep!=5);
        Part<Canvas>("GuideLyricBox").SetVisible(_peeking);
        Part<LyricPreview>("GuideLine").SetVisible(_guideStep==5&&!_peeking);
        if(_guideStep==5&&!_peeking)Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>AdvanceGuideLyrics(0)));
        Part<UniformGrid>("DemoMenu").SetVisible(_guideMenu);
        var label=Part<TextBlock>("DemoText");
        label.Text=Tr("sample");
        if(SystemParameters.ClientAreaAnimation)label.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,Motion.Ms(180)){FillBehavior=FillBehavior.Stop});
    }
    CompactLyric? _peekLine;
    double _peekOverflow;
    long _peekStart;
    int _peekIndex;

    string GuideSample(long index)
    {
        int i=(int)(index%3);
        return Tr("line"+i);
    }

    void FitGuidePlayer(double width,double height)
    {
        var page=_views[View.Welcome];
        page.Width=width;
        page.Height=height;
        Part<Grid>("DemoTrack").Width=width;
        CentreCompactLines(width,Part<CompactLyric>("GuideLyricA"),Part<CompactLyric>("GuideLyricB"));
        // Keep the first line still while the same shape spring as the real player is closing.
        if(_peekStart==0 && Math.Abs(height-PillShapes[View.Media].Height)<.75)
        {
            _peekStart=System.Diagnostics.Stopwatch.GetTimestamp();
            ArmPeekReturn(_guideStep==5?LinePreviewSeconds:2);
        }
    }

    void AdvancePeekLine(double dt)
    {
        double seconds=_guideStep==5?LineCueSeconds:1.13;
        double elapsed=_peekStart==0?0:System.Diagnostics.Stopwatch.GetElapsedTime(_peekStart).TotalSeconds;
        int line=_guideStep==5?Math.Min(2,(int)(elapsed/seconds)):(int)(elapsed/seconds); // Do not start a fourth cue just before returning.
        bool animate=SystemParameters.ClientAreaAnimation;
        if(_peekLine==null || _peekIndex!=line){
            var old=_peekLine;
            var first=Part<CompactLyric>("GuideLyricA");
            var second=Part<CompactLyric>("GuideLyricB");
            var next=old==first?second:first;
            next.Sweeps=true;
            ApplyCompactLyricFx(next);
            var (width,overflow)=LayoutCompactLine(next,GuideSample(_guideLineNumber+line),Brushes.White,_plan.Transition);
            _peekOverflow=Math.Max(0,overflow);
            CentreCompactLines(Part<Grid>("DemoTrack").Width,first,second);
            next.SetAccent(Part<Equalizer>("DemoTail").Fill.Color);
            next.Enter(old==null||!animate);
            old?.Leave(!animate);
            _peekLine=next;
            _peekIndex=line;
            if(_guideWidth!=width){
                _guideWidth=width;
                UpdateTargets();StartShapeLoop();
            }
        }
        var at=TimeSpan.FromSeconds(elapsed-line*seconds);
        var end=TimeSpan.FromSeconds(seconds);
        _peekLine.Progress=LyricTiming.FillProgress(at,TimeSpan.Zero,end);
        if(_peekOverflow>0)_peekLine.Offset.X=LyricTiming.ScrollOffset(_peekOverflow,LyricFadeEdge,at,TimeSpan.Zero,end);
        _peekLine.Part(null,dt,animate);
    }

    void Peek(bool enter)
    {
        if(_view!=View.Welcome || enter==_peeking)return;
        CancelPeekReturn();_peeking=enter;
        var zone=Part<Grid>("PreviewZone");
        zone.BeginAnimation(OpacityProperty,null);zone.Opacity=1;
        _peekStart=0;_peekLine=null;
        if(enter){
            var box=Part<Canvas>("GuideLyricBox");
            box.Height=LyricBox.Height;
            box.Margin=LyricBox.Margin;
            box.OpacityMask??=LyricBox.OpacityMask.Clone();
            Part<CompactLyric>("GuideLyricA").Leave(true);
            Part<CompactLyric>("GuideLyricB").Leave(true);
            // Safety bound for a minimized or suspended presentation with no render callbacks.
            ArmPeekReturn(_guideStep==5?LinePreviewSeconds+1:3);

        }
        var root=Part<Grid>("SetupContent");
        root.RowDefinitions[0].Height=new GridLength(enter?0:29);
        root.RowDefinitions[2].Height=new GridLength(enter?0:38);
        LayoutGuide();ShowDemo();
        if(enter){
            FitGuidePlayer(_width.Value,_height.Value);
            AdvancePeekLine(0);
        }else if(SystemParameters.ClientAreaAnimation){
            // Hold the initial alpha through the delay; a rapid second preview cancels this clock.
            var show=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            show.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,TimeSpan.Zero));
            show.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,TimeSpan.FromMilliseconds(105)));
            show.KeyFrames.Add(new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(290)));
            zone.BeginAnimation(OpacityProperty,show);
        }
        foreach(var name in new[]{"SetupHeader","GuideFooter","SetupControls"}){
            var block=Part<FrameworkElement>(name);
            block.BeginAnimation(OpacityProperty,null);
            if(!enter && SystemParameters.ClientAreaAnimation){
                var fade=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
                fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,TimeSpan.Zero));
                fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,TimeSpan.FromMilliseconds(155)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(320)));
                block.BeginAnimation(OpacityProperty,fade);
            }

        }

    }
    void DemoGesture(bool menu)
    {
        if(menu){_guidedRight=true;_guideMenu=!_guideMenu;_guideExpanded=false;}
        else{_guidedLeft=true;_guideExpanded=!_guideExpanded;_guideMenu=false;}
        ShowDemo();
        foreach(Button card in ((UniformGrid)Part<StackPanel>("SetupControls").Children[0]).Children)
        {
            bool right=(bool)card.Tag;
            bool active=right?_guideMenu:_guideExpanded;
            card.Background=new SolidColorBrush(Color.FromArgb(active?(byte)58:(byte)26,255,255,255));
            ((Icon)((Grid)card.Content).Children[1]).SetVisible(right?_guidedRight:_guidedLeft);
        }
    }
    void GuideTap(object sender,RoutedEventArgs e){e.Handled=true;if(_guideStep==LastGuideStep)DemoGesture(false);else Peek(!_peeking);}
    void GuideRight(object sender,MouseButtonEventArgs e){e.Handled=true;if(_guideStep==LastGuideStep)DemoGesture(true);}
    void GuideRightUp(object sender,MouseButtonEventArgs e)=>e.Handled=true;
    void GuideSearchFocus(object sender,MouseButtonEventArgs e)
    {
        if(!IsolatedVisualProbe && !_textEntryOpen)SetTextEntry(true,(TextBox)sender);
    }
    void GuideSearchBlur(object sender,KeyboardFocusChangedEventArgs e){if(_textEntryOpen)SetTextEntry(false);}

    double _guideLineTime;
    long _guideLineNumber;
    void BuildGuideLyrics(StackPanel host)
    {
        _guideLineTime=0;
        _guideLineNumber=1;
        Part<LyricPreview>("GuideLine").Change=_plan.Transition;
        var tiles=new UniformGrid{Rows=1,Height=64,Margin=new Thickness(0,6,0,0)};
        foreach(var mode in new[]{LyricChange.Smooth,LyricChange.Wave,LyricChange.Drum}){
            var name=Tr(mode switch{LyricChange.Smooth=>"smooth",LyricChange.Wave=>"wave",_=>"drum"});
            var tile=new RadioButton{Style=(Style)FindResource("PreviewTile"),Tag=name,
                Content=new LyricPreview{Change=mode},IsChecked=_plan.Transition==mode,Focusable=true};
            AutomationProperties.SetName(tile,name);
            tile.Click+=(_,args)=>{
                args.Handled=true;
                if(_peeking || _view!=View.Welcome || _guideStep!=5)return;
                _plan.Transition=mode;
                Part<LyricPreview>("GuideLine").Change=mode;
                _guideLineTime=0;_guideLineNumber++;
                Peek(true);
            };
            tiles.Children.Add(tile);
        }
        host.Children.Add(tiles);
    }

    void AdvanceGuideLyrics(double dt)
    {
        if(_view!=View.Welcome || _guideStep!=5 || _peeking)return;
        var rows=Part<StackPanel>("SetupControls").Children;
        if(rows.Count!=1 || rows[0] is not UniformGrid tiles)return;
        const double seconds=2.6;
        _guideLineTime+=dt;
        if(_guideLineTime>=seconds){_guideLineTime-=seconds;_guideLineNumber++;}
        bool animate=SystemParameters.ClientAreaAnimation;
        double progress=animate?Math.Clamp((_guideLineTime-.28)/(seconds-.43),0,1):.6;
        string text=GuideSample(_guideLineNumber);
        void Draw(LyricPreview preview)=>preview.Present(text,_guideLineNumber,progress,dt,animate);
        Draw(Part<LyricPreview>("GuideLine"));
        foreach(RadioButton tile in tiles.Children)Draw((LyricPreview)tile.Content);
    }

    void BuildWeatherChoice(StackPanel host)
    {
        var preview=new Grid{Height=63,Margin=new Thickness(0,0,0,6)};
        var plate=new Border{Background=new SolidColorBrush(Color.FromArgb(26,255,255,255)),CornerRadius=new CornerRadius(18)};
        preview.Children.Add(plate);
        var line=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center,FlowDirection=FlowDirection.LeftToRight};
        var time=new Digits{FontSize=IdleClock.FontSize,FontFamily=IdleClock.FontFamily,
            FontWeight=IdleClock.FontWeight,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center};
        var measure=new Digits{FontSize=time.FontSize,FontFamily=time.FontFamily,FontWeight=time.FontWeight};
        var report=IsolatedVisualProbe?null:MiniWeatherReport();
        var weather=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        weather.Children.Add(new Icon{Kind=report is {} current?GlyphOf(current.Sky,current.Night):Glyph.CloudSun,Fill=Brushes.White,Width=17,Height=17});
        weather.Children.Add(new TextBlock{Text=report is {} now?DescribeDegrees(now.Degrees):"21°",FontSize=13.5,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,Margin=new Thickness(5,0,0,0)});
        var combined=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        combined.Children.Add(time);
        var mini=PillShapes[View.Idle];
        var capsule=new Border{CornerRadius=new CornerRadius(mini.Radius),Height=mini.Height,Background=Brushes.Black,Child=combined};
        var bubble=new Border{CornerRadius=new CornerRadius(mini.Radius),Padding=new Thickness(ShelfBubblePadding,0,ShelfBubblePadding,0),MinWidth=ShelfBubbleWidth,Height=mini.Height,Background=Brushes.Black,Margin=new Thickness(BubbleGap,0,0,0)};
        line.LayoutTransform=new ScaleTransform(1.25,1.25);
        line.Children.Add(capsule);line.Children.Add(bubble);preview.Children.Add(line);
        AutomationProperties.SetName(preview,Tr("preview"));
        preview.ToolTip=Tr("preview");
        host.Children.Add(preview);
        void Change(bool separate,bool animate){
            _plan.SeparateWeather=separate;
            bubble.Child=null;combined.Children.Remove(weather);
            weather.Margin=new Thickness(separate?0:12,0,0,0);
            var now=DateTime.Now;
            time.SetText(FormatMiniClock(now,MiniComponent.Hours|MiniComponent.Minutes,_plan.Clock24),animate);
            if(separate)bubble.Child=weather;else combined.Children.Add(weather);
            bubble.SetVisible(separate);
            measure.SetText(time.Text,false);
            var available=new Size(double.PositiveInfinity,mini.Height);
            measure.Measure(available);weather.Measure(available);
            double width=MiniWidth(now,Math.Ceiling(measure.DesiredSize.Width+(separate?0:weather.DesiredSize.Width)));
            double previous=capsule.ActualWidth;
            capsule.Width=width;
            if(animate&&previous>0&&SystemParameters.ClientAreaAnimation)
                capsule.BeginAnimation(WidthProperty,new DoubleAnimation(previous,width,Motion.Ms(220)){FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
            if(animate&&SystemParameters.ClientAreaAnimation){
                var shift=new TranslateTransform();line.RenderTransform=shift;
                shift.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(separate?6:-6,0,Motion.Ms(220)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
                weather.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,Motion.Ms(190)){FillBehavior=FillBehavior.Stop});
            }
        }
        Change(_plan.SeparateWeather,false);
        _refreshGuideClock=()=>{
            if(time.Text!=FormatMiniClock(DateTime.Now,MiniComponent.Hours|MiniComponent.Minutes,_plan.Clock24))
                Change(_plan.SeparateWeather,true);
        };
        void AddRow(string key,Glyph icon,string[] choices,int selection,Action<int> change){
            var row=new Grid{Height=37,Margin=new Thickness(10,0,10,0)};
            row.Children.Add(new Icon{Kind=icon,Style=(Style)FindResource("RowIcon")});
            var title=Fit(Tr(key));title.HorizontalAlignment=HorizontalAlignment.Left;title.Margin=new Thickness(29,0,170,0);row.Children.Add(title);
            var options=Choices(key,choices,selection,change);
            options.Width=163;options.Height=26;options.HorizontalAlignment=HorizontalAlignment.Right;
            foreach(Button item in ((UniformGrid)options.Children[1]).Children)item.Height=26;
            row.Children.Add(options);host.Children.Add(row);
        }
        AddRow("format",Glyph.Clock,[Tr("hour12"),Tr("hour24")],_plan.Clock24?1:0,i=>{_plan.Clock24=i==1;Change(_plan.SeparateWeather,true);});
        AddRow("weather",Glyph.CloudSun,[Tr("inside"),Tr("separate")],_plan.SeparateWeather?1:0,i=>Change(i==1,true));
    }
    void BuildGestureCards(StackPanel host)
    {
        var menu=Part<UniformGrid>("DemoMenu");
        menu.Children.Clear();
        foreach(var (glyph,title) in new[]{(Glyph.Look,"appearance"),(Glyph.Clock,"clock"),(Glyph.Note,"media")}){
            var cell=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            cell.Children.Add(new Icon{Kind=glyph,Fill=Brushes.White,Width=18,Height=18,Margin=new Thickness(0,0,0,5)});
            var caption=Fit(Tr(title),11);
            ((TextBlock)caption.Child).Foreground=Brushes.White;
            cell.Children.Add(caption);
            menu.Children.Add(cell);
        }
        var cards=new UniformGrid{Rows=1,Height=81,Margin=new Thickness(0,4,0,0)};
        foreach(bool right in new[]{false,true}){
            string caption=Tr(right?"rightClick":"leftClick");
            var card=GuideButton(caption,()=>DemoGesture(right));
            card.Tag=right;card.Height=78;card.Background=new SolidColorBrush(Color.FromArgb(26,255,255,255));
            var grid=new Grid{Width=140,Height=72};
            var mouse=new Grid{Height=28,Width=20,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,5,0,0),FlowDirection=FlowDirection.LeftToRight};
            mouse.Children.Add(new Border{CornerRadius=new CornerRadius(10),BorderBrush=Brushes.White,BorderThickness=new Thickness(1.5)});
            mouse.Children.Add(new Border{Width=7,Height=10,Margin=new Thickness(2.5,2.5,2.5,0),Background=Brushes.White,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=right?HorizontalAlignment.Right:HorizontalAlignment.Left,CornerRadius=right?new CornerRadius(1,7,1,1):new CornerRadius(7,1,1,1)});
            grid.Children.Add(mouse);
            grid.Children.Add(new Icon{Kind=Glyph.Check,Fill=Brushes.LightGreen,Width=14,Height=14,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,7,10,0),Visibility=Visibility.Collapsed});
            var label=new TextBlock{Text=caption,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,Width=131,FontWeight=FontWeights.SemiBold,FontSize=12,Foreground=Brushes.White};
            grid.Children.Add(new Viewbox{Height=32,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(2,0,2,4),StretchDirection=StretchDirection.DownOnly,Child=label});
            card.Content=grid;cards.Children.Add(card);
        }
        host.Children.Add(cards);
    }
}
