using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;

namespace DynamicIsland;

public partial class MainWindow
{
    enum ClockSettingsPage { Main, Interval, Limit, Key }

    static readonly int[] SnoozeIntervals = [0, 1, 5, 10, 15, 20, 25, 30];
    static readonly int[] SnoozeLimits = [0, 1, 2, 3, 5, 10];
    static readonly string[] AlarmKeyActions = ["Без действия", "Отложить", "Остановить сигнал"];
    static readonly TimeSpan AlarmWarningLead = TimeSpan.FromMinutes(5);
    readonly Dictionary<Guid, DateTimeOffset> _clockAlarmWarnings = [];
    readonly AlarmWakeTimer _clockAlarmWake = new();
    TimeZoneInfo _clockAlarmZone = TimeZoneInfo.Local;
    ClockSettingsPage _clockSettingsPage;

    void InitClockPreferences()
    {
        foreach (FrameworkElement page in new FrameworkElement[] { ClockSettingsMainPage, ClockSettingsChoicesPage })
            page.RenderTransform = CreateViewTransforms();
        EnableClockEdgeScroll(ClockSettingsMainPage, ClockSettingsRows);
    }

    FrameworkElement ClockPreferenceView(ClockSettingsPage page) =>
        page == ClockSettingsPage.Main ? ClockSettingsMainPage : ClockSettingsChoicesPage;

    void SetClockSettingsPage(ClockSettingsPage page, bool animate = true)
    {
        ClockSettingsPage previous = _clockSettingsPage;
        if (previous == page && animate) return;
        _clockSettingsPage = page;
        ClockSettingsBack.Content = page switch
        {
            ClockSettingsPage.Interval => "Отложить на",
            ClockSettingsPage.Limit => "Лимит откладываний",
            ClockSettingsPage.Key => "Пробел при сигнале",
            _ => "НАСТРОЙКИ ЧАСОВ",
        };
        if (page == ClockSettingsPage.Main) UpdateClockPreferenceTime(DateTime.Now);
        if (page is ClockSettingsPage.Interval or ClockSettingsPage.Limit or ClockSettingsPage.Key)
            BuildClockPreferenceChoices(page);

        ClockSettingsBack.Focusable = true;
        if (animate && _view == View.ClockSettings)
        {
            FrameworkElement focus = page == ClockSettingsPage.Main ? previous switch
            {
                ClockSettingsPage.Interval => ClockSnoozeIntervalRow,
                ClockSettingsPage.Limit => ClockSnoozeLimitRow,
                ClockSettingsPage.Key => ClockAlarmKeyRow,
                _ => ClockSettingsBack,
            } : ClockSettingsBack;
            FocusAlarmControl(focus, () => _view == View.ClockSettings && _clockSettingsPage == page);
        }

        FrameworkElement outgoing = ClockPreferenceView(previous), incoming = ClockPreferenceView(page);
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

        ClockSettingsChoicesPage.TileColumns = page == ClockSettingsPage.Key ? 1 : 2;
        foreach (int value in values)
        {
            var button = new Button
            {
                Style = (Style)FindResource("ClockChoiceButton"), Content = label(value), Height = 33, Margin = new Thickness(2, 0, 2, 4),
                Background = value == selected ? AlarmDayOn : Shades.White(0.06),
                FocusVisualStyle = (Style)FindResource("AlarmFocusVisual"),
            };
            MarkAlarmOption(button, value == selected);
            button.Click += (_, _) =>
            {
                apply(value);
                RefreshClockPreferenceValues(animate: true);
                SetClockSettingsPage(ClockSettingsPage.Main);
            };
            ClockSettingsChoicesPage.Children.Add(button);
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
        ClockWakeSwitch.Set(Settings.ClockWakeAlarm, animate);
        ClockAlarmFadeInSwitch.Set(Settings.ClockAlarmFadeIn, animate);
        ClockAlarmNoticeSwitch.Set(Settings.ClockAlarmNotice, animate);
        ClockSnoozeIntervalText.Text = SnoozeIntervalLabel(Settings.ClockSnoozeMinutes);
        ClockSnoozeLimitText.Text = SnoozeLimitLabel(Settings.ClockSnoozeLimit);
        ClockAlarmKeyText.Text = AlarmKeyActions[Settings.ClockAlarmSpaceAction];
        ClockWakeRow.IsChecked = Settings.ClockWakeAlarm;
        ClockAlarmFadeInRow.IsChecked = Settings.ClockAlarmFadeIn;
        ClockAlarmNoticeRow.IsChecked = Settings.ClockAlarmNotice;
        AutomationProperties.SetName(ClockSnoozeIntervalRow, $"Отложить на: {ClockSnoozeIntervalText.Text}");
        AutomationProperties.SetName(ClockSnoozeLimitRow, $"Лимит откладываний: {ClockSnoozeLimitText.Text}");
        AutomationProperties.SetName(ClockAlarmKeyRow, $"Пробел при сигнале: {ClockAlarmKeyText.Text}");
    }

    void ClockWakeAlarm_Changed(object sender, RoutedEventArgs e)
    {
        bool enabled = ((ToggleButton)sender).IsChecked == true;
        if (Settings.ClockWakeAlarm == enabled) return;
        Settings.ClockWakeAlarm = enabled;
        ArmClockAlarmWake();
        RefreshClockPreferenceValues(animate: true);
    }

    void ClockAlarmFadeIn_Changed(object sender, RoutedEventArgs e)
    {
        bool enabled = ((ToggleButton)sender).IsChecked == true;
        if (Settings.ClockAlarmFadeIn == enabled) return;
        Settings.ClockAlarmFadeIn = enabled;
        RefreshClockPreferenceValues(animate: true);
    }

    void ClockAlarmNotice_Changed(object sender, RoutedEventArgs e)
    {
        bool enabled = ((ToggleButton)sender).IsChecked == true;
        if (Settings.ClockAlarmNotice == enabled) return;
        Settings.ClockAlarmNotice = enabled;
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
        if (!LoadedPage(View.ClockSettings)) return;
        if (_nextClockAlarm?.Due is { } due)
        {
            int minutes = Math.Max(0,(int)Math.Ceiling((due.LocalDateTime-now).TotalMinutes));
            string remaining = minutes switch
            {
                0 => "сейчас",
                < 60 => $"через {minutes} мин",
                < 1440 => $"через {minutes/60} ч {minutes%60} мин",
                _ => due.LocalDateTime.ToString("dddd, d MMMM",Russian)
            };
            NextAlarmSummary.Text = $"{FormatClockAlarm(TimeOnly.FromDateTime(due.LocalDateTime))}   ·   {remaining}";
        }
        else NextAlarmSummary.Text = "Нет активных будильников";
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
            Notify(Glyph.Bell, _orange, $"Будильник через {Math.Max(1,(int)Math.Ceiling((due-now).TotalMinutes))} мин", text, key: "alarm-warning:" + alarm.Id,
                actionLabel:"+10 мин", open:()=>{
                    if (_clockAlarms.Exists(a=>a.Id==alarm.Id && a.Due==due) && due>DateTimeOffset.Now)
                        SetClockAlarmDue(alarm.Id,due.AddMinutes(10));
                },
                isRelevant: () => Settings.ClockAlarmNotice && due > DateTimeOffset.Now
                    && _clockAlarms.Exists(item => item.Id == alarm.Id && item.Due == due));
        }
    }
}
