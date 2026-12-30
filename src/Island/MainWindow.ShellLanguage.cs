using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;

namespace DynamicIsland;

public partial class MainWindow
{
    static WelcomeLanguages.Entry ShellLanguage =>
        WelcomeLanguages.Map.TryGetValue(Settings.UiLanguage, out var language) ? language : WelcomeLanguages.Map["en"];

    static string ShellText(WelcomeLanguages.Entry language, string key) =>
        IslandLocale.Text(key, WelcomeLanguages.Map["ru"].Strings.GetValueOrDefault(key, ""), language.Tag);

    static string ShellCase(string value, WelcomeLanguages.Entry language, bool upper)
    {
        CultureInfo culture;
        try { culture = CultureInfo.GetCultureInfo(language.Tag); }
        catch (CultureNotFoundException) { culture = CultureInfo.InvariantCulture; }
        return upper ? value.ToUpper(culture) : value.ToLower(culture);
    }

    static void SetShellLabel(TextBlock text, string value, WelcomeLanguages.Entry language)
    {
        text.Language = XmlLanguage.GetLanguage(language.Tag);
        text.FlowDirection = language.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        text.Text = value;
    }

    void ApplyShellLanguage()
    {
        foreach (var (key,page) in _views.ToArray()) ApplyShellLanguage(page,key);
        ShellLocale.RefreshRegistered(ShellLanguage);
        RefreshMediaLocale();
        RefreshTimeWeatherLocale();
        RefreshSystemLocale();
        RefreshSettingsLocale();
        // Holiday renders all text from its catalog on next visibility; update already visible
        // controls as well, without touching saved theme or animation preferences.
        if (_views.ContainsKey(View.Holiday)) SyncHoliday(false);
        RefreshHolidayLink();
    }

    partial void RefreshMediaLocale();
    partial void RefreshTimeWeatherLocale();
    partial void RefreshSystemLocale();
    partial void RefreshSettingsLocale();

    void RefreshHolidayLink()
    {
        if (_views.TryGetValue(View.Look, out var look) && look.FindName("HolidayRow") is Button row)
            UpdateHolidayLink(row);
    }

    // Loading or switching is event-driven. Cached pages never walk their tree a second
    // time for the same language. Individually added controls opt in via ShellLocale.Loaded.
    sealed class AppliedPageLocale { internal string? Tag; }
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<FrameworkElement,AppliedPageLocale> _pageLocales=new();
    void ApplyShellLanguage(FrameworkElement page, View key)
    {
        var language = ShellLanguage;
        var stamp=_pageLocales.GetValue(page,static _=>new AppliedPageLocale());
        if(stamp.Tag!=language.Tag){
            stamp.Tag=language.Tag;
            LocalizeShellChildren(page,null,language);
        }
        if (key == View.Menu)
        {
            SyncMenuDiscordLocale();
            var stage = _updater.State;
            UpdateMenuBadgeLocale(UpdateLoading || stage == Updater.Stage.Available ||
                stage == Updater.Stage.Checking && _updater.LatestVersion > Updater.CurrentVersion);
        }
    }

    static void LocalizeShellChildren(FrameworkElement element, Button? row, WelcomeLanguages.Entry language)
    {
        if (element is Button button) row=button;
        ShellLocale.Apply(element,row,language);
        if(element is TextBlock block && block.ReadLocalValue(TextBlock.TextProperty)==DependencyProperty.UnsetValue)
            ShellLocale.ApplyInlines(block.Inlines,language);
        foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<FrameworkElement>().ToArray())
            if (child is FrameworkElement next) LocalizeShellChildren(next, row, language);
    }

    void SyncMenuDiscordLocale()
    {
        if (!LoadedPage(View.Menu)) return;
        var language = ShellLanguage;
        var value = !DiscordActive ? ShellCase(ShellText(language, "welcome.off").TrimEnd('.'), language, upper: false)
            : ShellText(language, _discord.InCall ? "menu.discordCall" :
                _discord.Linked ? "menu.discordConnected" : "menu.discordWaiting");
        SetShellLabel(MenuDiscord, value, language);
        MenuDiscord.TextTrimming = TextTrimming.CharacterEllipsis;
        MenuDiscord.MaxWidth = 142;
    }

    void UpdateMenuBadgeLocale(bool found)
    {
        var language = ShellLanguage;
        var value = ShellText(language, found ? "settings.update" : "menu.greetingBadge");
        SetShellLabel(SettingsUpdateText, ShellCase(value, language, upper: false), language);
        SettingsUpdateText.TextTrimming = TextTrimming.CharacterEllipsis;
        SettingsUpdateText.MaxWidth = 102;
    }

    static void ApplySeasonGiftLocale(Button row, TextBlock label)
    {
        ShellLocale.SetKey(label, Settings.SeasonAvailable ? "settings.greeting" : "settings.replayGreeting");
        LocalizeShellChildren(label, row, ShellLanguage);
    }

    void ApplySeasonSkipLocale(FrameworkElement page)
    {
        var language = ShellLanguage;
        var label = WelcomePart<TextBlock>(page, "SeasonSkipText");
        SetShellLabel(label, ShellText(language, "season.skip"), language);
        if (label.Parent is FrameworkElement parent)
            AutomationProperties.SetName(parent, label.Text);
    }
}
