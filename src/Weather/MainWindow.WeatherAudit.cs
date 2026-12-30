using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland;

public partial class MainWindow
{
    internal static (string Label, Color Color) WeatherAirQuality(int value) => value switch
    {
        <= 20 => (IslandLocale.T("weather.good", "Хороший"), Color.FromRgb(96, 211, 148)),
        <= 40 => (IslandLocale.T("weather.fair", "Приемлемый"), Color.FromRgb(172, 213, 102)),
        <= 60 => (IslandLocale.T("weather.moderate", "Умеренный"), Color.FromRgb(255, 211, 92)),
        <= 80 => (IslandLocale.T("weather.poor", "Плохой"), Color.FromRgb(255, 155, 85)),
        <= 100 => (IslandLocale.T("weather.veryPoor", "Очень плохой"), Color.FromRgb(255, 105, 97)),
        _ => (IslandLocale.T("weather.extreme", "Крайне плохой"), Color.FromRgb(213, 156, 255)),
    };

    internal static string WeatherDayLabel(DateOnly date, DateOnly today)
    {
        if (date == today) return IslandLocale.T("weather.today", "Сегодня");
        if (date == today.AddDays(1)) return IslandLocale.T("weather.tomorrow", "Завтра");
        if (date < today) return LocaleShortDate(date.ToDateTime(TimeOnly.MinValue));
        var culture = IslandLocale.Culture();
        return culture.TextInfo.ToTitleCase(culture.DateTimeFormat.GetAbbreviatedDayName(date.DayOfWeek));
    }

    void UpdateWeatherFreshness()
    {
        var place = _previewPlace ?? PlaceFor(_weatherSelectedId ?? "auto");
        var at = _weather.UpdatedAt(place);
        WeatherFreshness.Text = !Settings.Weather || at is null ? ""
            : _weather.IsStale(place) ? IslandLocale.T("weather.outdated", "Данные устарели") : IslandLocale.F("weather.updated", "Обновлено {0}", ClockTimeText(TimeOnly.FromDateTime(at.Value.ToLocalTime())));
        WeatherPlace.ToolTip = (place?.Name ?? _weather.PlaceName) + (at is null ? "" : "\n" + IslandLocale.F("weather.updated", "Обновлено {0}", LocaleShortDate(at.Value.ToLocalTime()) + " " + ClockTimeText(TimeOnly.FromDateTime(at.Value.ToLocalTime()))));
    }

    void WireWeatherKeyboard()
    {
        System.Windows.Input.KeyboardNavigation.SetTabNavigation(WeatherCityPage, KeyboardNavigationMode.Cycle);
        if (_addPage is not null) KeyboardNavigation.SetTabNavigation(_addPage, KeyboardNavigationMode.Cycle);
        WeatherView.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (_previewPlace is not null) HidePreview();
            else if (_addOpen) HideAddPage();
            else if (_selectMode) ExitSelectMode();
            else if (_weatherWebPane) CloseWeatherSubpages();
            else { ToggleOpen(); UpdateTargets(); }
        };
        WeatherView.GotKeyboardFocus += (_, _) => _collapseTimeout.Cancel();
    }
}
