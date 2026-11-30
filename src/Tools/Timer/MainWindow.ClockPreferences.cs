using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland;

public partial class MainWindow
{
    enum ClockSettingsPage { Main, DateTime, Alarm, Interval, Limit, Key }

    static readonly int[] SnoozeIntervals = [0, 1, 5, 10, 15, 20, 25, 30];
    static readonly int[] SnoozeLimits = [0, 1, 2, 3, 5, 10];
    static readonly string[] AlarmKeyActions = ["Выкл", "Отложить", "Выключить"];
    static readonly TimeSpan AlarmWarningLead = TimeSpan.FromMinutes(5);
    readonly Dictionary<Guid, DateTimeOffset> _clockAlarmWarnings = [];
    readonly AlarmWakeTimer _clockAlarmWake = new();
    TimeZoneInfo _clockAlarmZone = TimeZoneInfo.Local;
    ClockSettingsPage _clockSettingsPage;

    void InitClockPreferences()
    {
        foreach (FrameworkElement page in new FrameworkElement[] { ClockSettingsMainPage, ClockSettingsDatePage,
            ClockSettingsAlarmPage, ClockSettingsChoicesPage })
            page.RenderTransform = CreateViewTransforms();
        EnableSmoothListScroll(ClockSettingsMainPage);
        EnableSmoothListScroll(ClockSettingsAlarmPage);
    }

    FrameworkElement ClockPreferenceView(ClockSettingsPage page) => page switch
    {
        ClockSettingsPage.Main => ClockSettingsMainPage,
        ClockSettingsPage.DateTime => ClockSettingsDatePage,
        ClockSettingsPage.Alarm => ClockSettingsAlarmPage,
        _ => ClockSettingsChoicesPage,
    };

    void SetClockSettingsPage(ClockSettingsPage page, bool animate = true)
    {
        ClockSettingsPage previous = _clockSettingsPage;
        if (previous == page && animate) return;
        _clockSettingsPage = page;
        ClockSettingsBack.Content = page switch
        {
            ClockSettingsPage.DateTime => "ДАТА И ВРЕМЯ",
            ClockSettingsPage.Alarm => "СИГНАЛ БУДИЛЬНИКА",
            ClockSettingsPage.Interval => "ПОВТОР СИГНАЛА",
            ClockSettingsPage.Limit => "ЧИСЛО ОТКЛАДЫВАНИЙ",
            ClockSettingsPage.Key => "ПРОБЕЛ ПРИ СИГНАЛЕ",
            _ => "НАСТРОЙКИ ЧАСОВ",
        };
        if (page == ClockSettingsPage.DateTime) UpdateClockPreferenceTime(DateTime.Now);
        if ((int)page >= (int)ClockSettingsPage.Interval) BuildClockPreferenceChoices(page);

        FrameworkElement outgoing = ClockPreferenceView(previous), incoming = ClockPreferenceView(page);
        foreach (ClockSettingsPage item in new[] { ClockSettingsPage.Main, ClockSettingsPage.DateTime,
            ClockSettingsPage.Alarm, ClockSettingsPage.Interval })
        {
            FrameworkElement view = ClockPreferenceView(item);
            if (view == incoming || animate && view == outgoing) continue;
            CollapseView(view);
        }

        if (!animate || !SystemParameters.ClientAreaAnimation || outgoing == incoming)
        {
            if (outgoing != incoming) CollapseView(outgoing);
            incoming.Opacity = 1;
            incoming.Visibility = Visibility.Visible;
            incoming.IsHitTestVisible = true;
            return;
        }

        int direction = page > previous ? 1 : -1;
        if (outgoing.Visibility == Visibility.Visible)
            SlideOut(outgoing, direction, isCurrent: () => ClockPreferenceView(_clockSettingsPage) == outgoing);
        SlideIn(incoming, direction);
    }

    void ClockSettingsSection_Click(object sender, RoutedEventArgs e) =>
        SetClockSettingsPage(Enum.Parse<ClockSettingsPage>((string)((Button)sender).Tag));

    void BuildClockPreferenceChoices(ClockSettingsPage page)
    {
        ClockSettingsChoicesPage.Children.Clear();
        var (values, selected, label, apply) = page switch
        {
            ClockSettingsPage.Interval => (SnoozeIntervals, Settings.ClockSnoozeMinutes,
                (Func<int, string>)SnoozeIntervalLabel, (Action<int>)(value => Settings.ClockSnoozeMinutes = value)),
            ClockSettingsPage.Limit => (SnoozeLimits, Settings.ClockSnoozeLimit,
                (Func<int, string>)SnoozeLimitLabel, (Action<int>)(value => Settings.ClockSnoozeLimit = value)),
            _ => (new[] { 0, 1, 2 }, Settings.ClockAlarmSpaceAction,
                (Func<int, string>)(value => AlarmKeyActions[value]), (Action<int>)(value => Settings.ClockAlarmSpaceAction = value)),
        };

        foreach (int[] pair in values.Chunk(2))
        {
            var row = new RowList { Orientation = Orientation.Horizontal, Height = 30, CellHighlightInset = 2,
                Margin = new Thickness(0, 0, 0, 4) };
            foreach (int value in pair)
            {
                var button = new Button
                {
                    Style = (Style)FindResource("ClockChoiceButton"), Content = label(value), Margin = new Thickness(2, 0, 2, 0),
                    Background = value == selected ? AlarmDayOn : Shades.White(0.06),
                };
                MarkAlarmOption(button, value == selected);
                button.Click += (_, _) =>
                {
                    apply(value);
                    RefreshClockPreferenceValues(animate: true);
                    SetClockSettingsPage(ClockSettingsPage.Alarm);
                };
                row.Children.Add(button);
            }
            ClockSettingsChoicesPage.Children.Add(row);
        }
    }

