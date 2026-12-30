using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    [Flags]
    enum ClockAlarmDays
    {
        Once = 0,
        Weekdays = 62,
        Daily = 127,
    }

    enum ClockAlarmPage { List, Editor, Repeat, Tone }

    sealed record ClockAlarm(Guid Id, TimeOnly Time, string Label, DateTimeOffset? Due,
        ClockAlarmDays Days = ClockAlarmDays.Once, AlarmTone Tone = AlarmTone.Default, bool DeleteAfter = false,
        DateTimeOffset? SnoozeOrigin = null)
    {
        public int SnoozesUsed { get; init; }
    }

    const int MaxClockAlarms = 20;
    const double ClockAlarmAlertSeconds = 30;

    sealed record ClockAlarmRow(Border Card, TextBlock Time, ToggleButton Button, Toggle Switch);
    readonly Dictionary<Guid, ClockAlarmRow> _alarmRows = [];
    List<ClockAlarm> _clockAlarms = [];
    ClockAlarm? _nextClockAlarm, _clockAlert;
    ClockAlarmPage _clockAlarmPage;
    bool _clockAlarmEditing => _clockAlarmPage != ClockAlarmPage.List;
    Guid? _editingAlarmId;
    ClockAlarmDays _draftAlarmDays;
    AlarmTone _draftAlarmTone;
    bool _draftDeleteAlarm;
    int _selectedClockTab = -1;
    ClockWheel? _alarmTimeUnit;

    void InitClockTools()
    {
        ReadAlarms();
        RefreshClockAlarmSchedule();
        RefreshClockStopwatch();
    }

    void WireAlarmPage()
    {
        ClockAlarmListPage.RenderTransform = CreateViewTransforms();
        ClockAlarmEditor.RenderTransform = CreateViewTransforms();
        EnableClockEdgeScroll(ClockAlarmList, ClockAlarmRows);
        EnableSmoothListScroll(ClockAlarmEditorScroll);
        Deactivated += (_, _) =>
        {
            if (_view == View.ClockAlarm && _textEntryOpen) SetTextEntry(false);
        };
        ClockAlarmRepeatPage.RenderTransform = CreateViewTransforms();
        ClockAlarmTonePage.RenderTransform = CreateViewTransforms();
    }

    void ReadAlarms()
    {
        try
        {
            _clockAlarms = JsonSerializer.Deserialize<List<ClockAlarm>>(Settings.ClockAlarms)?
                .Where(alarm => alarm is not null && alarm.Id != Guid.Empty && alarm.Label is not null)
                .DistinctBy(alarm => alarm.Id).Take(MaxClockAlarms)
                .Select(alarm => alarm with
                {
                    Days = alarm.Days & ClockAlarmDays.Daily,
                    Tone = Enum.IsDefined(alarm.Tone) ? alarm.Tone : AlarmTone.Default,
                    SnoozesUsed = alarm.SnoozeOrigin is null ? 0 : Math.Clamp(alarm.SnoozesUsed, 0, 10),
                }).ToList() ?? [];
        }
        catch (JsonException ex) { App.Log(ex); }
    }

    void EnableClockEdgeScroll(ScrollViewer viewer, RowList rows)
    {
        bool alarmList = LoadedPage(View.ClockAlarm) && viewer == ClockAlarmList;
        double fade = alarmList ? 0.08 : 0.11;
        Color edge = Color.FromArgb(alarmList ? (byte)72 : (byte)85, 0, 0, 0);
        var mask = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            GradientStops =
            {
                new GradientStop(edge, 0), new GradientStop(Colors.Black, fade),
                new GradientStop(Colors.Black, 1 - fade), new GradientStop(edge, 1),
            },
        };
        mask.Freeze();
        rows.MatchHighlightToRowWidth = true;
        viewer.OpacityMask = mask;
        EnableSmoothListScroll(viewer, ApplyEdges, alarmList ? null : AlignSettingsOffset);
        rows.SizeChanged += (_, _) => ApplyEdges();

        double AlignSettingsOffset(double offset, int direction)
        {
            double limit = viewer.ScrollableHeight;
            double viewport = viewer.ViewportHeight;
            if (direction == 0 || viewport <= 0) return offset;

            // Advance past any position that exposes less than half of a clipped row.
            // Every correction moves in the scroll direction to a row edge or midpoint.
            for (int attempt = 0; attempt < rows.Children.Count * 2 && offset > 0 && offset < limit; attempt++)
            {
                double next = offset;
                foreach (FrameworkElement row in rows.Children)
                {
                    if (row.Visibility == Visibility.Collapsed) continue;
                    double top = VisualTreeHelper.GetOffset(row).Y;
                    double bottom = top + row.ActualHeight;
                    double middle = top + row.ActualHeight / 2;
                    double lowerEdge = offset + viewport;
                    if (offset > middle + 0.01 && offset < bottom - 0.01)
                        next = direction > 0 ? Math.Max(next, bottom) : Math.Min(next, middle);
                    if (lowerEdge > top + 0.01 && lowerEdge < middle - 0.01)
                        next = direction > 0 ? Math.Max(next, middle - viewport) : Math.Min(next, top - viewport);
                }
                if (next == offset) break;
                offset = Math.Clamp(next, 0, limit);
            }
            return offset;
        }

        void ApplyEdges()
        {
            double offset = viewer.VerticalOffset;
            double viewport = viewer.ViewportHeight;
            foreach (FrameworkElement row in rows.Children)
            {
                if (row.Visibility == Visibility.Collapsed) continue;
                ScaleTransform size;
                if (row.RenderTransform is TransformGroup group && group.Children[0] is ScaleTransform cardScale)
                    size = cardScale;
                else if (row.RenderTransform is ScaleTransform rowScale)
                    size = rowScale;
                else
                {
                    row.RenderTransform = size = new ScaleTransform();
                    row.RenderTransformOrigin = new Point(0.5, 0.5);
                }
                double top = VisualTreeHelper.GetOffset(row).Y - offset;
                double bottom = top + row.ActualHeight;
                double clipped = top < viewport && bottom > 0
                    ? Math.Max(0, Math.Max(-top, bottom - viewport)) : 0;
                double progress = row.ActualHeight > 0 ? Math.Clamp(clipped / row.ActualHeight, 0, 1) : 0;
                size.ScaleX = 1 - (1 - LookEdgeScale) * Smooth(progress);
            }
            rows.RefreshHighlightBounds();
        }
    }

    void SyncClockNavigation(View target)
    {
        int nextTab = target switch
        {
            View.ClockAlarm => 0,
            View.TimerBig or View.TimerSet or View.ClockSettings => 1,
            View.ClockStopwatch => 2,
            _ => -1,
        };
        int previousTab = _selectedClockTab;
        if (nextTab == previousTab) return;

        PageIconEntrance.MarkManaged(TimerTabGlyphHost);
        _selectedClockTab = nextTab;
        if (nextTab >= 0 && target != View.ClockSettings && nextTab != Settings.LastClockTab)
            Settings.LastClockTab = nextTab;
        bool animate = SystemParameters.ClientAreaAnimation;
        if (nextTab < 0)
        {
            PageIconEntrance.Leave(TimerTabGlyphHost);
            ClockNavigation.IsHitTestVisible = false;
            if (!animate)
            {
                ClockNavigation.Visibility = Visibility.Collapsed;
                ClockNavigation.BeginAnimation(OpacityProperty, null);
                ClockNavigationShift.BeginAnimation(TranslateTransform.YProperty, null);
                ClockNavigation.Opacity = 0;
                return;
            }
            var fade = new DoubleAnimation(0, Ms(145));
            fade.Completed += (_, _) =>
            {
                if (_selectedClockTab < 0) ClockNavigation.Visibility = Visibility.Collapsed;
            };
            ClockNavigation.BeginAnimation(OpacityProperty, fade);
            ClockNavigationShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-9, Ms(165)));
            return;
        }

        SetClockChoiceButtons(ClockTabsRow, nextTab, IslandLocale.T("tool.selected", "Выбрано"));
        if (previousTab < 0)
        {
            bool fresh = ClockNavigation.Visibility != Visibility.Visible;
            double opacity = fresh ? 0 : ClockNavigation.Opacity;
            double shift = fresh ? -13 : ClockNavigationShift.Y;
            ClockNavigation.Visibility = Visibility.Visible;
            ClockNavigation.Opacity = 1;
            ClockNavigationShift.Y = 0;
            ClockNavigation.IsHitTestVisible = !animate;
            if (animate)
            {
                TimeSpan wait = fresh ? FadeInDelay + TimeSpan.FromMilliseconds(35) : TimeSpan.Zero;
                var fade = Delayed(opacity, 1, wait, TimeSpan.FromMilliseconds(205));
                fade.Completed += (_, _) =>
                {
                    if (_selectedClockTab >= 0) ClockNavigation.IsHitTestVisible = true;
                };
                ClockNavigation.BeginAnimation(OpacityProperty, fade);
                ClockNavigationShift.BeginAnimation(TranslateTransform.YProperty,
                    Delayed(shift, 0, wait, TimeSpan.FromMilliseconds(285), SlideEase));
            }
            else
            {
                ClockNavigation.BeginAnimation(OpacityProperty, null);
                ClockNavigationShift.BeginAnimation(TranslateTransform.YProperty, null);
            }
        }
        // This strip is shared by the Clock screens, not part of their regular
        // page subtree. Cue only the actual Timer glyph once it is presented.
        if (previousTab < 0 || nextTab == 1) PageIconEntrance.Present(TimerTabGlyphHost);
        PositionClockTab(animate && previousTab >= 0);
    }

    void ClockTabsRow_SizeChanged(object sender, SizeChangedEventArgs e) => PositionClockTab(animate: false);

    void PositionClockTab(bool animate) =>
        PositionClockChoice(ClockTabsRow, ClockTabIndicator, ClockTabMove, _selectedClockTab, animate);

    void SetClockChoiceButtons(RowList row, int selected, string selectedStatus)
    {
        for (int i = 0; i < row.Children.Count; i++)
        {
            var button = (Button)row.Children[i];
            bool active = i == selected;
            button.Foreground = active ? _orange : Brushes.White;
            RowList.SetSuppressHover(button, active);
            AutomationProperties.SetItemStatus(button, active ? selectedStatus : "");
        }
        if (row.IsMouseOver) row.FollowPointer();
    }

    static void PositionClockChoice(RowList row, Border indicator, TranslateTransform move, int selected, bool animate)
    {
        if (selected < 0 || row.ActualWidth <= 0) return;
        double cellWidth = row.ActualWidth / row.Children.Count;
        double inset = row.CellHighlightInset.GetValueOrDefault();
        indicator.Width = Math.Max(0, cellWidth - 2 * inset);
        MoveClockIndicator(move, selected * cellWidth + inset, animate, 300);
    }

    static void PositionClockUnit(Grid units, ClockWheel wheel, Border indicator, TranslateTransform move, bool animate)
    {
        if (wheel.ActualWidth <= 0 || units.ActualWidth <= 0) return;
        double center = wheel.TranslatePoint(new Point(wheel.ActualWidth / 2, 0), units).X;
        MoveClockIndicator(move, center - indicator.Width / 2, animate, 235);
    }

    static void MoveClockIndicator(TranslateTransform move, double to, bool animate, double milliseconds)
    {
        double from = move.X;
        move.X = to;
        move.BeginAnimation(TranslateTransform.XProperty, animate && SystemParameters.ClientAreaAnimation
            ? new DoubleAnimation(from, to, Ms(milliseconds)) { EasingFunction = SlideEase, FillBehavior = FillBehavior.Stop }
            : null);
    }

    void ClockTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tab }) return;
        e.Handled = true;
        if (tab == "Alarm" && _view == View.ClockAlarm && _clockAlarmEditing)
        {
            SetClockAlarmEditor(false);
            return;
        }
        ShowPanel(tab switch
        {
            "Alarm" => Panel.ClockAlarm,
            "Stopwatch" => Panel.ClockStopwatch,
            _ => _countdown.IsActive ? Panel.Timer : Panel.TimerSet,
        });
    }

    void ClockAlarmView_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !_clockAlarmEditing) return;
        ClockAlarmBack_Click(sender, e);
        e.Handled = true;
    }

    void ClockAlarmBack_Click(object sender, RoutedEventArgs e)
    {
        if (_clockAlarmPage is ClockAlarmPage.Repeat or ClockAlarmPage.Tone) SetClockAlarmPage(ClockAlarmPage.Editor);
        else if (_clockAlarmEditing) SetClockAlarmEditor(false);
        else MenuBack_Click(sender, e);
    }

    void ClockAlarmNew_Click(object sender, RoutedEventArgs e)
    {
        if (!_clockAlarmEditing && _clockAlarms.Count < MaxClockAlarms) OpenClockAlarmEditor(null);
    }

    void OpenClockAlarmEditor(ClockAlarm? alarm)
    {
        DateTime nextMinute = DateTime.Now.AddMinutes(1);
        TimeOnly time = alarm?.Time ?? new TimeOnly(nextMinute.Hour, nextMinute.Minute);
        AlarmHours.Value = time.Hour;
        AlarmMinutes.Value = time.Minute;
        AlarmSeconds.Value = time.Second;
        ClockAlarmUnit_Picked(AlarmMinutes, EventArgs.Empty);
        ClockAlarmLabel.Text = alarm?.Label ?? "";
        _editingAlarmId = alarm?.Id;
        _draftAlarmDays = alarm?.Days ?? ClockAlarmDays.Once;
        _draftAlarmTone = alarm?.Tone ?? AlarmTone.Default;
        _draftDeleteAlarm = alarm?.DeleteAfter ?? false;
        RefreshClockAlarmOptions(animate: false);
        ClockAlarmEditorScroll.ScrollToTop();
        SetClockAlarmPage(ClockAlarmPage.Editor);
    }

    void SetClockAlarmEditor(bool editing, bool animate = true) =>
        SetClockAlarmPage(editing ? ClockAlarmPage.Editor : ClockAlarmPage.List, animate);

    FrameworkElement AlarmPageView(ClockAlarmPage page) => page switch
    {
        ClockAlarmPage.Editor => ClockAlarmEditor,
        ClockAlarmPage.Repeat => ClockAlarmRepeatPage,
        ClockAlarmPage.Tone => ClockAlarmTonePage,
        _ => ClockAlarmListPage,
    };

    void UpdateAlarmHeaderLocale(ClockAlarmPage page)
    {
        ClockAlarmBack.Content = page switch
        {
            ClockAlarmPage.Editor => _editingAlarmId is null ? IslandLocale.T("xaml.addAlarm", "НОВЫЙ БУДИЛЬНИК").ToUpper(IslandLocale.Culture()) : IslandLocale.T("time.editAlarm", "ИЗМЕНИТЬ БУДИЛЬНИК").ToUpper(IslandLocale.Culture()),
            ClockAlarmPage.Repeat => IslandLocale.T("xaml.repeat", "ПОВТОР").ToUpper(IslandLocale.Culture()),
            ClockAlarmPage.Tone => IslandLocale.T("xaml.sound", "МЕЛОДИЯ").ToUpper(IslandLocale.Culture()),
            _ => IslandLocale.T("xaml.alarm", "БУДИЛЬНИК").ToUpper(IslandLocale.Culture()),
        };
        string save = _editingAlarmId is null ? IslandLocale.T("xaml.addAlarm", "Добавить будильник") : IslandLocale.T("xaml.save", "Сохранить изменения");
        AutomationProperties.SetName(ClockAlarmSave, save);
        ClockAlarmSave.ToolTip = save;
    }

    void SetClockAlarmPage(ClockAlarmPage page, bool animate = true)
    {
        ClockAlarmPage previous = _clockAlarmPage;
        if (page == previous && animate) return;
        _clockAlarmPage = page;
        if (page != ClockAlarmPage.Editor && _textEntryOpen) SetTextEntry(false);
        if (page == ClockAlarmPage.List) _editingAlarmId = null;
        if (_view == View.ClockAlarm) SyncAlarmKeyboard();
        UpdateAlarmHeaderLocale(page);
        ClockAlarmSave.Visibility = page == ClockAlarmPage.Editor ? Visibility.Visible : Visibility.Collapsed;
        ClockAlarmNew.Visibility = _clockAlarmEditing ? Visibility.Collapsed : Visibility.Visible;

        if (animate)
        {
            FrameworkElement focus = page switch
            {
                ClockAlarmPage.Editor when previous == ClockAlarmPage.Repeat => ClockAlarmRepeatButton,
                ClockAlarmPage.Editor when previous == ClockAlarmPage.Tone => ClockAlarmToneButton,
                ClockAlarmPage.Editor => AlarmHours,
                ClockAlarmPage.List => ClockAlarmNew.IsEnabled ? (FrameworkElement)ClockAlarmNew : ClockAlarmBack,
                _ => ClockAlarmBack,
            };
            FocusAlarmControl(focus, () => _view == View.ClockAlarm && _clockAlarmPage == page);
        }

        FrameworkElement outgoing = AlarmPageView(previous), incoming = AlarmPageView(page);
        if (!animate || !SystemParameters.ClientAreaAnimation)
        {
            foreach (ClockAlarmPage item in Enum.GetValues<ClockAlarmPage>())
                CollapseView(AlarmPageView(item));
            incoming.Opacity = 1;
            incoming.Visibility = Visibility.Visible;
            incoming.IsHitTestVisible = true;
            return;
        }

        foreach (ClockAlarmPage item in Enum.GetValues<ClockAlarmPage>())
        {
            FrameworkElement inactive = AlarmPageView(item);
            if (inactive != outgoing && inactive != incoming && inactive.Visibility == Visibility.Visible)
                CollapseView(inactive);
        }
        int direction = page > previous ? 1 : -1;
        if (outgoing.Visibility == Visibility.Visible)
            SlideOut(outgoing, direction, isCurrent: () => _clockAlarmPage == previous);
        SlideIn(incoming, direction);
    }

    void SyncAlarmKeyboard()
    {
        bool allow = _view == View.ClockAlarm || _view == View.ClockSettings;
        if (_textEntryOpen) return;

        Native.AllowKeyboardInput(_hwnd, allow);
        Focusable = allow;
        if (allow && !IsActive) Activate();
    }

    void FocusAlarmControl(FrameworkElement control, Func<bool> isCurrent)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (isCurrent() && control.IsVisible) control.Focus();
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    static string ClockAlarmRepeatLabel(ClockAlarmDays days) => days switch
    {
        ClockAlarmDays.Once => IslandLocale.T("xaml.once", "Однократно"),
        ClockAlarmDays.Daily => IslandLocale.T("xaml.daily", "Ежедневно"),
        ClockAlarmDays.Weekdays => IslandLocale.T("xaml.weekdays", "По будням"),
        _ => IslandLocale.T("time.workdaysCustom", "По дням"),
    };

    static string ClockAlarmToneLabel(AlarmTone tone) => tone switch
    {
        AlarmTone.Alternate => IslandLocale.T("xaml.tone2", "Сигнал 2"),
        AlarmTone.Soft => IslandLocale.T("xaml.tone3", "Сигнал 3"),
        AlarmTone.Silent => IslandLocale.T("xaml.silent", "Без звука"),
        _ => IslandLocale.T("xaml.default", "Стандартная"),
    };

    static ClockAlarmDays AlarmDaysOf(Button button) =>
        (ClockAlarmDays)int.Parse((string)button.Tag, CultureInfo.InvariantCulture);

    void RefreshClockAlarmOptions(bool animate)
    {
        ClockAlarmRepeatChoice.Text = ClockAlarmRepeatLabel(_draftAlarmDays);
        ClockAlarmToneChoice.Text = ClockAlarmToneLabel(_draftAlarmTone);
        ClockAlarmDeleteAfterRow.Visibility = _draftAlarmDays == ClockAlarmDays.Once ? Visibility.Visible : Visibility.Collapsed;
        ClockAlarmDeleteAfterRow.IsChecked = _draftDeleteAlarm;
        ClockAlarmDeleteAfterSwitch.Set(_draftDeleteAlarm, animate && SystemParameters.ClientAreaAnimation);
        AutomationProperties.SetName(ClockAlarmRepeatButton, IslandLocale.T("xaml.repeat", "Повтор") + ": " + ClockAlarmRepeatChoice.Text);
        AutomationProperties.SetName(ClockAlarmToneButton, IslandLocale.T("xaml.sound", "Мелодия") + ": " + ClockAlarmToneChoice.Text);
        foreach (Button button in ClockAlarmRepeatRows.Children)
            MarkAlarmOption(button, AlarmDaysOf(button) == _draftAlarmDays);
        foreach (Button button in ClockAlarmDaysRow.Children)
        {
            bool selected = (_draftAlarmDays & AlarmDaysOf(button)) != 0;
            MarkAlarmOption(button, selected);
            button.Background = selected ? AlarmDayOn : Brushes.Transparent;
        }
        foreach (Button button in ClockAlarmToneRows.Children)
            MarkAlarmOption(button, Enum.Parse<AlarmTone>((string)button.Tag) == _draftAlarmTone);
    }

    static readonly Brush AlarmDayOn = Shades.Frozen(new SolidColorBrush(Color.FromArgb(45, 255, 159, 10)));

    void MarkAlarmOption(Button button, bool selected)
    {
        button.Foreground = selected ? _orange : Brushes.White;
        AutomationProperties.SetItemStatus(button, selected ? IslandLocale.T("tool.selected", "Выбрано") : "");
    }

    void ClockAlarmOption_Click(object sender, RoutedEventArgs e) =>
        SetClockAlarmPage((string)((Button)sender).Tag == "Repeat" ? ClockAlarmPage.Repeat : ClockAlarmPage.Tone);

    void ClockAlarmRepeat_Click(object sender, RoutedEventArgs e)
    {
        _draftAlarmDays = AlarmDaysOf((Button)sender);
        RefreshClockAlarmOptions(animate: false);
    }

    void ClockAlarmDay_Click(object sender, RoutedEventArgs e)
    {
        _draftAlarmDays ^= AlarmDaysOf((Button)sender);
        RefreshClockAlarmOptions(animate: false);
    }

    void ClockAlarmTone_Click(object sender, RoutedEventArgs e)
    {
        _draftAlarmTone = Enum.Parse<AlarmTone>((string)((Button)sender).Tag);
        RefreshClockAlarmOptions(animate: false);
        SetClockAlarmPage(ClockAlarmPage.Editor);
    }

    void ClockAlarmDeleteAfter_Changed(object sender, RoutedEventArgs e)
    {
        bool enabled = ((ToggleButton)sender).IsChecked == true;
        if (_draftDeleteAlarm == enabled) return;
        _draftDeleteAlarm = enabled;
        RefreshClockAlarmOptions(animate: true);
    }

    void ClockAlarmUnit_Picked(object? sender, EventArgs e)
    {
        if (sender is not ClockWheel wheel || _alarmTimeUnit == wheel) return;
        bool animate = _alarmTimeUnit is not null;
        _alarmTimeUnit = wheel;
        PositionClockUnit(AlarmTimeUnits, wheel, AlarmUnitIndicator, AlarmUnitMove, animate);
    }

    void AlarmTimeUnits_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_alarmTimeUnit is { } wheel)
            PositionClockUnit(AlarmTimeUnits, wheel, AlarmUnitIndicator, AlarmUnitMove, animate: false);
    }

    void ClockAlarmStep_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string delta })
            _alarmTimeUnit?.Step(delta == "-1" ? -1 : 1);
    }

    void ClockAlarmInput_Click(object sender, MouseButtonEventArgs e)
    {
        if (!_textEntryOpen && sender is TextBox input)
        {
            e.Handled = true;
            SetTextEntry(true, input);
        }
    }

    void ClockAlarmInput_Focused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!_textEntryOpen && sender is TextBox input) SetTextEntry(true, input);
    }

    void ClockAlarmInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) AddClockAlarm();
        else if (e.Key == Key.Escape) SetClockAlarmEditor(false);
        else return;
        e.Handled = true;
    }

    void ClockAlarmAdd_Click(object sender, RoutedEventArgs e) => AddClockAlarm();

    void AddClockAlarm()
    {
        if (_clockAlarmPage != ClockAlarmPage.Editor) return;
        var existing = _editingAlarmId is { } id ? _clockAlarms.Find(alarm => alarm.Id == id) : null;
        if (existing is null && (_editingAlarmId is not null || _clockAlarms.Count >= MaxClockAlarms)) return;

        var time = new TimeOnly(AlarmHours.Value, AlarmMinutes.Value, AlarmSeconds.Value);
        var alarm = BuildClockAlarm(existing, time, ClockAlarmLabel.Text.Trim(), _draftAlarmDays,
            _draftAlarmTone, _draftDeleteAlarm, DateTimeOffset.Now);
        if (existing is null) _clockAlarms.Add(alarm);
        else _clockAlarms[_clockAlarms.IndexOf(existing)] = alarm;

        SaveClockAlarms();
        RefreshClockAlarmRows();
        SetClockAlarmEditor(false);
        AnimateClockRowIn(_alarmRows[alarm.Id].Card, Ms(85).TimeSpan);
    }

    static ClockAlarm BuildClockAlarm(ClockAlarm? existing, TimeOnly time, string label,
        ClockAlarmDays days, AlarmTone tone, bool deleteAfter, DateTimeOffset now)
    {
        bool unchangedSchedule = existing is not null && existing.Time == time && existing.Days == days;
        DateTimeOffset? due = existing is { Due: null } ? null
            : unchangedSchedule ? existing!.Due : NextClockAlarm(time, now, days);
        return new ClockAlarm(existing?.Id ?? Guid.NewGuid(), time, label, due, days, tone,
            days == ClockAlarmDays.Once && deleteAfter, unchangedSchedule ? existing!.SnoozeOrigin : null)
        {
            SnoozesUsed = unchangedSchedule ? existing!.SnoozesUsed : 0,
        };
    }

    static DateTimeOffset NextClockAlarm(TimeOnly time, DateTimeOffset now, ClockAlarmDays days,
        TimeZoneInfo? zone = null, DateOnly? earliestDay = null)
    {
        zone ??= TimeZoneInfo.Local;
        DateOnly date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        if (earliestDay is { } first && first > date) date = first;
        days &= ClockAlarmDays.Daily;
        for (;; date = date.AddDays(1))
        {
            if (days != ClockAlarmDays.Once && ((int)days & (1 << (int)date.DayOfWeek)) == 0) continue;
            DateTime wallTime = date.ToDateTime(time);
            while (zone.IsInvalidTime(wallTime)) wallTime = wallTime.AddMinutes(1);
            if (zone.IsAmbiguousTime(wallTime))
            {
                var offsets = zone.GetAmbiguousTimeOffsets(wallTime);
                DateTimeOffset earlier = new(wallTime, offsets.Max()), later = new(wallTime, offsets.Min());
                if (earlier > now) return earlier;
                if (later > now) return later;
                continue;
            }
            DateTimeOffset due = new(wallTime, zone.GetUtcOffset(wallTime));
            if (due > now) return due;
        }
    }

    static DateTimeOffset? NextClockAlarmAfterFire(ClockAlarm alarm, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        if (alarm.Days == ClockAlarmDays.Once) return null;
        zone ??= TimeZoneInfo.Local;
        var occurrence = alarm.SnoozeOrigin ?? alarm.Due ?? now;
        // The same calendar occurrence can have two offsets when clocks go back.
        var nextDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(occurrence, zone).DateTime).AddDays(1);
        return NextClockAlarm(alarm.Time, now, alarm.Days, zone, nextDay);
    }

    static string FormatClockAlarm(TimeOnly time) => ClockTimeText(time, seconds: time.Second != 0);

    void SaveClockAlarms()
    {
        Settings.ClockAlarms = JsonSerializer.Serialize(_clockAlarms);
        RefreshClockAlarmSchedule();
    }

    void RefreshClockAlarmSchedule()
    {
        _nextClockAlarm = _clockAlarms.Where(alarm => alarm.Due is not null).MinBy(alarm => alarm.Due);
        ArmClockAlarmWake();
        UpdateCompactAlarm();
        if (!LoadedPage(View.ClockAlarm)) return;
        ClockAlarmNew.IsEnabled = _clockAlarms.Count < MaxClockAlarms;
        ClockAlarmNew.Opacity = ClockAlarmNew.IsEnabled ? 1 : 0.42;
    }

    void RefreshClockAlarmRows()
    {
        RefreshClockAlarmSchedule();
        _alarmRows.Clear();
        ClockAlarmRows.Children.Clear();
        foreach (ClockAlarm alarm in _clockAlarms.OrderBy(alarm => alarm.Time))
            AddClockAlarmRow(alarm);
        UpdateAlarmEmptyState();
    }

    void AddClockAlarmRow(ClockAlarm alarm)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(29) });

        var copy = new StackPanel { Margin = new Thickness(0, 0, 67, 0), VerticalAlignment = VerticalAlignment.Center };
        string time = FormatClockAlarm(alarm.Time);
        var timeText = new TextBlock
        {
            Text = time, FontSize = 27, FontWeight = FontWeights.Medium,
            FontFamily = (FontFamily)FindResource("Display"),
        };
        Typography.SetNumeralAlignment(timeText, FontNumeralAlignment.Tabular);
        copy.Children.Add(timeText);
        string repeat = ClockAlarmRepeatLabel(alarm.Days);
        string caption = alarm.Label.Length == 0 ? repeat : alarm.Days == ClockAlarmDays.Once ? alarm.Label : $"{alarm.Label}, {repeat}";
        copy.Children.Add(new TextBlock { FlowDirection=LocaleTextFlow(), Language=LocaleXmlLanguage(), Text = caption,
            Foreground = _dim, FontSize = 12, Margin = new Thickness(0, -1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        var edit = new Button { Style = (Style)FindResource("ClockAlarmRowButton"), Height = 53, Content = copy };
        AutomationProperties.SetName(edit, IslandLocale.T("time.editAlarm", "Изменить будильник") + ": " + time + ", " + caption);
        edit.Click += (_, _) =>
        {
            if (_clockAlarms.Find(item => item.Id == alarm.Id) is { } current) OpenClockAlarmEditor(current);
        };
        Grid.SetColumnSpan(edit, row.ColumnDefinitions.Count);
        row.Children.Add(edit);

        var switchGlyph = new Toggle { Width = 39, Height = 21 };
        var toggle = new ToggleButton { Style = (Style)FindResource("ClockAlarmSwitch"), Content = switchGlyph };
        AutomationProperties.SetName(toggle, (IslandLocale.T("xaml.alarm", "БУДИЛЬНИК") + ": " + time + " " + alarm.Label).TrimEnd());
        toggle.Checked += ToggleFromRow;
        toggle.Unchecked += ToggleFromRow;

        void ToggleFromRow(object sender, RoutedEventArgs e)
        {
            if (_clockAlarms.Find(item => item.Id == alarm.Id) is { } current &&
                (current.Due is not null) != (toggle.IsChecked == true))
                ToggleClockAlarm(alarm.Id);
        }
        Grid.SetColumn(toggle, 1);
        row.Children.Add(toggle);

        var remove = new Button { Style = (Style)FindResource("ChipButton"), Width = 27, Height = 32,
            Margin = new Thickness(0), Background = Brushes.Transparent, Focusable = true,
            FocusVisualStyle = (Style)FindResource("AlarmFocusVisual"),
            Content = new Icon { Kind = Glyph.Cross, Width = 8, Height = 8, Fill = BrushResource("Faint") } };
        AutomationProperties.SetName(remove, IslandLocale.T("tool.delete", "Удалить") + ": " + time + ", " + caption);
        remove.Click += (_, _) => RemoveClockAlarm(alarm.Id);
        Grid.SetColumn(remove, 2);
        row.Children.Add(remove);

        var card = new Border
        {
            Height = 55, CornerRadius = new CornerRadius(12), Background = Shades.White(0.07),
            BorderBrush = Shades.White(0.075), BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 4), ClipToBounds = true, Child = row,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { new ScaleTransform(), new TranslateTransform() } },
        };
        RowList.SetHoverButton(card, edit);
        var visual = new ClockAlarmRow(card, timeText, toggle, switchGlyph);
        _alarmRows.Add(alarm.Id, visual);
        ApplyClockAlarmState(visual, alarm.Due is not null, animate: false);
        ClockAlarmRows.Children.Add(card);
    }

    void ApplyClockAlarmState(ClockAlarmRow row, bool enabled, bool animate)
    {
        row.Button.IsChecked = enabled;
        row.Time.Foreground = enabled ? Brushes.White : _dim;
        row.Switch.Set(enabled, animate && row.Card.IsVisible && SystemParameters.ClientAreaAnimation);
    }

    void ToggleClockAlarm(Guid id)
    {
        if (_clockAlarms.Find(alarm => alarm.Id == id) is not { } alarm) return;
        SetClockAlarmDue(id, alarm.Due is null ? NextClockAlarm(alarm.Time, DateTimeOffset.Now, alarm.Days) : null);
    }

    void SetClockAlarmDue(Guid id, DateTimeOffset? due, DateTimeOffset? snoozeOrigin = null, int snoozesUsed = 0)
    {
        int index = _clockAlarms.FindIndex(alarm => alarm.Id == id);
        if (index < 0) return;
        _clockAlarms[index] = _clockAlarms[index] with { Due = due, SnoozeOrigin = snoozeOrigin, SnoozesUsed = snoozesUsed };
        SaveClockAlarms();
        if (_alarmRows.TryGetValue(id, out var row)) ApplyClockAlarmState(row, due is not null, animate: true);
    }

    void RemoveClockAlarm(Guid id)
    {
        if (!_alarmRows.Remove(id, out var row)) return;
        _clockAlarmWarnings.Remove(id);
        _clockAlarms.RemoveAll(alarm => alarm.Id == id);
        SaveClockAlarms();
        Border card = row.Card;
        if (!card.IsVisible || !SystemParameters.ClientAreaAnimation)
        {
            Finish();
            return;
        }

        card.IsHitTestVisible = false;
        card.IsEnabled = false;
        var move = (TranslateTransform)((TransformGroup)card.RenderTransform).Children[1];
        double offscreen = Math.Max(ClockAlarmList.ActualWidth, card.ActualWidth) + 4;
        var exit = new DoubleAnimation(move.X, offscreen, Ms(225))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        exit.Completed += (_, _) => CollapseGap();
        move.BeginAnimation(TranslateTransform.XProperty, exit);

        void CollapseGap()
        {
            if (card.Parent != ClockAlarmRows) return;
            Duration duration = Ms(165);
            var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            card.BeginAnimation(OpacityProperty, null);
            card.Opacity = 0;
            card.BeginAnimation(MarginProperty, new ThicknessAnimation(card.Margin, new Thickness(0), duration) { EasingFunction = ease });
            var collapse = new DoubleAnimation(card.ActualHeight, 0, duration) { EasingFunction = ease };
            collapse.Completed += (_, _) => Finish();
            card.BeginAnimation(HeightProperty, collapse);
        }

        void Finish()
        {
            ClockAlarmRows.Children.Remove(card);
            UpdateAlarmEmptyState();
        }
    }

    void UpdateAlarmEmptyState()
    {
        ClockAlarmEmpty.Visibility = _alarmRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClockAlarmNew.IsEnabled = _alarmRows.Count < MaxClockAlarms;
    }

    static void AnimateClockRowIn(FrameworkElement row, TimeSpan delay = default)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        TranslateTransform shift;
        if (row.RenderTransform is TransformGroup group)
            shift = (TranslateTransform)group.Children[1];
        else
            row.RenderTransform = shift = new TranslateTransform();
        shift.BeginAnimation(TranslateTransform.YProperty, Delayed(7, 0, delay, Ms(250).TimeSpan, SlideEase));
        row.BeginAnimation(OpacityProperty, Delayed(0, 1, delay, Ms(180).TimeSpan));
    }

    void UpdateClockTools()
    {
        UpdateCompactStopwatch();
        if (_nextClockAlarm is not { Due: { } due } alarm || _ringing || _forcedView is not null || _pickingArea
            || due > DateTimeOffset.Now) return;

        SetClockAlarmDue(alarm.Id, NextClockAlarmAfterFire(alarm, DateTimeOffset.Now));
        _clockAlert = alarm;
        _ringing = true;
        _alarm.Ring(alarm.Tone, Settings.ClockAlarmFadeIn);
        EnqueueNotification(View.ClockAlarmAlert, ClockAlarmAlertSeconds, () =>
        {
            AlarmHeading.Text = alarm.Label.Length == 0 ? IslandLocale.T("xaml.alarm", "БУДИЛЬНИК").ToUpper(IslandLocale.Culture()) : IslandLocale.T("xaml.alarm", "БУДИЛЬНИК").ToUpper(IslandLocale.Culture()) + "  ·  " + FormatClockAlarm(alarm.Time);
            ClockAlarmAlertTitle.Text = alarm.Label.Length == 0
                ? FormatClockAlarm(alarm.Time)
                : alarm.Label;
            bool snoozable = CanSnoozeClockAlarm(alarm);
            ClockAlarmSnoozeButton.SetVisible(snoozable);
            ClockAlarmSnoozeButton.Content = IslandLocale.T("xaml.snoozeFor", "Отложить на") + ": " + TimeUnit("minute", Settings.ClockSnoozeMinutes);
            ClockAlarmAlertActions.Columns = snoozable ? 2 : 1;
            ClockAlertContent.InvalidateMeasure();
            ClockAlertContent.Measure(new Size(ClockAlarmAlertView.Width, double.PositiveInfinity));
            ClockAlarmAlertView.Height = Math.Max(106, Math.Ceiling(ClockAlertContent.DesiredSize.Height));
        }, "clock-alarm", force: true);
        UpdateTargets();
    }

    void ClockAlarmDismiss_Click(object sender, RoutedEventArgs e) => EndTransient();

    static bool CanSnoozeClockAlarm(ClockAlarm alarm) =>
        Settings.ClockSnoozeMinutes > 0 && alarm.SnoozesUsed < Settings.ClockSnoozeLimit;

    static ClockAlarm? SnoozedClockAlarm(ClockAlarm alarm, DateTimeOffset now) => CanSnoozeClockAlarm(alarm)
        ? alarm with { Due = now.AddMinutes(Settings.ClockSnoozeMinutes), SnoozeOrigin = alarm.SnoozeOrigin ?? alarm.Due,
            SnoozesUsed = alarm.SnoozesUsed + 1 }
        : null;

    void ClockAlarmSnooze_Click(object sender, RoutedEventArgs e) => SnoozeClockAlarm();

    void SnoozeClockAlarm()
    {
        if (_notificationLeaving || _clockAlert is not { } alarm
            || SnoozedClockAlarm(alarm, DateTimeOffset.Now) is not { } snoozed) return;
        SetClockAlarmDue(snoozed.Id, snoozed.Due, snoozed.SnoozeOrigin, snoozed.SnoozesUsed);
        EndTransient();
    }

    void FinishClockAlarmAlert()
    {
        ClockAlarm? finished = _clockAlert;
        _clockAlert = null;
        if (finished is { DeleteAfter: true, Days: ClockAlarmDays.Once }
            && _clockAlarms.Find(alarm => alarm.Id == finished.Id) is { Due: null })
            RemoveClockAlarm(finished.Id);
    }
}
