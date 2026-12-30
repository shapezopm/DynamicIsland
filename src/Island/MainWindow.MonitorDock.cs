using System.Windows.Input;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland;

public partial class MainWindow
{
    int _dockSide;
    bool _dockInverted;
    int DockAngle=>DockOrientation.Angle(_dockSide,_dockInverted);

    void PlaceDock(DisplayInfo d,double dpi)
    {
        _dockSide=Settings.Dock(d.Id);
        _dockInverted=Settings.DockInverted(d.Id);
        ScreenWidth=d.Bounds.Width/dpi;
        ScreenHeight=d.Bounds.Height/dpi;
        var center=d.Center;
        double top=d.Bounds.Top;
        if (_dockSide!=0)
        {
            Height=BufferHeight(HostHeight,LargestScale/100d);
            if (_dockSide==1) top=d.Bounds.Bottom-Height*dpi;
            else
            {
                center.X=_dockSide==2 ? d.Bounds.Left+Width*dpi/2 : d.Bounds.Right-Width*dpi/2;
                top=d.Center.Y-Height*dpi/2;
            }
        }
        Native.PlaceAt(_hwnd,center,top,Width,Height,dpi);
        StartShapeLoop();
    }

    void ApplyDock(Rect occupied,double scale,double size)
    {
        // Rotation remains cardinal in compact, medium, expanded and every
        // intermediate spring frame. Dock shift anchors the entire visible
        // composition (including a detached clock/record rail) inside the edge.
        var shift=DockOrientation.Place(_dockSide,_dockInverted,new Size(Width,Height),
            occupied,scale,size,RootMove.Y);
        DockTurn.Angle=DockAngle;
        DockShift.X=shift.X;
        DockShift.Y=shift.Y;

        var edge=DockOrientation.EdgeOrigin(_dockSide,new Size(Width,Height));
        EdgeTurn.Angle=DockOrientation.Angle(_dockSide,false);
        EdgeDockShift.X=edge.X-Width/2;
        EdgeDockShift.Y=edge.Y;
    }

    void SyncDockRotation(string id,bool animate)
    {
        bool inverted=Settings.DockInverted(id);
        var group=(UniformGrid)FlexView.FindName("DockRotationChoices");
        bool previous=_synchronizingMonitorControls;
        _synchronizingMonitorControls=true;
        try { ((RadioButton)group.Children[inverted?1:0]).IsChecked=true; }
        finally { _synchronizingMonitorControls=previous; }
        ((Segments)FlexView.FindName("DockRotationTrack")).Set(inverted?1:0,animate&&group.IsVisible&&SystemParameters.ClientAreaAnimation);
    }

    void DockRotation_Changed(object sender,RoutedEventArgs e)
    {
        if(_synchronizingMonitorControls || _layoutIndex<0 || sender is not RadioButton {Tag:string value}) return;
        var d=_displays[_layoutIndex];
        bool inverted=value=="1";
        if(Settings.DockInverted(d.Id)==inverted) return;
        Settings.DockInverted(d.Id,inverted);
        SyncDockRotation(d.Id,true);
        if(_layoutIndex==_primaryIndex)
        {
            // Snap the angle to its exact cardinal orientation instead of
            // tweening through clipped, non-cardinal intermediate layouts.
            // Existing shape springs continue uninterrupted.
            PlaceDock(d,Native.ScaleAt(d.Center));
            FadeRootVisible(Math.Min(Root.Opacity,.82),175);
            _glass.Place();
        }
        RebuildScreens();
    }

    void SyncDock(DisplayInfo d)
    {
        int side=Settings.Dock(d.Id);
        var group=(UniformGrid)FlexView.FindName("DockChoices");
        _synchronizingMonitorControls=true;
        try { ((RadioButton)group.Children[side]).IsChecked=true; }
        finally { _synchronizingMonitorControls=false; }
        ((Segments)FlexView.FindName("DockTrack")).Set(side,group.IsVisible && SystemParameters.ClientAreaAnimation);
        SyncDockRotation(d.Id,false);
        ((TextBlock)FlexView.FindName("IdentifyNumber")).Text=DisplayNumber(_layoutIndex).ToString();
        int manual=Settings.Inches(d.Id);
        ((TextBlock)FlexView.FindName("SizeValue")).Text=manual>0 ? $"{manual}″" : IslandLocale.T("xaml.auto", "Авто");
    }

