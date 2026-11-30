using System.Windows;

namespace DynamicIsland;

public partial class MainWindow
{
    long _shownCompactStopwatchSeconds = -1;

    bool ClockStopwatchActive => _clockStopwatch.IsRunning || _clockStopwatch.Elapsed > TimeSpan.Zero;

    bool ClockStopwatchInIsland => ClockStopwatchActive && (_clockStopwatch.IsRunning || Settings.ClockShowPausedStopwatch);

    void ClockSettings_Click(object sender, RoutedEventArgs e)
    {
        RefreshClockSettings(animate: false);
        SetClockSettingsPage(ClockSettingsPage.Main, animate: false);
        ShowPanel(Panel.ClockSettings);
    }

    void ClockSettingsBack_Click(object sender, RoutedEventArgs e)
    {
        if (_clockSettingsPage == ClockSettingsPage.Main) ShowPanel(_countdown.IsActive ? Panel.Timer : Panel.TimerSet);
        else SetClockSettingsPage(_clockSettingsPage is ClockSettingsPage.DateTime or ClockSettingsPage.Alarm
            ? ClockSettingsPage.Main : ClockSettingsPage.Alarm);
    }

    void ClockActivityDisplay_Click(object sender, RoutedEventArgs e)
    {
        Settings.ClockActivitiesInline = ClockActivityDisplaySegments.PickUnderPointer() == 1;
        RefreshClockSettings(animate: true);
        UpdateView();
        UpdateTargets();
    }

    void ClockPlacement_Click(object sender, RoutedEventArgs e)
    {
        Settings.ClockActivityPlacement = ClockPlacementSegments.PickUnderPointer();
        RefreshClockSettings(animate: true);
        UpdateTargets();
    }

    void ClockPausedStopwatch_Click(object sender, RoutedEventArgs e)
    {
        Settings.ClockShowPausedStopwatch = !Settings.ClockShowPausedStopwatch;
        RefreshClockSettings(animate: true);
        UpdateTargets();
    }

    void RefreshClockSettings(bool animate)
    {
        ClockActivityDisplaySegments.Set(Settings.ClockActivitiesInline ? 1 : 0, animate);
        ClockPlacementRow.IsEnabled = !Settings.ClockActivitiesInline;
        ClockPlacementRow.Opacity = ClockPlacementRow.IsEnabled ? 1 : 0.45;
        ClockPlacementSegments.Set(Settings.ClockActivityPlacement, animate);
        ClockPausedStopwatchSwitch.Set(Settings.ClockShowPausedStopwatch, animate);
        RefreshClockPreferenceValues(animate);
    }

    View CompactClockView() => !Settings.ClockActivitiesInline ? View.Idle
        : _countdown.IsActive ? View.Timer
        : ClockStopwatchInIsland ? View.StopwatchCompact
        : _nextClockAlarm is not null ? View.AlarmCompact : View.Idle;

    static Panel CompactClockPanel(View view) => view switch
    {
        View.Timer => Panel.Timer,
        View.StopwatchCompact => Panel.ClockStopwatch,
        View.AlarmCompact => Panel.ClockAlarm,
        _ => Panel.Player,
    };

    void UpdateCompactAlarm()
    {
        string text = _nextClockAlarm?.Due is { } due ? FormatClockAlarm(TimeOnly.FromDateTime(due.LocalDateTime)) : "";
        bool widthChanged = BubbleAlarmText.Text.Length != text.Length;
        AlarmCompactText.Text = BubbleAlarmText.Text = text;
        if (widthChanged && Settings.ClockActivitiesInline && _shapeLoop is not null) UpdateTargets();
    }

    void UpdateCompactStopwatch()
    {
        TimeSpan elapsed = _clockStopwatch.Elapsed;
        long seconds = (long)elapsed.TotalSeconds;
        if (seconds == _shownCompactStopwatchSeconds) return;
        _shownCompactStopwatchSeconds = seconds;
        string text = elapsed.TotalHours >= 100 ? "99ч+" : elapsed.TotalHours >= 1 ? $"{(long)elapsed.TotalHours}:{elapsed.Minutes:00}:{elapsed.Seconds:00}"
            : $"{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        bool widthChanged = BubbleStopwatchText.Text.Length != text.Length;
        StopwatchCompactText.Text = BubbleStopwatchText.Text = text;
        if (widthChanged && Settings.ClockActivitiesInline && _shapeLoop is not null) UpdateTargets();
    }
}
