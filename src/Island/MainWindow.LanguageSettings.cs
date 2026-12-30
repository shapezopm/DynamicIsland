using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DynamicIsland;

public partial class MainWindow
{
    // Do not touch the registry when the settings row is realized, hovered, or filtered.
    FrameworkElement? _localePage;
    WelcomeLanguages.Entry[] _localeMatches = [];
    bool _localeSync;
    T LocalePart<T>(string name) where T:FrameworkElement => (T)_localePage!.FindName(name);
    static WelcomeLanguages.Entry ActiveLocale => WelcomeLanguages.Map[Settings.UiLanguage];

    void LanguageSettings_Click(object sender,RoutedEventArgs e) => ShowPanel(Panel.LanguageSettings);
    void LanguageSettingsBack_Click(object sender,RoutedEventArgs e) => ShowPanel(Panel.Settings);
    void WireLanguageSettings(FrameworkElement page)
    {
        _localePage=page;
        ((RowList)page.FindName("LanguageHeaderRows")).TrackRowSideEdges();
        var wheel=LocalePart<ClockWheel>("SettingsLanguageWheel");
        wheel.LabelAccepted+=(_,_)=>CommitLanguageChoice();
    }
    void RefreshLanguageRow()
    {
        if(!_views.TryGetValue(View.Settings,out var host))return;
        var locale=ActiveLocale;
        var title=(TextBlock)host.FindName("SettingsLanguageTitle");
        var value=(TextBlock)host.FindName("SettingsLanguageValue");
        title.Text=locale.Strings["settings.language"];
        value.Text=locale.Name;
        value.FlowDirection=locale.Rtl?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        var row=(Button)host.FindName("SettingsLanguageRow");
        AutomationProperties.SetName(row,title.Text+": "+locale.Name);
        row.ToolTip=title.Text+" · "+locale.Name;
    }
    void EnterLanguageSettings()
    {
        var search=LocalePart<TextBox>("SettingsLanguageSearch");
        _localeSync=true;
        try{search.Clear();}finally{_localeSync=false;}
        UpdateLanguageFilter();
        UpdateLanguageCopy();
    }
    static string LanguageSearchFold(string text)
    {
        // FormD removes accent differences, not script or dialect. Keep RTL and Indic text intact.
        var decomposed=text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var b=new StringBuilder(decomposed.Length);
        bool latin=false;
        foreach(char c in decomposed){
            var cat=CharUnicodeInfo.GetUnicodeCategory(c);
            if(cat==UnicodeCategory.NonSpacingMark && latin)continue;
            if(cat!=UnicodeCategory.NonSpacingMark)latin=c is >= 'a' and <= 'z';
            b.Append(c=='_'?'-':c);
        }
        return b.ToString().Normalize(NormalizationForm.FormC);
    }
    static readonly Lazy<(WelcomeLanguages.Entry Entry,string Index)[]> LanguageSearchIndex = new(() =>
        WelcomeLanguages.All.Select(e=>(e,LanguageSearchFold(e.Tag+" "+e.Name+" "+e.Search))).ToArray());
    internal static WelcomeLanguages.Entry[] FilterSettingsLanguages(string query)
    {
        string folded=LanguageSearchFold(query.Trim());
        if(folded.Length==0)return WelcomeLanguages.All;
        var tokens=folded.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        return LanguageSearchIndex.Value.Where(p=>tokens.All(t=>p.Index.Contains(t,StringComparison.Ordinal)))
            .OrderByDescending(p=>p.Entry.Tag.Equals(folded,StringComparison.OrdinalIgnoreCase))
            .Select(p=>p.Entry).ToArray();
    }
    void LanguageSettingsQueryChanged(object sender,TextChangedEventArgs e)
    {
        if(!_localeSync && _view==View.LanguageSettings && _localePage!=null)UpdateLanguageFilter();
    }
    void UpdateLanguageFilter()
    {
        var search=LocalePart<TextBox>("SettingsLanguageSearch");
        var wheel=LocalePart<ClockWheel>("SettingsLanguageWheel");
        _localeMatches=FilterSettingsLanguages(search.Text);
        _localeSync=true;
        try{
            wheel.SetVisible(_localeMatches.Length>0);
            LocalePart<TextBlock>("SettingsLanguageEmpty").SetVisible(_localeMatches.Length==0);
            LocalePart<TextBlock>("SettingsLanguageHint").SetVisible(search.Text.Length==0);
            if(_localeMatches.Length>0){
                wheel.Labels=string.Join('|',_localeMatches.Select(e=>e.Name));
                wheel.ShowValue(Math.Max(0,Array.FindIndex(_localeMatches,e=>e.Tag==Settings.UiLanguage)),false);
            }
        }finally{_localeSync=false;}
        UpdateLanguageCheck();
    }
    void UpdateLanguageCheck()
    {
        var wheel=LocalePart<ClockWheel>("SettingsLanguageWheel");
        LocalePart<Icon>("SettingsLanguageCheck").SetVisible(_localeMatches.Length>0 &&
            _localeMatches[wheel.Value].Tag==Settings.UiLanguage);
    }
    void UpdateLanguageCopy()
    {
        var locale=ActiveLocale; var strings=locale.Strings;
        _localePage!.FlowDirection=locale.Rtl?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        var back=LocalePart<Button>("SettingsLanguageBack");
        back.Content=ShellCase(strings["settings.language"],locale,upper:true);
        AutomationProperties.SetName(back,strings["welcome.back"]+" · "+strings["settings.language"]);
        string prompt=strings["welcome.search"];
        var search=LocalePart<TextBox>("SettingsLanguageSearch");
        search.ToolTip=prompt;AutomationProperties.SetName(search,prompt);
        LocalePart<TextBlock>("SettingsLanguageHint").Text=prompt;
        LocalePart<TextBlock>("SettingsLanguageEmpty").Text=strings["welcome.noResults"];
        AutomationProperties.SetName(LocalePart<ClockWheel>("SettingsLanguageWheel"),strings["settings.language"]);
        UpdateLanguageCheck();
    }
    // A scroll/drag is browsing, not accepting. Never change the shell language
    // (especially its reading direction) or write settings during rapid scrolling.
    void LanguageSettingsWheelChanged(object? sender,EventArgs e)
    {
        if(!_localeSync && _view==View.LanguageSettings && _localePage!=null)UpdateLanguageCheck();
    }
    void CommitLanguageChoice()
    {
        if(_localeSync || _view!=View.LanguageSettings || _localePage==null || _localeMatches.Length==0)return;
        var choice=_localeMatches[LocalePart<ClockWheel>("SettingsLanguageWheel").Value];
        if(Settings.FollowWindows || Settings.UiLanguage!=choice.Tag){
            Settings.SetLanguage(choice.Tag,false);
            ApplyShellLanguage();
            RefreshLanguageRow();
        }
        UpdateLanguageCopy();
    }
    bool _localeWheelKeyboard;
    void LanguageSettingsSearchFocus(object sender,MouseButtonEventArgs e)
    {
        _localeWheelKeyboard=false;
        GuideSearchFocus(sender,e);
    }
    void LanguageSettingsWheelFocus(object sender, MouseButtonEventArgs e)
    {
        if(IsolatedVisualProbe || _localeWheelKeyboard)return;
        // WS_EX_NOACTIVATE stays enabled for ordinary navigation/hover; accept keys only after explicit interaction.
        if(_textEntryOpen) SetTextEntry(false);
        _localeWheelKeyboard=true;
        Native.AllowKeyboardInput(_hwnd,true);
        Focusable=true;
        Activate();
        ((ClockWheel)sender).Focus();
    }
    void ReleaseLanguageWheelKeyboard()
    {
        if(!_localeWheelKeyboard)return;
        _localeWheelKeyboard=false;
        if(_textEntryOpen)return;
        Native.AllowKeyboardInput(_hwnd,false);
        Focusable=false;
        Keyboard.ClearFocus();
    }
    void LanguageSettingsKeyDown(object sender,KeyEventArgs e)
    {
        if(_localePage==null || _view!=View.LanguageSettings)return;
        var search=LocalePart<TextBox>("SettingsLanguageSearch");
        var wheel=LocalePart<ClockWheel>("SettingsLanguageWheel");
        if(e.Key==Key.F && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){
            _localeWheelKeyboard=false;
            if(!IsolatedVisualProbe && !_textEntryOpen)SetTextEntry(true,search);
            search.Focus();e.Handled=true;return;
        }
        if(e.Key==Key.Enter && (search.IsKeyboardFocused || wheel.IsKeyboardFocused || e.OriginalSource==search || e.OriginalSource==wheel)){
            CommitLanguageChoice();e.Handled=true;return;
        }
        if(search.IsKeyboardFocused && _localeMatches.Length>0 && e.Key is Key.Up or Key.Down){
            wheel.Step(e.Key==Key.Up?-1:1);e.Handled=true;
        }
    }
}