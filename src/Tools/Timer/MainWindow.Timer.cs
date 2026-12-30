using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    const int UrgentSeconds = 10;
    const double BellPivotY = -8;
    const double PausedOpacity = 0.5;
    const double RingNoticeSeconds = 12;
    static readonly TimeSpan RingPeriod = TimeSpan.FromSeconds(1.5);
    static readonly TimeSpan RingSwingTime = TimeSpan.FromSeconds(0.8);

    readonly Countdown _countdown = new();
    readonly Alarm _alarm = new();
    readonly SolidColorBrush _timerTint;
    readonly ScaleTransform _ringPulse = new(1, 1), _bigTimerPulse = new(1, 1);
    bool _ringing, _urgent;
    bool _pauseIconShown = true;
    int _setupDurationSeconds = 25 * 60, _shownSeconds = -1;
    bool _timerEditingSeconds;
    int _timerWheelRemainder;
    TimeSpan _lastTimerWheel;
    bool _bubbleHovered, _inlineClockHovered;
    Border? _pressedBubble;
    Panel _pressedBubblePanel;
    Point _bubblePressPoint;

    void ApplyTimerTint()
    {
        TimerRing.Stroke = BubbleRing.Stroke = BigRing.Stroke = _timerTint;
        TimerText.Foreground = BubbleText.Foreground = BigTimer.Foreground = BigTimerLabel.Foreground = _timerTint;
        if (LoadedPage(View.Menu)) MenuTimer.Foreground = BigTimerLabel.Foreground;
        TimerDisc.Fill = _timerTint;
        TimerPauseIcon.Fill = TimerPauseIcon.Stroke = TimerPlayIcon.Fill = TimerPlayIcon.Stroke = _timerTint;
        TimerRing.RenderTransformOrigin = BubbleRing.RenderTransformOrigin = new Point(0.5, 0.5);
        TimerRing.RenderTransform = BubbleRing.RenderTransform = _ringPulse;
        BigTimer.RenderTransformOrigin = new Point(1, 0.5);
        BigTimer.RenderTransform = BigRing.RenderTransform = _bigTimerPulse;
    }

    void StartTimer(TimeSpan total)
    {

        _countdown.Start(total);
        BigTimerLabel.Text = IslandLocale.T("xaml.timer", "Таймер") + " · " + DescribeDuration(total);
        _panel = Panel.None;
        SyncTimer();
        UpdateView();
        UpdateTargets();
    }

    void StopTimer()
    {

        _countdown.Stop();
        if (LoadedPage(View.Menu)) MenuTimer.Text = "";
        SyncMenuClockActivities();
        SetUrgent(false);
    }

    static string DescribeDuration(TimeSpan t)
    {
        int minutes = (int)t.TotalMinutes;
        if (minutes == 0) return TimeUnit("second", t.Seconds);
        if (t.Seconds == 0) return TimeUnit("minute", minutes);
        return TimeUnit("minute", minutes) + " " + TimeUnit("second", t.Seconds);
    }

    void SyncTimer()
    {
        bool running = _countdown.IsRunning;
        if (running != _pauseIconShown)
        {
            _pauseIconShown = running;
            SwapIcons(running ? TimerPlayIcon : TimerPauseIcon, running ? TimerPauseIcon : TimerPlayIcon, TimerBigView.IsVisible);
        }
        TimerText.Opacity = BubbleText.Opacity = BigTimer.Opacity = running ? 1 : PausedOpacity;
        _shownSeconds = -1;
        UpdateTimer();
    }

    void UpdateTimer()
    {
        if (!_countdown.IsActive) return;
        TimeSpan left = _countdown.Remaining;
        if (left <= TimeSpan.Zero)
        {
            if (!_ringing && !_pickingArea) OnTimerFinished();
            return;
        }

        double share = _countdown.RemainingShare;
        TimerRing.Progress = BubbleRing.Progress = share;
        BigRing.BeginAnimation(Ring.ProgressProperty, new DoubleAnimation(share, TimerBigView.IsVisible ? TickInterval : TimeSpan.Zero));
        int seconds = (int)Math.Ceiling(left.TotalSeconds);
        if (seconds == _shownSeconds) return;
        _shownSeconds = seconds;
        string text = $"{seconds / 60}:{seconds % 60:00}";
        bool widthChanged = BubbleText.Text.Length != text.Length;
        TimerText.Text = BubbleText.Text = BigTimer.Text = text;
        if (LoadedPage(View.Menu)) MenuTimer.Text = BigTimer.Text;
        SyncMenuClockActivities();
        if (widthChanged && Settings.ClockActivitiesInline) UpdateTargets();

        SetUrgent(seconds <= UrgentSeconds);
        if (_urgent && _countdown.IsRunning) PulseTimer();
    }

    void SetUrgent(bool on)
    {
        if (on == _urgent) return;
        _urgent = on;
        _timerTint.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation((on ? _red : _orange).Color, Ms(300)));
    }

    void PulseTimer()
    {
        Pulse(_ringPulse, 1.24);
        Pulse(_bigTimerPulse, 1.05);
    }

    static void Pulse(ScaleTransform scale, double to)
    {
        var beat = new DoubleAnimationUsingKeyFrames { Duration = Ms(460) };
        beat.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        beat.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(460)),
            new SineEase { EasingMode = EasingMode.EaseInOut }));
        scale.AnimateScale(beat);
    }

    void OnTimerFinished()
    {

        string total = DescribeDuration(_countdown.Total);
        StopTimer();
        _ringing = true;
        _alarm.Ring();

        Notify(Glyph.Bell, _orange, IslandLocale.T("xaml.timer", "Таймер"), IslandLocale.T("time.finished", "Время вышло") + " · " + total, RingNoticeSeconds, true);
        NoticeTurn.CenterY = BellPivotY;
        NoticeTurn.BeginAnimation(RotateTransform.AngleProperty, Rounds(Sway(TimeSpan.Zero, RingSwingTime, 24, -22, 17, -13, 8, -4, 0)));
        RootMove.BeginAnimation(TranslateTransform.XProperty, Rounds(Sway(TimeSpan.Zero, RingSwingTime * 0.7, -3.5, 3.5, -3, 3, -2, 1.5, -1, 0)));
        Body.StartFlashing(_orange.Color, RingPeriod);
        UpdateTargets();

        static DoubleAnimationUsingKeyFrames Rounds(DoubleAnimationUsingKeyFrames once)
        {
            once.Duration = RingPeriod;
            once.RepeatBehavior = RepeatBehavior.Forever;
            return once;
        }
    }

    void SilenceAlarm()
    {
        if (!_ringing) return;
        _ringing = false;
        _alarm.Stop();
        FinishClockAlarmAlert();
        Body.StopFlashing();
        NoticeTurn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, Ms(160)));
        RootMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, Ms(160)));
    }

    void ShowSetup(int durationSeconds, bool animate = true)
    {
        _setupDurationSeconds = Math.Clamp(durationSeconds, 1, Settings.MaxTimerSeconds);
        int minutes = _setupDurationSeconds / 60;
        int seconds = _setupDurationSeconds % 60;
        TimerMinutesWheel.ShowValue(minutes, animate);
        TimerSecondsWheel.ShowValue(seconds, animate);
        int matchingSlot = seconds != 0 ? -1 : _presets[_presetSlot] == minutes ? _presetSlot : Array.IndexOf(_presets, minutes);
        SetTimerPresetSelection(matchingSlot, animate);
    }

    void SetTimerPresetSelection(int selected, bool animate)
    {
        int previous = _shownTimerPreset;
        if (selected == previous) return;
        _shownTimerPreset = selected;
        SetClockChoiceButtons(TimerPresetRow, selected, IslandLocale.T("tool.selected", "Выбран"));
        PositionClockChoice(TimerPresetRow, TimerPresetIndicator, TimerPresetMove, selected, animate && previous >= 0);

        double from = TimerPresetIndicator.Opacity, to = selected >= 0 ? 1 : 0;
        TimerPresetIndicator.Opacity = to;
        TimerPresetIndicator.BeginAnimation(OpacityProperty, animate && SystemParameters.ClientAreaAnimation && from != to
            ? new DoubleAnimation(from, to, Ms(150)) { FillBehavior = FillBehavior.Stop }
            : null);
    }

    void TimerPresetRow_SizeChanged(object sender, SizeChangedEventArgs e) =>
        PositionClockChoice(TimerPresetRow, TimerPresetIndicator, TimerPresetMove, _shownTimerPreset, animate: false);

    int[] _presets = [5, 10, 15, 25, 45];
    int _presetSlot, _shownTimerPreset = -1;

    void InitTimerPresets()
    {
        _presets = Settings.TimerPresets;
        _presetSlot = Settings.TimerPresetSlot;
        for (int i = 0; i < TimerPresetRow.Children.Count; i++)
        {
            var preset = (Button)TimerPresetRow.Children[i];
            preset.Content = _presets[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
            AutomationProperties.SetName(preset, TimeUnit("minute", _presets[i]));
        }
        TimerMinutesWheel.StepRequested += delta => ChangeSetup(-delta);
        TimerSecondsWheel.StepRequested += delta => ChangeSetup(-delta);
        TimerUnit_Picked(TimerMinutesWheel, EventArgs.Empty);
        ShowSetup(Settings.TimerLastSeconds, animate: false);
    }

    void SelectPreset(int slot)
    {
        _presetSlot = slot;
        Settings.TimerPresetSlot = slot;
        ShowSetup(_presets[slot] * 60);
    }

    void TimerUnit_Picked(object? sender, EventArgs e)
    {
        if (sender is not ClockWheel wheel) return;
        bool seconds = wheel == TimerSecondsWheel;
        if (_timerEditingSeconds == seconds) return;
        _timerWheelRemainder = 0;
        _timerEditingSeconds = seconds;
        PositionClockUnit(TimerTimeUnits, wheel, TimerUnitIndicator, TimerUnitMove, animate: true);
    }

    void TimerTimeUnits_SizeChanged(object sender, SizeChangedEventArgs e) =>
        PositionClockUnit(TimerTimeUnits, _timerEditingSeconds ? TimerSecondsWheel : TimerMinutesWheel,
            TimerUnitIndicator, TimerUnitMove, animate: false);

    void ChangeSetup(int delta) => ShowSetup(_setupDurationSeconds + delta * (_timerEditingSeconds ? 1 : 60));

    void AdjustTimerWheel(int delta)
    {
        TimeSpan now = _clock.Elapsed;
        if (now - _lastTimerWheel > TimeSpan.FromMilliseconds(350)
            || Math.Sign(delta) != Math.Sign(_timerWheelRemainder)) _timerWheelRemainder = 0;
        _lastTimerWheel = now;
        _timerWheelRemainder += delta;
        int steps = _timerWheelRemainder / WheelDelta;
        _timerWheelRemainder %= WheelDelta;
        if (steps != 0) ChangeSetup(steps);
    }

    void TimerRow_Click(object sender, RoutedEventArgs e) => ShowPanel(Settings.LastClockTab switch
    {
        0 => Panel.ClockAlarm,
        2 => Panel.ClockStopwatch,
        _ => _countdown.IsActive ? Panel.Timer : Panel.TimerSet,
    });

    void TimerLess_Click(object sender, RoutedEventArgs e) => ChangeSetup(-1);

    void TimerMore_Click(object sender, RoutedEventArgs e) => ChangeSetup(1);

    void TimerPreset_Click(object sender, RoutedEventArgs e) => SelectPreset(int.Parse((string)((Button)sender).Tag));

    void TimerStart_MouseEnter(object sender, MouseEventArgs e) => AnimateTimerStartHover((Button)sender, true);

    void TimerStart_MouseLeave(object sender, MouseEventArgs e) => AnimateTimerStartHover((Button)sender, false);

    static void AnimateTimerStartHover(Button button, bool hovered)
    {
        if (button.Template.FindName("Surface", button) is not FrameworkElement surface
            || button.Template.FindName("Shine", button) is not Border shine) return;

        var scale = surface.RenderTransform as ScaleTransform;
        if (scale == null) surface.RenderTransform = scale = new ScaleTransform();
        double opacity = hovered ? 0.055 : 0;
        if (!SystemParameters.ClientAreaAnimation)
        {
            scale.AnimateScale(null);
            shine.BeginAnimation(OpacityProperty, null);
            shine.Opacity = opacity;
            return;
        }

        var duration = Ms(hovered ? 220 : 240);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        scale.AnimateScale(new DoubleAnimation(scale.ScaleX, hovered ? 1.025 : 1, duration) { EasingFunction = ease });
        shine.BeginAnimation(OpacityProperty,
            new DoubleAnimation(shine.Opacity, opacity, duration) { EasingFunction = ease });
    }

    void TimerStart_Click(object sender, RoutedEventArgs e)
    {
        Settings.TimerLastSeconds = _setupDurationSeconds;
        StartTimer(TimeSpan.FromSeconds(_setupDurationSeconds));
    }

    void TimerToggle_Click(object sender, RoutedEventArgs e)
    {
        _countdown.Toggle();
        SyncTimer();
    }

    void TimerCancel_Click(object sender, RoutedEventArgs e)
    {
        StopTimer();
        ShowPanel(Panel.None);
        UpdateTargets();
    }

    void Bubble_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender == InlineClockRail) _inlineClockHovered = true;
        else _bubbleHovered = true;
        UpdateTargets();
    }

    void Bubble_MouseLeave(object sender, MouseEventArgs e)
    {
        if (sender == InlineClockRail) _inlineClockHovered = false;
        else _bubbleHovered = false;
        if (sender == _pressedBubble && _pressedBubble is { IsMouseCaptured: false })
            _pressedBubble = null;
        UpdateTargets();
    }

    void Bubble_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var rail = (Border)sender;
        e.Handled = true;
        Panel panel = BubblePointerPanel(rail, e.GetPosition(rail));
        if (panel == Panel.None) return;

        _pressedBubble = rail;
        _pressedBubblePanel = panel;
        _bubblePressPoint = rail.PointToScreen(e.GetPosition(rail));
        rail.CaptureMouse();
        UpdateTargets();
    }

    void Bubble_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border rail || _pressedBubble != rail) return;
        e.Handled = true;
        Panel panel = _pressedBubblePanel;
        Vector moved = rail.PointToScreen(e.GetPosition(rail)) - _bubblePressPoint;
        DpiScale dpi = VisualTreeHelper.GetDpi(rail);
        bool click = Math.Max(Math.Abs(moved.X) / dpi.DpiScaleX, Math.Abs(moved.Y) / dpi.DpiScaleY) <= DragThreshold
            || BubblePointerPanel(rail, e.GetPosition(rail)) == panel;
        _pressedBubble = null;
        if (rail.IsMouseCaptured) rail.ReleaseMouseCapture();
        if (!click)
        {
            UpdateTargets();
            return;
        }
        if (panel == Panel.Timer && !_countdown.IsActive) panel = Panel.TimerSet;
        SelectPanel(panel);
        UpdateView();
        UpdateTargets();
        _collapseTimeout.Start(LongCollapseDelay);
    }

    void Bubble_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (sender != _pressedBubble) return;
        _pressedBubble = null;
        UpdateTargets();
    }

    Panel BubblePointerPanel(Border rail, Point at)
    {
        if (!new Rect(rail.RenderSize).Contains(at)) return Panel.None;

        double width = rail.RenderSize.Width - rail.Padding.Left - rail.Padding.Right;
        if (width <= 0) return Panel.None;
        double x = Math.Clamp(at.X - rail.Padding.Left, 0, Math.BitDecrement(width));
        return rail == InlineClockRail ? InlineClockPanelAt(x) : BubblePanelAt(x);
    }
}
