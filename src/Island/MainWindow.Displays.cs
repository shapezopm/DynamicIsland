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
    // Explicit interaction may move the only full host. Enabled displays other
    // than the host keep compact replicas. No persistent routing choice.
    string? _hostDisplayId;
    bool _hostForActivity;
    int SystemPrimaryIndex => ChooseScreen(_displays);
    DisplayInfo Home => _displays[_primaryIndex];

    double ScreenWidth { get; set; } = SystemParameters.PrimaryScreenWidth;
    double ScreenHeight { get; set; } = SystemParameters.PrimaryScreenHeight;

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
        _displays = screens;
        Settings.InitializeMonitorVisibility(screens);
        _primaryIndex=FirstEnabledDisplay();
        int requested=Array.FindIndex(screens,d=>d.Id==_hostDisplayId);
        if(requested>=0 && (IslandShown(requested)||_hostForActivity)) _primaryIndex=requested;
        else { _hostDisplayId=null; _hostForActivity=false; }
        double dpi = Native.ScaleAt(Home.Center);
        ScreenWidth = Home.Bounds.Width / dpi;
        PlaceDock(Home,dpi);
        RefreshFlex();
        RebuildScreens();
        if (selected != null)
        {
            int index=Array.FindIndex(screens,d=>d.Id==selected);
            EditLayout(index>=0 ? index : _primaryIndex);
        }
        if (IsLoaded && _view != View.Loading) UpdateView();
    }

    internal static int ChooseScreen(DisplayInfo[] screens) =>
        Math.Max(0,Array.FindIndex(screens,d=>d.Primary));

    void OpenOnMonitor(string id,Panel panel)
    {
        int n=Array.FindIndex(_displays,d=>d.Id==id);
        if(n<0) return;
        _hostDisplayId=id;
        _hostForActivity=!IslandShown(n);
        CenterOnScreen();
        CheckFullscreen();
        ShowPanel(panel);
    }

    void ReturnAfterActivityVisit()
    {
        if(!_hostForActivity) return;
        _hostForActivity=false;
        _hostDisplayId=null;
        CenterOnScreen();
        CheckFullscreen();
    }

    void RefreshFlex()
    {
        if (!LoadedPage(View.Flex)) return;
        foreach (RadioButton button in FlexRows.Children.OfType<RadioButton>())
            button.IsChecked = (string)button.Tag == Settings.Mode.ToString();
        if (_displays.Length == 0) return;
        int shown=Enumerable.Range(0,_displays.Length).Count(IslandShown);
        SetSettingsValue(FlexDisplay, shown == 1 ? DisplayCaption(FirstEnabledDisplay()) : IslandLocale.F("settings.screenCount", "Экранов: {0}", shown), 100);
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
        RefreshSmartShelf();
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

    bool _monitorPickerOpen;

    void SwitchMonitorPage(bool open)
    {
        if (_monitorPickerOpen == open) return;
        _monitorPickerOpen = open;
        UpdateMonitorPageHeight();
        SwitchMonitorSubpage(open ? ScreenPicker : FlexRows, open ? FlexRows : ScreenPicker, open, () =>
        {
            if (!open)
            {
                ScreenOptions.Children.Clear();
                ClearDisplayMap();
            }
        });
    }

    void UpdateMonitorPageHeight()
    {
        // Keep 120 DIP for both activity rows while either ruler occupies its reserved slot.
        FlexView.Height = _monitorPickerOpen ? 488 : 429;
        if (_view == View.Flex) UpdateTargets();
    }

    void CloseScreenPicker()
    {
        _cancelMapMove?.Invoke();
        _layoutIndex = -1;
        SwitchMonitorPage(false);
    }

    void ScreenPickerBack_Click(object sender, RoutedEventArgs e)
    {
        CloseScreenPicker();
    }
    void Monitor_Click(object sender, RoutedEventArgs e) => PickScreen();

    void PickScreen()
    {
        if (_displays.Length == 0) return;
        if(!_monitorPickerOpen) _displayDiagramInlineOpen=false;
        EditLayout(_primaryIndex);
        SwitchMonitorPage(true);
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
        bool hidden = HiddenByFullscreen && !_ringing;
        Root.IsHitTestVisible = !_atEdge && !_sentAway && !hidden;
        Native.IgnoreFullscreenClicks(_hwnd,hidden);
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
        Vector movement = DockOrientation.ToLocal(e.GetPosition(this) - _edgeStart,_dockSide,false);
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
        Vector movement = DockOrientation.ToLocal(e.GetPosition(this) - _edgeStart,_dockSide,false);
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
