using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    const long StopwatchCentisecondTicks = 10 * TimeSpan.TicksPerMillisecond;
    readonly Stopwatch _clockStopwatch = new();
    readonly FrameLoop _clockStopwatchLoop;
    TimeSpan _clockLastLap;
    int _clockLapCount;
    bool _clockPauseShown;

    bool StopwatchShortcutActive()
    {
        if (_textEntryOpen || _lyricsEditorOpen) return false;
        if (_view == View.ClockStopwatch) return Island.IsVisible;
        if (_panel != Panel.None || !ClockStopwatchInIsland) return false;
        if (_view == View.StopwatchCompact) return Island.IsMouseOver;
        return BubbleStopwatch.IsVisible && BubbleStopwatch.Opacity > 0.5
            && (BubbleStopwatch.IsMouseOver || Settings.ClockActivitiesInline && Island.IsMouseOver);
    }

    void QueueStopwatchLap()
    {
        if (!_clockStopwatch.IsRunning || !StopwatchShortcutActive()) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (_clockStopwatch.IsRunning && StopwatchShortcutActive()) RecordClockLap();
        }, DispatcherPriority.Input);
    }

    void ClockStopwatchToggle_Click(object sender, RoutedEventArgs e) => ToggleClockStopwatch();

    void ToggleClockStopwatch()
    {
        if (_clockStopwatch.IsRunning) _clockStopwatch.Stop();
        else _clockStopwatch.Start();
        RefreshClockStopwatch();
        UpdateView();
        UpdateTargets();
    }

    void ClockStopwatchReset_Click(object sender, RoutedEventArgs e)
    {
        if (_clockStopwatch.IsRunning)
        {
            RecordClockLap();
            return;
        }
        _clockStopwatch.Reset();
        _clockLastLap = TimeSpan.Zero;
        _clockLapCount = 0;
        ClockStopwatchLapRows.Children.Clear();
        ShowClockLaps(false);
        RefreshClockStopwatch();
        UpdateView();
        UpdateTargets();
    }

    void RecordClockLap()
    {
        long ticks = _clockStopwatch.Elapsed.Ticks;
        var total = TimeSpan.FromTicks(ticks - ticks % StopwatchCentisecondTicks);
        TimeSpan split = total - _clockLastLap;
        _clockLastLap = total;
        _clockLapCount++;

        var row = new Grid { Height = 20, Margin = new Thickness(9, 0, 9, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(35) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition());
        AddLapValue(_clockLapCount.ToString("00", CultureInfo.InvariantCulture), 0, HorizontalAlignment.Left, _dim);
        AddLapValue("+ " + FormatClockStopwatch(split), 1, HorizontalAlignment.Center, _dim);
        AddLapValue(FormatClockStopwatch(total), 2, HorizontalAlignment.Right, Brushes.White);
        ClockStopwatchLapRows.Children.Insert(0, row);
        ShowClockLaps(true);
        ClockStopwatchLaps.ScrollToTop();
        AnimateClockRowIn(row);

        void AddLapValue(string text, int column, HorizontalAlignment align, Brush color)
        {
            var value = new TextBlock { Text = text, FontSize = 11.5, Foreground = color,
                HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center };
            Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            Grid.SetColumn(value, column);
            row.Children.Add(value);
        }
    }

    void ShowClockLaps(bool show)
    {
        ClockStopwatchLaps.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetRowSpan(ClockStopwatchText, show ? 1 : 2);
    }

    static string FormatClockStopwatch(TimeSpan elapsed)
    {
        string hours = elapsed.TotalHours >= 1 ? $"{(long)elapsed.TotalHours:00}:" : "";
        return $"{hours}{elapsed.Minutes:00}:{elapsed.Seconds:00}.{elapsed.Milliseconds / 10:00}";
    }

    bool DrawClockStopwatch()
    {
        if (_view != View.ClockStopwatch || !_clockStopwatch.IsRunning) return false;
        ClockStopwatchText.Text = FormatClockStopwatch(_clockStopwatch.Elapsed);
        return true;
    }

    void RefreshClockStopwatch()
    {
        bool running = _clockStopwatch.IsRunning;
        UpdateCompactStopwatch();
        StopwatchCompactText.Opacity = BubbleStopwatchText.Opacity = running ? 1 : PausedOpacity;
        TimeSpan elapsed = _clockStopwatch.Elapsed;
        ClockStopwatchText.Text = FormatClockStopwatch(elapsed);
        if (running && _view == View.ClockStopwatch) _clockStopwatchLoop.Start();
        else _clockStopwatchLoop.Stop();

        bool animate = _view == View.ClockStopwatch && SystemParameters.ClientAreaAnimation;
        if (_clockPauseShown != running)
        {
            _clockPauseShown = running;
            SwapIcons(running ? ClockStopwatchPlayMark : ClockStopwatchPauseMark,
                running ? ClockStopwatchPauseMark : ClockStopwatchPlayMark, animate);
        }
        bool twoButtons = running || elapsed > TimeSpan.Zero;
        bool wasTwoButtons = ClockStopwatchReset.Visibility == Visibility.Visible;
        ClockStopwatchReset.Visibility = twoButtons ? Visibility.Visible : Visibility.Collapsed;
        if (twoButtons != wasTwoButtons)
        {
            double previousWidth = ClockStopwatchToggle.Width;
            double width = twoButtons ? 36 : 72;
            ClockStopwatchToggle.Width = width;
            ClockStopwatchToggle.BeginAnimation(WidthProperty, animate
                ? new DoubleAnimation(previousWidth, width, Ms(240)) { EasingFunction = SlideEase, FillBehavior = FillBehavior.Stop }
                : null);
            if (twoButtons && animate)
                ClockStopwatchReset.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(185)));
        }

        ClockStopwatchLapMark.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        ClockStopwatchResetMark.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        string mainAction = running ? "Пауза" : elapsed == TimeSpan.Zero ? "Старт" : "Продолжить";
        string secondAction = running ? "Круг" : "Сбросить";
        AutomationProperties.SetName(ClockStopwatchToggle, mainAction);
        AutomationProperties.SetName(ClockStopwatchReset, secondAction);
        ClockStopwatchToggle.ToolTip = mainAction;
        ClockStopwatchReset.ToolTip = secondAction;
    }
}
