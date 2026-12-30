using System.Windows;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Controls;

namespace DynamicIsland;

public partial class MainWindow
{
    static readonly string[] HolidayScopeKeys = ["Scope","Main","WeatherIsland","Discord","Clock","Obs"];
    static readonly string[] HolidaySets = ["Trim","Glow","Flake","Weather"];
    static readonly string[] HolidayNames = ["Enabled","Tinsel","Lights","Snow","Weather","Intensity","Speed","Wind","Fireworks"];
    string? _holidayOpen;
    FrameworkElement _holidayPage = null!;
    string[] _holidayWords = [];
    static string[] HolidayWords()
    {
        if (!WelcomeLanguages.Map.TryGetValue(Settings.UiLanguage, out var locale)) locale = WelcomeLanguages.Map["en"];
        return locale.Strings["holiday"].Split('|');
    }

    T HolidayPart<T>(string name) where T:DependencyObject => (T)_holidayPage.FindName("Holiday"+name);
    void HolidayLink_Loaded(object sender, RoutedEventArgs e)
    {
        var button=(Button)sender;
        // The Look view is cached and its Loaded event need not recur after changing locale.
        button.IsVisibleChanged-=HolidayLink_VisibleChanged;
        button.IsVisibleChanged+=HolidayLink_VisibleChanged;
        UpdateHolidayLink(button);
    }
    void HolidayLink_VisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Button button && button.IsVisible) UpdateHolidayLink(button);
    }
    static void UpdateHolidayLink(Button button)
    {
        var grid=(Grid)button.Content;
        var label=(TextBlock)grid.Children[1];
        var status = (TextBlock)((StackPanel)grid.Children[2]).Children[0];
        var language = ShellLanguage;
        SetShellLabel(label, HolidayWords()[0], language);
        SetShellLabel(status, ShellText(language, Settings.Holiday.Enabled ? "shell.on" : "shell.off"), language);
        AutomationProperties.SetName(button, label.Text);
        AutomationProperties.SetItemStatus(button, status.Text);
    }
    readonly Spring _holidayScroll=new(0,260,30);
    double _appliedHolidayScroll=double.NaN;
    RowList HolidayRows=null!,HolidayScopeRows=null!;
    TranslateTransform HolidayMove=null!;
    GradientStop HolidayEdgeTop=null!,HolidayEdgeBottom=null!;
    double HolidayOverflow=>SettingsOverflow(HolidayRows,_holidayPage.Height);

    void HolidayRow_Click(object sender,RoutedEventArgs e)
    {
        _holidayScroll.Snap(0);
        _appliedHolidayScroll=double.NaN;
        ShowPanel(Panel.Holiday);
    }

    void ScrollHoliday(int notches)=>ScrollSettingsRows(_holidayScroll,HolidayOverflow,notches);

    void HolidayRows_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var open=_holidayOpen==null?null:HolidayPart<Border>(_holidayOpen+"Tiles");
        SettingsRowsChanged(HolidayRows,_holidayPage.Height,open,_holidayScroll,ref _appliedHolidayScroll);
    }

    void ApplyHolidayScroll()
    {
        if(_holidayPage is not { IsVisible:true } || _appliedHolidayScroll==_holidayScroll.Value)return;
        _appliedHolidayScroll=_holidayScroll.Value;
        ApplySettingsRows(View.Holiday,HolidayRows,_holidayPage.Height,_appliedHolidayScroll,
            HolidayMove,HolidayEdgeTop,HolidayEdgeBottom);
        if(_view==View.Holiday && HolidayScopeRows.IsMouseOver)HolidayScopeRows.FollowPointer();
        HolidayScrolled();
    }

    void HolidayBack_Click(object sender,RoutedEventArgs e) => ShowPanel(Panel.Look);

    void InitHoliday(FrameworkElement page)
    {
        _holidayPage=page;
        HolidayRows=HolidayPart<RowList>("Rows");
        HolidayScopeRows=HolidayPart<RowList>("ScopeRows");
        HolidayMove=HolidayPart<TranslateTransform>("Move");
        HolidayEdgeTop=HolidayPart<GradientStop>("EdgeTop");
        HolidayEdgeBottom=HolidayPart<GradientStop>("EdgeBottom");
        _holidayOpen=null;
        page.IsVisibleChanged+=(_,_)=>{if(page.IsVisible) SyncHoliday(false);};
        SyncHoliday(false);
    }

    void SyncHoliday(bool animate)
    {
        if(!animate)
        {
            _holidayWords=HolidayWords();
            if(!WelcomeLanguages.Map.TryGetValue(Settings.UiLanguage,out var language))language=WelcomeLanguages.Map["en"];
            var scope=language.Strings["holiday.scope"].Split('|');
            var flow=language.Rtl?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
            for(int i=0;i<HolidayScopeKeys.Length;i++){
                var text=HolidayPart<TextBlock>(HolidayScopeKeys[i]+"Label");
                text.Text=scope[i];
                text.FlowDirection=flow;
                // Keep the row anchored beside its icon; only glyph ordering follows locale.
                text.TextAlignment=language.Rtl?TextAlignment.Right:TextAlignment.Left;
            }
            AutomationProperties.SetName(HolidayPart<Button>("Scope"),scope[0]);
            HolidayPart<Button>("Back").Content=_holidayWords[0].ToUpperInvariant();
            for(int i=0;i<HolidayNames.Length;i++){
                var text=HolidayPart<TextBlock>(HolidayNames[i]+"Label");
                text.Text=_holidayWords[i+1];
                text.FlowDirection=flow;
                // Keep the row anchored beside its icon; only glyph ordering follows locale.
                text.TextAlignment=language.Rtl?TextAlignment.Right:TextAlignment.Left;
            }
            foreach(string key in HolidaySets)HolidayPart<TextBlock>(key+"Value").FlowDirection=flow;
            AutomationProperties.SetName(HolidayPart<Button>("IntensityRow"),_holidayWords[6]);
            AutomationProperties.SetName(HolidayPart<Button>("SpeedRow"),_holidayWords[7]);
        }
        var o=Settings.Holiday;
        if(!animate)
        {
            void Switch(string name,bool value)
            {
                HolidayPart<Toggle>(name+"Switch").Set(value,false);
                AutomationProperties.SetName(HolidayPart<Button>(name),HolidayPart<TextBlock>(name+"Label").Text);
            }
            Switch("Enabled",o.Enabled);
            Switch("Main",o.Main);
            Switch("WeatherIsland",o.WeatherIsland);
            Switch("Discord",o.Discord);
            Switch("Clock",o.Clock);
            Switch("Obs",o.Obs);
            Switch("Wind",o.Wind);
            Switch("Fireworks",o.Fireworks);
            SyncHolidayScopeCount(false);
        }
        ReadOnlySpan<int> values=[o.Tinsel?o.Trim:-1,o.Lights?o.Glow:-1,o.Snow?o.Flake:-1,o.Weather];
        string off=WelcomeLanguages.Map.TryGetValue(Settings.UiLanguage,out var locale) &&
            locale.Strings.TryGetValue("welcome.off",out var label)?label.TrimEnd('.'):"Off";
        for(int i=0;i<4;i++)
        {
            string key=HolidaySets[i];
            if(i!=3)HolidayPart<TextBlock>(key+"Value").Text=values[i]<0?off:_holidayWords[10+i*3+values[i]];
            if(!animate)AutomationProperties.SetName(HolidayPart<Button>(key),_holidayWords[i+2]);
            for(int j=0;j<(i==3?4:3);j++)
            {
                var radio=HolidayPart<RadioButton>(key+j);
                if(!animate){
                    radio.Tag=_holidayWords[10+i*3+j];
                    radio.FlowDirection=locale?.Rtl==true?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
                    AutomationProperties.SetName(radio,(string)radio.Tag);
                }
                radio.IsChecked=j==values[i];
            }
        }
        bool motion=animate && SystemParameters.ClientAreaAnimation;
        var intensity=HolidayPart<Scrubber>("Intensity");
        var speed=HolidayPart<Scrubber>("Speed");
        if(!motion || intensity.Value!=o.Intensity)intensity.Set(o.Intensity,motion);
        if(!motion || speed.Value!=o.Speed)speed.Set(o.Speed,motion);
        SyncHolidayNumbers(motion);
    }

    void SyncHolidayNumbers(bool motion)
    {
        var o=Settings.Holiday;
        HolidayPart<Digits>("IntensityText").SetText(o.Intensity+"%",motion);
        HolidayPart<Digits>("SpeedText").SetText(o.Speed+"%",motion);
        HolidayPart<TextBlock>("WeatherValue").Text=_holidayWords[19+o.Weather];
    }

    void HolidayExpand_Click(object sender,RoutedEventArgs e)
    {
        var name=(string)((Button)sender).Tag;
        ToggleHolidayTiles(name);
    }

    void ToggleHolidayTiles(string name)
    {
        _holidayOpen=_holidayOpen==name?null:name;
        _appliedHolidayScroll=double.NaN;
        SlideRowTiles(HolidayPart<Border>("ScopeTiles"),HolidayPart<Icon>("ScopeArrow"),()=>_holidayOpen=="Scope");
        foreach(string key in HolidaySets)
            SlideRowTiles(HolidayPart<Border>(key+"Tiles"),HolidayPart<Icon>(key+"Arrow"),()=>_holidayOpen==key);
    }

    void SyncHolidayScopeCount(bool animate)
    {
        var o=Settings.Holiday;
        int selected=(o.Main?1:0)+(o.WeatherIsland?1:0)+(o.Discord?1:0)+(o.Clock?1:0)+(o.Obs?1:0);
        HolidayPart<Digits>("ScopeValue").SetText($"{selected} / 5",animate && SystemParameters.ClientAreaAnimation);
    }

    void HolidayToggle_Click(object sender,RoutedEventArgs e)
    {
        var o=Settings.Holiday;
        var name=(string)((Button)sender).Tag;
        bool value;
        switch(name)
        {
            case "Enabled":value=o.Enabled=!o.Enabled;break;
            case "Main":value=o.Main=!o.Main;break;
            case "WeatherIsland":value=o.WeatherIsland=!o.WeatherIsland;break;
            case "Discord":value=o.Discord=!o.Discord;break;
            case "Clock":value=o.Clock=!o.Clock;break;
            case "Obs":value=o.Obs=!o.Obs;break;
            case "Wind":value=o.Wind=!o.Wind;break;
            case "Fireworks":value=o.Fireworks=!o.Fireworks;break;
            default:return;
        }
        o.Save();
        HolidayPart<Toggle>(name+"Switch").Set(value,true);
        if(name=="Enabled") RefreshHolidayLink();
        if(Array.IndexOf(HolidayScopeKeys,name)>0)SyncHolidayScopeCount(true);
        RefreshHoliday();
    }

    void HolidayChoice_Click(object sender,RoutedEventArgs e)
    {
        string name=((RadioButton)sender).Name;
        int option=name[^1]-'0';
        var o=Settings.Holiday;
        switch(name[7..^1])
        {
            case "Trim": o.Tinsel=!o.Tinsel || o.Trim!=option; o.Trim=option; break;
            case "Glow": o.Lights=!o.Lights || o.Glow!=option; o.Glow=option; break;
            case "Flake": o.Snow=!o.Snow || o.Flake!=option; o.Flake=option; break;
            case "Weather":
                if(o.Weather==option){o.Weather=4;break;}
                o.Weather=option;
                (o.Intensity,o.Speed)=option switch {0=>(20,22),1=>(45,40),2=>(75,62),_=>(95,88)};
                break;
        }
        o.Save(); SyncHoliday(true); RefreshHoliday();
    }

    void HolidaySlider_Wheel(object sender,MouseWheelEventArgs e)
    {
        if(sender is not Button { Tag:string key } || e.Delta==0 || Native.IsCtrlDown)return;
        e.Handled=true;
        int ticks=Math.Sign(e.Delta)*Math.Max(1,(int)(Math.Abs((long)e.Delta)/WheelDelta));
        NudgeHolidaySlider(HolidayPart<Scrubber>(key),ticks);
    }

    void HolidaySlider_KeyDown(object sender,KeyEventArgs e)
    {
        if(sender is not Button { Tag:string key } || Keyboard.Modifiers!=ModifierKeys.None)return;
        var bar=HolidayPart<Scrubber>(key);
        switch(e.Key)
        {
            case Key.Left: case Key.Down: NudgeHolidaySlider(bar,-1);break;
            case Key.Right: case Key.Up: NudgeHolidaySlider(bar,1);break;
            case Key.Home: SetHolidaySlider(bar,bar.Minimum);break;
            case Key.End: SetHolidaySlider(bar,bar.Maximum);break;
            default:return;
        }
        e.Handled=true;
    }

    void NudgeHolidaySlider(Scrubber bar,int ticks)
    {
        // Old profiles and weather presets may lie between ticks. Preserve them
        // until this control is operated, then move to the next tick in the
        // requested direction (52 -> 55/50) without an opposite-direction jump.
        double position=(bar.Value-bar.Minimum)/bar.Step;
        double start=ticks>0?Math.Floor(position):Math.Ceiling(position);
        SetHolidaySlider(bar,bar.Minimum+(start+ticks)*bar.Step);
    }

    void SetHolidaySlider(Scrubber bar,double value)
    {
        value=Math.Clamp(value,bar.Minimum,bar.Maximum);
        if(value==bar.Value)return;
        bar.Set(value,SystemParameters.ClientAreaAnimation);
        HolidaySlider_Changed(bar,EventArgs.Empty);
    }

    void HolidaySlider_Changed(object? sender,EventArgs e)
    {
        if(sender is not Scrubber bar || _holidayWords.Length==0)return;
        var o=Settings.Holiday;
        if(bar.Name=="HolidaySpeed")o.Speed=(int)bar.Value;
        else o.Intensity=(int)bar.Value;
        if(o.Weather!=4)HolidayPart<RadioButton>("Weather"+o.Weather).IsChecked=false;
        o.Weather=4;
        o.Save();SyncHolidayNumbers(SystemParameters.ClientAreaAnimation);SyncHoliday();
    }
}

