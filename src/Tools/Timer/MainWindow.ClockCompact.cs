using System.Windows;

namespace DynamicIsland;

public partial class MainWindow
{
    long _shownCompactStopwatchSeconds = -1;
    long _menuClockActivationCounter, _menuTimerActivated, _menuAlarmActivated, _menuStopwatchActivated;

    bool ClockStopwatchActive => _clockStopwatch.IsRunning || _clockStopwatch.Elapsed > TimeSpan.Zero;

    bool ClockStopwatchInIsland => ClockStopwatchActive && (_clockStopwatch.IsRunning || Settings.ClockShowPausedStopwatch);

    void ClockSettings_Click(object sender, RoutedEventArgs e)
    {
        RefreshClockSettings(animate: false);
        SetClockSettingsPage(ClockSettingsPage.Main, animate: false);
        ClockSettingsMainPage.ScrollToTop();
        ShowPanel(Panel.ClockSettings);
    }

    void ClockSettingsBack_Click(object sender, RoutedEventArgs e)
    {
        if (_clockSettingsPage == ClockSettingsPage.Main) ShowPanel(_countdown.IsActive ? Panel.Timer : Panel.TimerSet);
        else SetClockSettingsPage(ClockSettingsPage.Main);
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
        SyncMenuClockActivities();
    }

    void SyncMenuClockActivities()
    {
        bool timer = _countdown.IsActive;
        bool alarm = _nextClockAlarm is not null;
        bool stopwatch = ClockStopwatchInIsland;
        if (timer && _menuTimerActivated == 0) _menuTimerActivated = ++_menuClockActivationCounter;
        if (alarm && _menuAlarmActivated == 0) _menuAlarmActivated = ++_menuClockActivationCounter;
        if (stopwatch && _menuStopwatchActivated == 0) _menuStopwatchActivated = ++_menuClockActivationCounter;
        if (!timer) _menuTimerActivated = 0;
        if (!alarm) _menuAlarmActivated = 0;
        if (!stopwatch) _menuStopwatchActivated = 0;
        if (!LoadedPage(View.Menu)) return;
        long first = Math.Min(_menuTimerActivated == 0 ? long.MaxValue : _menuTimerActivated,
            Math.Min(_menuAlarmActivated == 0 ? long.MaxValue : _menuAlarmActivated,
                _menuStopwatchActivated == 0 ? long.MaxValue : _menuStopwatchActivated));
        MenuTimerSegment.Visibility = first == _menuTimerActivated && timer ? Visibility.Visible : Visibility.Collapsed;
        MenuTimer.Opacity = _countdown.IsRunning ? 1 : 0.5;
        MenuAlarmSegment.Visibility = first == _menuAlarmActivated && alarm ? Visibility.Visible : Visibility.Collapsed;
        MenuStopwatchSegment.Visibility = first == _menuStopwatchActivated && stopwatch ? Visibility.Visible : Visibility.Collapsed;
        MenuStopwatch.Opacity = _clockStopwatch.IsRunning ? 1 : 0.5;
        MenuClockDetails.Visibility = timer || alarm || stopwatch ? Visibility.Visible : Visibility.Collapsed;
    }

    View CompactClockView() => !Settings.ClockActivitiesInline ? View.Idle
        : _countdown.IsActive && !MovedAway(Role.Timer) ? View.Timer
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
        if (LoadedPage(View.Menu)) MenuAlarm.Text = BubbleAlarmText.Text;
        SyncMenuClockActivities();
        if (widthChanged && Settings.ClockActivitiesInline && _shapeLoop is not null) UpdateTargets();
    }

    void UpdateCompactStopwatch()
    {
        TimeSpan elapsed = _clockStopwatch.Elapsed;
        long seconds = (long)elapsed.TotalSeconds;
        if (seconds == _shownCompactStopwatchSeconds) return;
        _shownCompactStopwatchSeconds = seconds;
        string text = elapsed.TotalHours >= 100 ? TimeUnit("hour", 99) + "+" : elapsed.TotalHours >= 1 ? $"{(long)elapsed.TotalHours}:{elapsed.Minutes:00}:{elapsed.Seconds:00}"
            : $"{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        bool widthChanged = BubbleStopwatchText.Text.Length != text.Length;
        StopwatchCompactText.Text = BubbleStopwatchText.Text = text;
        if (LoadedPage(View.Menu)) MenuStopwatch.Text = BubbleStopwatchText.Text;
        SyncMenuClockActivities();
        if (widthChanged && Settings.ClockActivitiesInline && _shapeLoop is not null) UpdateTargets();
    }
}
