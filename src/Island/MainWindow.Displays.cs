using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland;

public partial class MainWindow
{
    internal Func<DisplayInfo[]> ReadDisplays { get; init; } = Native.Displays;
    DisplayInfo[] _displays = [];
    int _primaryIndex;
    const string Follow = "@active";
    DisplayInfo Home => _displays[_primaryIndex];

    double ScreenWidth { get; set; } = SystemParameters.PrimaryScreenWidth;

    void DisplaysChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (IsLoaded && !Dispatcher.HasShutdownStarted) CenterOnScreen();
    });

    void PlaceDisplays()
    {
        _cancelMapMove?.Invoke();
        var screens = ReadDisplays();
        if (screens.Length == 0) return;
        string? selected = _layoutIndex >= 0 && _view == View.Flex ? _displays[_layoutIndex].Id : null;
        if (selected == null) CloseScreenPicker();
        var last = _displays.Length > 0 ? Home.Id : "";
        _displays = screens;
        _primaryIndex = ChooseScreen(screens, Settings.Display, Native.ActiveMonitor(_hwnd), last);
        double dpi = Native.ScaleAt(Home.Center);
        ScreenWidth = Home.Bounds.Width / dpi;
        Native.PlaceAt(_hwnd, Home.IslandCenter(dpi), Home.Bounds.Top, Width, Height, dpi);
        RefreshFlex();
        RebuildScreens();
        if (selected != null)
        {
            int index=Array.FindIndex(screens,d=>d.Id==selected);
            EditLayout(index>=0 ? index : _primaryIndex);
        }
        if (IsLoaded && _view != View.Loading) UpdateView();
    }

    internal static int ChooseScreen(DisplayInfo[] screens, string preference, IntPtr active, string last)
    {
        int selected = preference == Follow && active != IntPtr.Zero
            ? Array.FindIndex(screens, d => d.Handle == active)
            : Array.FindIndex(screens, d => d.Id == (preference == Follow ? last : preference));
        return selected >= 0 ? selected : Math.Max(0, Array.FindIndex(screens, d => d.Primary));
    }

    void FollowWindow()
    {
        if (_movingRole != 0 || Settings.Display != Follow || _displays.Length < 2 || _panel != Panel.None || _hovered ||
            _bubbleHovered || _grab != Grab.None || EdgeZone.IsMouseOver || EdgeZone.IsMouseCaptured ||
            _dragOver || _draggingOut || _pickingArea) return;
        var active = Native.ActiveMonitor(_hwnd);
        if (active == IntPtr.Zero || active == Home.Handle) return;
        CenterOnScreen();
        CheckFullscreen();
    }

    void RefreshFlex()
    {
        if (!LoadedPage(View.Flex)) return;
        foreach (RadioButton button in FlexRows.Children.OfType<RadioButton>())
            button.IsChecked = (string)button.Tag == Settings.Mode.ToString();
        if (_displays.Length == 0) return;
        FlexDisplay.Text = Settings.Display == Follow ? "Активное окно" :
            Settings.Display == "" ? "Основной" : Home.Id == Settings.Display ? $"Экран {DisplayNumber(_primaryIndex)}" : "Основной · резерв";
        EveryScreen.Set(Settings.Everywhere,FlexView.IsVisible);
        ScreenDrag.Set(Settings.MoveIslands,FlexView.IsVisible);
        AutoHideSwitch.Set(Settings.AutoHide, FlexView.IsVisible);
    }

    void WorkMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string name } || !Enum.TryParse<IslandMode>(name, out var mode)
            || Settings.Mode == mode) return;
        Settings.Mode = mode;
        ApplyWorkMode();
    }

    void ApplyWorkMode()
    {
        if (Settings.GameMode)
        {
            _notifications.Clear();
            GlassSession.Stop();
        }
        SyncActivities();
        SyncBackdrop();
        SyncGlass(true);
        UpdatePointerLyric();
        RefreshFlex();
        UpdateView();
        UpdateTargets();
    }

    void AutoHide_Click(object sender, RoutedEventArgs e)
    {
        Settings.AutoHide = !Settings.AutoHide;
        RefreshFlex();
        UpdateTargets();
    }

    void SwitchMonitorPage(bool open)
    {
        SwitchSubpage(open ? ScreenPicker : FlexRows, open ? FlexRows : ScreenPicker, open, () =>
        {
            if (!open)
            {
                ScreenOptions.Children.Clear();
                DisplayMap.Children.Clear();
                FlexView.Height = 444;
                if (_view == View.Flex) UpdateTargets();
            }
        });
    }

    void CloseScreenPicker()
    {
        _cancelMapMove?.Invoke();
        _layoutIndex = -1;
        SwitchMonitorPage(false);
    }

    void ScreenPickerBack_Click(object sender, RoutedEventArgs e) => CloseScreenPicker();
    void Monitor_Click(object sender, RoutedEventArgs e) => PickScreen();

    void PickScreen()
    {
        if (_displays.Length == 0) return;
        FlexView.Height = 396;
        EditLayout(_primaryIndex);
        UpdateTargets();
        SwitchMonitorPage(true);
    }

    void SystemMonitor_Click(object sender, RoutedEventArgs e) => BindMonitor("");
    void FollowMonitor_Click(object sender, RoutedEventArgs e) => BindMonitor(Follow);
    void PinMonitor_Click(object sender, RoutedEventArgs e)
    {
        if (_layoutIndex >= 0) BindMonitor(_displays[_layoutIndex].Id);
    }

    void BindMonitor(string id)
    {
        if (Settings.Display == id) return;
        Settings.Display = id;
        Settings.SaveDisplay();
        CenterOnScreen();
        CheckFullscreen();
    }

    readonly DelayedAction _hideAtEdge;
    const double EdgeOpenDistance = 28;
    readonly Spring _edgeShown = new(0, 300, 30), _edgePull = new(0, 440, 26);
    Point _edgeStart;
    bool _atEdge, _edgeDragged;

    bool CanHide => Settings.AutoHide && !_hovered && !_bubbleHovered
        && _grab == Grab.None && _panel == Panel.None && _transientView == null && !_dragOver
        && !_draggingOut && !_pickingArea && !_ringing && _forcedView == null && _view != View.Loading;
    void RefreshMixer()
    {
        double old = MixerPage.Height;
        MixerPage.Refresh(_audio);
        if (old != MixerPage.Height && _view == View.Mixer) UpdateTargets();
    }

    void Mixer_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.Mixer);


    void HideAtEdge()
    {
        if (!CanHide) return;
        _atEdge = true;
        SyncEq();
        UpdateTargets();
    }

    void UpdateEdge()
    {
        bool wasHidden = _atEdge;
        if (!CanHide)
        {
            _hideAtEdge.Cancel();
            _atEdge = false;
        }
        else if (!_atEdge) _hideAtEdge.Schedule(TimeSpan.FromSeconds(2));

        if (wasHidden && !_atEdge) SyncEq();
        bool show = _atEdge && !_sentAway && !HiddenByFullscreen;
        Root.IsHitTestVisible = !_atEdge;
        if (!show && EdgeZone.IsMouseCaptured) EdgeZone.ReleaseMouseCapture();
        EdgeZone.IsHitTestVisible = show;
        _edgeShown.Target = show ? 1 : 0;
        if (_sentAway || HiddenByFullscreen) _edgeShown.Snap(0);
    }

    void PlaceEdge()
    {
        double shown = Math.Clamp(_edgeShown.Value, 0, 1);
        EdgeZone.SetVisible(shown > 0);
        if (shown == 0) return;
        double progress = Math.Clamp(_edgePull.Value / EdgeOpenDistance, 0, 1);
        EdgeMove.Y = _edgePull.Value - (1 - shown) * EdgeZone.Height;
        EdgeHandle.Width = 84 + 24 * progress;
        EdgeZone.Opacity = shown * (0.78 + 0.22 * progress);
    }

    void Edge_Down(object sender, MouseButtonEventArgs e)
    {
        if (!EdgeZone.CaptureMouse()) return;
        _edgeStart = e.GetPosition(this);
        _edgeDragged = false;
    }

    void Edge_Move(object sender, MouseEventArgs e)
    {
        if (!EdgeZone.IsMouseCaptured) return;
        Vector movement = e.GetPosition(this) - _edgeStart;
        _edgeDragged |= movement.Length >= DragThreshold;
        double down = Math.Max(0, movement.Y);
        _edgePull.Snap(down <= EdgeOpenDistance ? down : EdgeOpenDistance + RubberBand(down - EdgeOpenDistance, MaxPull));
        PlaceEdge();
    }

    void Edge_LostCapture(object sender, MouseEventArgs e)
    {
        _edgePull.Target = 0;
        StartShapeLoop();
    }

    void Edge_Up(object sender, MouseButtonEventArgs e)
    {
        if (!EdgeZone.IsMouseCaptured) return;
        Vector movement = e.GetPosition(this) - _edgeStart;
        EdgeZone.ReleaseMouseCapture();
        FinishEdgePull(movement, _edgeDragged);
    }

    internal void FinishEdgePull(Vector movement, bool dragged)
    {
        if (movement.Y >= EdgeOpenDistance) ShowPanel(Panel.Menu);
        else if (!dragged && movement.Length < DragThreshold)
        {
            _atEdge = false;
            SyncEq();
            UpdateTargets();
            if (_view == View.Media) UpdateLyric(true);
        }
    }
}
