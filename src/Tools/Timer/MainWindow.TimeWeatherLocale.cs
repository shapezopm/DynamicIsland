using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DynamicIsland;

public partial class MainWindow
{
    static FlowDirection LocaleTextFlow() => WelcomeLanguages.Map.TryGetValue(Settings.UiLanguage,out var l) && l.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    static System.Windows.Markup.XmlLanguage LocaleXmlLanguage() => System.Windows.Markup.XmlLanguage.GetLanguage(IslandLocale.Culture().IetfLanguageTag);
    Func<string>? _weatherAddCopy, _weatherQueryCopy;
    void SetWeatherAddStatus(Func<string>? copy)
    {
        _weatherAddCopy=copy;
        if(_addStatus is not null)_addStatus.Text=copy?.Invoke() ?? "";
    }
    void SetWeatherQueryStatus(Func<string>? copy)
    {
        _weatherQueryCopy=copy;
        WeatherSearchMessage.Text=copy?.Invoke() ?? "";
    }

    static string TimeUnit(string unit, int value) => IslandLocale.F(unit == "hour" && value == 1 ? "time.unithourOne" : "time.unit" + unit,
        unit switch { "hour" => "{0} ч", "second" => "{0} с", _ => "{0} мин" }, value);
    static string LocaleShortDate(DateTime date) => date.ToString(IslandLocale.T("time.pattern.monthDay", "dd.MM"), IslandLocale.Culture());
    static string LocaleWeekDate(DateTime date) => date.ToString(IslandLocale.T("time.pattern.weekDayDate", "dddd, d MMMM"), IslandLocale.Culture());

    // Refresh loaded surfaces only: no re-scheduling alarms, no geolocation, network, focus or setting writes.
    partial void RefreshTimeWeatherLocale()
    {
        if (LoadedPage(View.ClockSettings))
        {
            SetClockSettingsPage(_clockSettingsPage, animate:false);
            RefreshClockPreferenceValues(animate:false);
        }
        if (LoadedPage(View.ClockAlarm))
        {
            UpdateAlarmHeaderLocale(_clockAlarmPage);
            RefreshClockAlarmOptions(animate:false);
            _alarmRows.Clear();
            ClockAlarmRows.Children.Clear();
            foreach (var alarm in _clockAlarms.OrderBy(a=>a.Time)) AddClockAlarmRow(alarm);
            UpdateAlarmEmptyState();
        }
        if (_selectedClockTab >= 0)
            SetClockChoiceButtons(ClockTabsRow, _selectedClockTab, IslandLocale.T("tool.selected","Выбрано"));
        if (LoadedPage(View.TimerSet))
        {
            for(int i=0;i<Math.Min(TimerPresetRow.Children.Count,_presets.Length);i++)
                if(TimerPresetRow.Children[i] is Button p) AutomationProperties.SetName(p,TimeUnit("minute",_presets[i]));
            SetClockChoiceButtons(TimerPresetRow,_shownTimerPreset,IslandLocale.T("tool.selected","Выбрано"));
        }
        if (_countdown.IsActive && LoadedPage(View.TimerBig))
            BigTimerLabel.Text = IslandLocale.T("xaml.timer","Таймер") + " · " + DescribeDuration(_countdown.Total);
        if(LoadedPage(View.ClockStopwatch)) RefreshClockStopwatch();
        if (!LoadedPage(View.Weather)) return;
        _weatherRenderedReport=null;
        foreach(var label in new[]{WeatherNoticeText,WeatherSky,WeatherFreshness,WeatherAir,WeatherSearchMessage,WeatherNoticeActionText,_addCaption,_addStatus,_addHint,_manageTitle,_deleteLabel})
            if(label is not null){label.FlowDirection=LocaleTextFlow();label.Language=LocaleXmlLanguage();}
        SetWeatherQueryStatus(_weatherQueryCopy);
        SetWeatherAddStatus(_weatherAddCopy);
        if(_previewPlace is { } preview) ShowPreviewState(preview,_weather.Cached(preview));
        else PublishWeather();
        if(_addSearch is not null) AutomationProperties.SetName(_addSearch,IslandLocale.T("weather.addCity","Добавить город"));
        if(_addHint is not null) _addHint.Text=IslandLocale.T("weather.searchCity","Введите название города");
        if(_addCaption is not null) _addCaption.Text=_addResults?.Visibility == Visibility.Visible ? IslandLocale.T("weather.results","Результаты поиска") : IslandLocale.T("weather.popular","Популярные места");
        if(_addPage?.Children.OfType<WeatherActionBorder>().FirstOrDefault() is { } close)
            AutomationProperties.SetName(close,IslandLocale.T("tool.close","Закрыть") + ": " + IslandLocale.T("weather.addCity","Добавить город"));
        if(_previewPage is not null)
        {
            string[] labels = [IslandLocale.T("tool.cancel","Отмена"),IslandLocale.T("xaml.add","Добавить"),IslandLocale.T("weather.primary","Основным")];
            for(int i=0;i<Math.Min(labels.Length,_previewPage.Children.Count);i++)
                if(_previewPage.Children[i] is Border b && b.Child is TextBlock t){t.FlowDirection=LocaleTextFlow();t.Language=LocaleXmlLanguage();t.Text=labels[i];AutomationProperties.SetName(b,labels[i]);}
        }
        if(_addPopular is not null)
        {
            for(int i=0;i<Math.Min(PopularPlaces.Length,_addPopular.Children.Count);i++)
                if(_addPopular.Children[i] is Border b && b.Child is TextBlock t)
                {
                    t.FlowDirection=LocaleTextFlow();t.Language=LocaleXmlLanguage();t.Text=IslandLocale.T("weather.city."+i.ToString(CultureInfo.InvariantCulture),PopularPlaces[i]);
                    AutomationProperties.SetName(b,IslandLocale.T("welcome.preview","Предпросмотр")+": "+t.Text);
                }
        }
        if(_deleteBubble is not null) AutomationProperties.SetName(_deleteBubble,IslandLocale.T("tool.delete","Удалить") + ": " + IslandLocale.T("tool.selected","Выбрано"));
        RefreshManageState();
    }
}