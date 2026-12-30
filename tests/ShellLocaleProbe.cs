using DynamicIsland;
using Microsoft.Win32;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

internal static partial class HolidayProbe
{
    static int CheckShellLocales(MainWindow window, Action<string> panel, Func<string, FrameworkElement> page, Action<string> shot)
    {
        var refresh = typeof(MainWindow).GetMethod("ApplyShellLanguage", Private, null, Type.EmptyTypes, null)!;
        var currentView = typeof(MainWindow).GetField("_view", Private)!;
        static IEnumerable<FrameworkElement> Labels(FrameworkElement element)
        {
            if (ShellLocale.GetKey(element) != null) yield return element;
            foreach (var child in LogicalTreeHelper.GetChildren(element))
                if (child is FrameworkElement next)
                    foreach (var item in Labels(next)) yield return item;
        }
        void WaitFor(string route, string expected)
        {
            panel(route);
            Pump(650);
            window.UpdateLayout();
            Check(currentView.GetValue(window)?.ToString() == expected, "route " + expected);
        }
        static bool CorrectLabel(FrameworkElement element, WelcomeLanguages.Entry entry)
        {
            var key = ShellLocale.GetKey(element)!;
            if (!entry.Strings.ContainsKey(key) && !IslandLocale.ResourceKeys.Contains(key)) return false;
            var value = IslandLocale.Text(key, "", entry.Tag);
            if (element is Button header) return AutomationProperties.GetName(header) == value;
            if (element is not TextBlock label || label.Text != value ||
                label.FlowDirection != (entry.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight) ||
                label.Language.IetfLanguageTag != entry.Tag.ToLowerInvariant()) return false;
            for (var ancestor = label.Parent as FrameworkElement; ancestor != null; ancestor = ancestor.Parent as FrameworkElement)
                if (ancestor is Button row) return AutomationProperties.GetName(row) == value;
            return false;
        }
        Settings.SetLanguage("ja", false);
        WaitFor("Menu", "Menu");
        var menu = page("Menu");
        var menuLabels = Labels(menu).ToArray();
        Check(menuLabels.Length == 10 && menuLabels.All(label => CorrectLabel(label, WelcomeLanguages.Map["ja"])),
            "Japanese on first Menu open");
        WaitFor("Settings", "Settings");
        var settings = page("Settings");
        var settingsLabels = Labels(settings).ToArray();
        Check(settingsLabels.Length == 11 && settingsLabels.All(label => CorrectLabel(label, WelcomeLanguages.Map["ja"])),
            "Japanese on first Settings open");
        var all = menuLabels.Concat(settingsLabels).ToArray();
        foreach (var language in WelcomeLanguages.All)
        {
            Settings.SetLanguage(language.Tag, false);
            Check(Settings.UiLanguage == language.Tag, "save " + language.Tag);
            refresh.Invoke(window, null);
            Check(all.All(label => CorrectLabel(label, language)), "cached menu and settings translation, automation, and bidi " + language.Tag);
        }
        foreach (var tag in new[] {"en", "ru", "de", "ar", "ja", "pt-BR", "ta"})
        {
            Settings.SetLanguage(tag, false);
            refresh.Invoke(window, null);
            WaitFor("Menu", "Menu");
            var rtl=WelcomeLanguages.Map[tag].Rtl;
            Check(ReferenceEquals(menu, page("Menu")) && menu.FlowDirection == FlowDirection.LeftToRight,
                "same Menu instance, row layout not mirrored " + tag);
            Check(((TextBlock)menu.FindName("MenuDiscord")).FlowDirection ==
                (rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight), "live Discord badge bidi " + tag);
            if(tag is "en" or "ar" or "de") shot("shell-menu-"+tag);
            WaitFor("Settings", "Settings");
            Check(ReferenceEquals(settings, page("Settings")) && settings.FlowDirection == FlowDirection.LeftToRight,
                "same Settings instance, row layout not mirrored " + tag);
            Check(settingsLabels.OfType<TextBlock>().Where(l=>l.IsVisible).All(l=>l.ActualWidth>0 &&
                l.ActualHeight<28 && l.TransformToAncestor(settings).TransformBounds(new Rect(l.RenderSize)).Left>20),
                "visible settings labels remain beside row icons " + tag);
            if(tag is "en" or "ar" or "de") shot("shell-settings-"+tag);
        }
        WaitFor("Menu", "Menu");
        Settings.SetLanguage("he", false);
        refresh.Invoke(window, null);
        Check(all.All(label => CorrectLabel(label, WelcomeLanguages.Map["he"])), "refresh also while Menu is active");
        Settings.SetLanguage("ru", false);
        refresh.Invoke(window, null);
        WaitFor("Look", "Look");
        var look = page("Look");
        var holiday = (Button)look.FindName("HolidayRow");
        var status = (TextBlock)look.FindName("HolidayStatus");
        RevealRow(window, look, holiday, "ScrollLook");
        Check(!Settings.Holiday.Enabled && status.Text == "Выкл" &&
            AutomationProperties.GetItemStatus(holiday) == "Выкл" && status.ActualWidth > 13,
            "visible New Year row shows disabled state in Russian");
        shot("look-new-year-off-ru");
        Click(holiday);
        Pump(650);
        var holidayPage = page("Holiday");
        var enabled = (Button)holidayPage.FindName("HolidayEnabled");
        Click(enabled);
        Check(Settings.Holiday.Enabled && status.Text == "Вкл", "cached Look value reacts to genuine master switch");
        Click((Button)holidayPage.FindName("HolidayBack"));
        Pump(650);
        window.UpdateLayout();
        RevealRow(window, look, holiday, "ScrollLook");
        Check(status.Text == "Вкл" && AutomationProperties.GetItemStatus(holiday) == "Вкл" &&
            currentView.GetValue(window)?.ToString() == "Look", "returned Look opens with persisted on state");
        shot("look-new-year-on-ru");
        foreach (var language in WelcomeLanguages.All)
        {
            Settings.SetLanguage(language.Tag, false);
            refresh.Invoke(window, null);
            Check(status.Text == language.Strings["shell.on"] &&
                AutomationProperties.GetItemStatus(holiday) == status.Text &&
                status.FlowDirection == (language.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight),
                "visible New Year status localized " + language.Tag);
        }
        Settings.SetLanguage("ar", false);
        refresh.Invoke(window, null);
        window.UpdateLayout();
        shot("look-new-year-on-ar");
        Settings.SetLanguage("en", false); refresh.Invoke(window, null); window.UpdateLayout(); shot("look-new-year-on-en");
        Settings.SetLanguage("ar", false); refresh.Invoke(window, null);
        Click(holiday);
        Pump(650);
        Click(enabled);
        Check(!Settings.Holiday.Enabled && status.Text == WelcomeLanguages.Map["ar"].Strings["shell.off"],
            "disabling again immediately updates Arabic status");

        return 0;
    }
}
