using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland;

public partial class MainWindow
{
    static string SettingTileLabel(FrameworkElement tile)
    {
        var fallback = tile.Tag as string ?? "";
        var key = ShellLocale.GetCaptionKey(tile) ?? ShellLocale.GetAutomationKey(tile) ?? ShellLocale.GetToolTipKey(tile);
        return key is null ? fallback : IslandLocale.T(key, fallback);
    }

    static void SetSettingsValue(TextBlock label, string value, double maxWidth = 142)
    {
        SetShellLabel(label, value, ShellLanguage);
        label.MaxWidth = maxWidth;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.ToolTip = value;
    }

    string DisplayCaption(int index) => IslandLocale.T("welcome.screen", "Экран {number}")
        .Replace("{number}", DisplayNumber(index).ToString(IslandLocale.Culture()), StringComparison.Ordinal);

    static string DisplayResolution(DisplayInfo display)
    {
        string resolution = $"{display.Bounds.Width} × {display.Bounds.Height}";
        // The size is a left-to-right pair even when the display label uses an RTL script.
        return ShellLanguage.Rtl ? $"\u200E{display.Bounds.Width}\u200E × \u200E{display.Bounds.Height}\u200E" : resolution;
    }

    static string MainIslandLabel() =>
        IslandLocale.T("holiday.scope", "На островках|Основной остров").Split('|')[1];

    static string RoleLabel(Role role, string fallback) => role switch
    {
        Role.Main => IslandLocale.T("settings.island", "Остров"),
        Role.Weather => IslandLocale.T("welcome.weather", "Погода"),
        Role.Notices => IslandLocale.T("welcome.alerts", "Уведомления"),
        Role.Clock => IslandLocale.T("welcome.clock", "Часы"),
        Role.Timer => IslandLocale.T("xaml.timer", "Таймер"),
        Role.Record => IslandLocale.T("menu.record", "Запись OBS"),
        _ => fallback,
    };

    static string ScreenMoveTip(Role role, string fallback) => RoleLabel(role, fallback) + " · " +
        IslandLocale.T("settings.shiftDrag", "Shift + ЛКМ для переноса");

    partial void RefreshSettingsLocale()
    {
        RefreshLookPage();
        if (LoadedPage(View.Flex)) RefreshFlex();
        if (LoadedPage(View.Flex) && (uint)_layoutIndex < (uint)_displays.Length)
            EditLayout(_layoutIndex);
        if (LoadedPage(View.Idle)) UpdateMiniIsland(DateTime.Now, MiniWeatherReport());
        foreach (var key in new[] { View.Season, View.SeasonCard })
            if (_views.TryGetValue(key, out var season) && season.FindName("Envelope") is SeasonEnvelope envelope)
                envelope.RefreshLocale();
        foreach (var satellite in _screens)
        {
            var role = Roles.First(r => r.Kind == satellite.Kind);
            satellite.Window.Title = "Dynamic Island · " + RoleLabel(role.Kind, role.Name);
            if (satellite.Window.Content is FrameworkElement body)
                body.ToolTip = ScreenMoveTip(role.Kind, role.Name);
            SetShellLabel(satellite.Text, satellite.Text.Text, ShellLanguage);
        }
    }
}