    void DockChecked(object sender,RoutedEventArgs e)
    {
        if (_synchronizingMonitorControls || _layoutIndex<0 || sender is not RadioButton {Tag:string tag}) return;
        var d=_displays[_layoutIndex];
        Settings.Dock(d.Id,int.Parse(tag));
        SyncDock(d);
        if (_layoutIndex==_primaryIndex) { PlaceDock(d,Native.ScaleAt(d.Center)); _glass.Place(); }
        RebuildScreens();
        DrawDisplayMap();
    }

    void InchesClick(object sender,RoutedEventArgs e) => SetMonitorScaleMode(false);

    void SetMonitorScaleMode(bool angle)
    {
        if((uint)_layoutIndex>=(uint)_displays.Length) return;
        bool changed=_displayDiagramInlineOpen!=angle;
        if(changed) _cancelMapMove?.Invoke();
        _displayDiagramInlineOpen=angle;
        var inches=(FrameworkElement)FlexView.FindName("InchesPanel");
        var rotation=(FrameworkElement)FlexView.FindName("DisplayDiagramInline");
        var track=(Segments)FlexView.FindName("ScaleModeTrack");
        track.Set(angle?1:0,changed && track.IsVisible && SystemParameters.ClientAreaAnimation);
        inches.SetVisible(!angle);
        rotation.SetVisible(angle);
        if(changed && SystemParameters.ClientAreaAnimation)
            (angle?rotation:inches).BeginAnimation(OpacityProperty,new DoubleAnimation(.55,1,Motion.Ms(140)) {FillBehavior=FillBehavior.Stop});
        FillSizes();
        SyncDisplayDiagramOptions();
    }

    static readonly int[] Sizes=[13,14,15,16,17,19,21,22,23,24,25,27,28,30,32,34,38,42,49,55];

    int SizeIndex()
    {
        var d=_displays[_layoutIndex];
        int manual=Settings.Inches(d.Id);
        double current=manual>0 ? manual : d.Inches>0 ? d.Inches : 24;
        return Array.IndexOf(Sizes,Sizes.MinBy(value=>Math.Abs(value-current)));
    }

    bool _syncSize;
    void FillSizes()
    {
        var group=(MonitorRuler)FlexView.FindName("InchesChoices");
        if(group.Children.Count==0)
            foreach(int value in Sizes)
            {
                var stop=new RadioButton { Style=(Style)ScreenPicker.FindResource("ScaleStop"), Content=value.ToString(), GroupName="MonitorDiagonalStop" };
                stop.Checked+=(_,_)=> { if(!_syncSize) ChooseSize(value); };
                group.Children.Add(stop);
            }
        for (int i = 0; i < group.Children.Count; i++)
            System.Windows.Automation.AutomationProperties.SetName(group.Children[i], IslandLocale.F("settings.inches", "Диагональ: {0}″", Sizes[i]));
        _syncSize=true;
        try
        {
            bool auto=Settings.Inches(_displays[_layoutIndex].Id)==0;
            var reset=(Button)FlexView.FindName("AutoInches");
            reset.Background=auto?(Brush)FindResource("ScaleAutoActive"):Brushes.Transparent;
            System.Windows.Automation.AutomationProperties.SetItemStatus(reset,auto ? IslandLocale.T("settings.selected", "Выбрано") : "");
            if(auto) group.SetHint(SizeIndex());
            else ((RadioButton)group.Children[SizeIndex()]).IsChecked=true;
        }
        finally { _syncSize=false; }
    }

    void ChooseSize(int value)
    {
        if(_displayDiagramInlineOpen || (uint)_layoutIndex>=(uint)_displays.Length) return;
        var d=_displays[_layoutIndex];
        if(Settings.Inches(d.Id)==value) return;
        Settings.Inches(d.Id,value);
        FillSizes();
        SyncDock(d);
        DrawDisplayMap();
    }

    void ResetInches(object sender,RoutedEventArgs e)
    {
        ChooseSize(0);
        FillSizes();
    }

    void ScaleWheel(object sender,MouseWheelEventArgs e)
    {
        if(_layoutIndex<0 || e.Delta==0) return;
        e.Handled=true;
        ((MonitorRuler)sender).Step(-Math.Sign(e.Delta));
    }

    void ScaleDown(object sender,MouseButtonEventArgs e)
    {
        var group=(MonitorRuler)sender;
        group.StartDrag(e.GetPosition(group).X);
        e.Handled=true;
    }

    void ScaleMove(object sender,MouseEventArgs e)
    {
        var group=(MonitorRuler)sender;
        if(group.IsMouseCaptured) group.Drag(e.GetPosition(group).X);
    }

    void ScaleUp(object sender,MouseButtonEventArgs e)
    {
        var group=(MonitorRuler)sender;
        group.EndDrag(e.GetPosition(group).X);
        e.Handled=true;
    }

}