    static string SnoozeIntervalLabel(int value) => value == 0 ? "Никогда" : $"{value} мин";

    static string SnoozeLimitLabel(int value) => value switch
    {
        0 => "Никогда",
        2 or 3 => $"{value} раза",
        _ => $"{value} раз",
    };

    void RefreshClockPreferenceValues(bool animate)
    {
        Clock24HourSwitch.Set(Settings.Clock24Hour, animate);
        ClockWakeSwitch.Set(Settings.ClockWakeAlarm, animate);
        ClockAlarmFadeInSwitch.Set(Settings.ClockAlarmFadeIn, animate);
        ClockAlarmNoticeSwitch.Set(Settings.ClockAlarmNotice, animate);
        ClockSnoozeIntervalText.Text = SnoozeIntervalLabel(Settings.ClockSnoozeMinutes);
        ClockSnoozeLimitText.Text = SnoozeLimitLabel(Settings.ClockSnoozeLimit);
        ClockAlarmKeyText.Text = AlarmKeyActions[Settings.ClockAlarmSpaceAction];
    }

    void Clock24Hour_Click(object sender, RoutedEventArgs e)
    {
        Settings.Clock24Hour = !Settings.Clock24Hour;
        RefreshClockPreferenceValues(animate: true);
        RefreshClockAlarmRows();
        UpdateClock();
    }

    void ClockWakeAlarm_Click(object sender, RoutedEventArgs e)
    {
        Settings.ClockWakeAlarm = !Settings.ClockWakeAlarm;
        ArmClockAlarmWake();
        RefreshClockPreferenceValues(animate: true);
    }

    void ClockAlarmFadeIn_Click(object sender, RoutedEventArgs e)
    {
        Settings.ClockAlarmFadeIn = !Settings.ClockAlarmFadeIn;
        RefreshClockPreferenceValues(animate: true);
    }

    void ClockAlarmNotice_Click(object sender, RoutedEventArgs e)
    {
        Settings.ClockAlarmNotice = !Settings.ClockAlarmNotice;
        RefreshClockPreferenceValues(animate: true);
    }

    void ClockWindowsTime_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:dateandtime") { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { App.Log(ex); }
    }

    static string ClockTimeText(TimeOnly time, bool seconds = false) =>
        time.ToString(Settings.Clock24Hour ? (seconds ? "HH:mm:ss" : "HH:mm")
            : (seconds ? "h:mm:ss tt" : "h:mm tt"), CultureInfo.InvariantCulture);

    void UpdateClockPreferenceTime(DateTime now)
    {
        ClockSettingsDateText.Text = now.ToString("dddd, d MMMM yyyy", Russian);
        ClockSettingsTimeText.Text = ClockTimeText(TimeOnly.FromDateTime(now), seconds: true);
    }

    void ArmClockAlarmWake() => _clockAlarmWake.Schedule(Settings.ClockWakeAlarm ? _nextClockAlarm?.Due : null);

    void OnClockSystemTimeChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(() =>
    {
        if (!IsLoaded) return;
        TimeZoneInfo.ClearCachedData();
        TimeZoneInfo zone = TimeZoneInfo.Local;
        if (zone.Id != _clockAlarmZone.Id || !zone.HasSameRules(_clockAlarmZone))
        {
            _clockAlarmZone = zone;
            DateTimeOffset now = DateTimeOffset.Now;
            bool changed = false;
            for (int i = 0; i < _clockAlarms.Count; i++)
            {
                ClockAlarm alarm = _clockAlarms[i];
                if (alarm.Due is null || alarm.SnoozeOrigin is not null) continue;
                _clockAlarms[i] = alarm with { Due = NextClockAlarm(alarm.Time, now, alarm.Days, zone) };
                changed = true;
            }
            if (changed) SaveClockAlarms();
        }
        UpdateClock();
    });

    bool ClockAlarmUsesSpace() => _view == View.ClockAlarmAlert && !_notificationLeaving && _clockAlert is { } alarm
        && (Settings.ClockAlarmSpaceAction == 2 || Settings.ClockAlarmSpaceAction == 1 && CanSnoozeClockAlarm(alarm));

    void UpdateClockAlarmWarnings(DateTimeOffset now)
    {
        if (!Settings.ClockAlarmNotice || _ringing) return;
        foreach (ClockAlarm alarm in _clockAlarms)
        {
            if (alarm.Due is not { } due || alarm.SnoozeOrigin is not null || due <= now || due - now > AlarmWarningLead
                || _clockAlarmWarnings.TryGetValue(alarm.Id, out DateTimeOffset notified) && notified == due)
                continue;

            _clockAlarmWarnings[alarm.Id] = due;
            string text = "В " + ClockTimeText(TimeOnly.FromDateTime(due.LocalDateTime));
            if (alarm.Label.Length > 0) text += " · " + alarm.Label;
            Notify(Glyph.Bell, _orange, "Скоро будильник", text, key: "alarm-warning:" + alarm.Id,
                isRelevant: () => Settings.ClockAlarmNotice && due > DateTimeOffset.Now
                    && _clockAlarms.Exists(item => item.Id == alarm.Id && item.Due == due));
        }
    }
}
