using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland;

public partial class MainWindow
{
    static readonly object DisplayRoleDragToken = new();
    static readonly Brush DiagramInk = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255));
    static readonly Brush DiagramManualInk = new SolidColorBrush(Color.FromRgb(137, 213, 167));
    bool _displayDiagramInlineOpen, _synchronizingDisplayDiagram;

    const int DisplayPageSize=6;
    int DisplayStart => Math.Max(0,_layoutIndex)/DisplayPageSize*DisplayPageSize;

    void DisplayPageNext_Click(object sender,RoutedEventArgs e)
    {
        int next=DisplayStart+DisplayPageSize;
        SelectDisplayOnMap(next<_displays.Length?next:0);
    }

    Rect[] DiagramBounds()
    {
        var items = _displays.Skip(DisplayStart).Take(DisplayPageSize).Select(d => (Display: d, Rotation: Settings.DiagramRotation(d.Id),
            Offset: _displays.Length > 1 ? Settings.DiagramOffset(d.Id) : default)).ToArray();
        Rect[] result = new Rect[items.Length];
        double typical=items.Select(x=>x.Display.Bounds).Select(b=>Math.Sqrt(b.Width*b.Width+b.Height*b.Height)).DefaultIfEmpty(2200).Average();
        var occupied = new List<Rect>(items.Length);
        double Diagonal(DisplayInfo d) => Settings.Inches(d.Id) is >0 and var manual ? manual : d.Inches;
        bool Resized(int i) => items.Length>1 && Diagonal(items[i].Display)>0;
        // Treat size overrides as moved geometry too. Reserve all unchanged
        // native rectangles before resolving a resize/rotation/move collision.
        foreach (int i in Enumerable.Range(0, items.Length).OrderBy(i => Resized(i) || items[i].Rotation.HasValue || items[i].Offset != default))
        {
            var item = items[i];
            var r = DisplayDiagram.Bounds(item.Display, item.Rotation, item.Offset);
            double diagonal = Diagonal(item.Display);
            bool resize = Resized(i);
            if (resize)
            {
                double target = typical*Math.Clamp(Math.Sqrt(diagonal/27),.75,1.35);
                double factor = target/Math.Sqrt(r.Width*r.Width+r.Height*r.Height);
                r = new Rect(r.X+r.Width*(1-factor)/2,r.Y+r.Height*(1-factor)/2,r.Width*factor,r.Height*factor);
            }
            if (item.Offset!=default && occupied.Count>0)
            {
                var rest=occupied.Aggregate(Rect.Union);
                double limit=Math.Min(r.Width,r.Height)*.20;
                r.X=Math.Clamp(r.X,rest.Left-r.Width-limit,rest.Right+limit);
                r.Y=Math.Clamp(r.Y,rest.Top-r.Height-limit,rest.Bottom+limit);
            }
            bool overridden = resize || item.Rotation.HasValue || item.Offset != default;
            result[i] = overridden ? DisplayDiagram.Place(r, occupied, 0) : r;
            occupied.Add(result[i]);
        }
        return result;
    }

    static string AngleText(DisplayRotation r) => $"{(int)r * 90}°";

    static string DiagramRotationLabel(DisplayInfo display, DisplayRotation? manual)
    {
        string mode = display.Rotation is { } system ? "Windows: " + AngleText(system) : IslandLocale.T("settings.windowsRotationUnknown", "Windows не сообщил поворот");
        return manual is { } angle ? IslandLocale.F("settings.diagramManual", "На схеме: {0} вручную · {1}", AngleText(angle), mode) : mode;
    }

    static Border RotationMark(DisplayRotation rotation, bool customized)
    {
        bool vertical = rotation is DisplayRotation.Counterclockwise90 or DisplayRotation.Counterclockwise270;
        return new Border
        {
            Tag = "DiagramUpperEdge",
            Width = vertical ? 2 : 11,
            Height = vertical ? 11 : 2,
            CornerRadius = new CornerRadius(1),
            Background = customized ? DiagramManualInk : DiagramInk,
            Margin = new Thickness(2),
            IsHitTestVisible = false,
            HorizontalAlignment = rotation switch
            {
                DisplayRotation.Counterclockwise90 => HorizontalAlignment.Left,
                DisplayRotation.Counterclockwise270 => HorizontalAlignment.Right,
                _ => HorizontalAlignment.Center
            },
            VerticalAlignment = rotation switch
            {
                DisplayRotation.Default => VerticalAlignment.Top,
                DisplayRotation.Inverted => VerticalAlignment.Bottom,
                _ => VerticalAlignment.Center
            }
        };
    }

    void SyncDisplayDiagramOptions()
    {
        if (FlexView.FindName("DisplayDiagramOptions") is not Button button) return;
        int selected = _layoutIndex < 0 ? _primaryIndex : _layoutIndex;
        if (selected < 0 || selected >= _displays.Length) return;
        var d = _displays[selected];
        var manual = Settings.DiagramRotation(d.Id);
        ((TextBlock)FlexView.FindName("RotationValue")).Text=manual is { } angle ? AngleText(angle) : IslandLocale.T("xaml.auto", "Авто");
        button.ToolTip = IslandLocale.T("xaml.diagramAngle", "Угол схемы") + " · " + DiagramRotationLabel(d, manual);
        AutomationProperties.SetItemStatus(button,_displayDiagramInlineOpen?IslandLocale.T("settings.selected", "Выбрано"):"");
        AutomationProperties.SetItemStatus((Button)FlexView.FindName("ScreenInches"),_displayDiagramInlineOpen?"":IslandLocale.T("settings.selected", "Выбрано"));
        if (!_displayDiagramInlineOpen) return;

        int choice=manual.HasValue ? (int)manual.Value+1 : 0;
        var group=(UniformGrid)FlexView.FindName("DisplayDiagramRotationChoices");
        _synchronizingDisplayDiagram=true;
        try
        {
            for (int i=0;i<group.Children.Count;i++)
                ((RadioButton)group.Children[i]).IsChecked=i==choice;
        }
        finally { _synchronizingDisplayDiagram=false; }
    }

    void DisplayDiagramOptions_Click(object sender,RoutedEventArgs e) => SetMonitorScaleMode(true);

    void DisplayDiagramInline_KeyDown(object sender,KeyEventArgs e)
    {
        if(e.Key!=Key.Escape) return;
        if(_cancelMapMove is { } stopMove) stopMove();
        else if(Mouse.Captured is MonitorRuler ruler) ruler.ReleaseMouseCapture();
        else CloseScreenPicker();
        e.Handled=true;
    }

    void DisplayDiagramRotation_Changed(object sender,RoutedEventArgs e)
    {
        if (_synchronizingDisplayDiagram || !_displayDiagramInlineOpen || _layoutIndex<0 || _layoutIndex>=_displays.Length ||
            sender is not RadioButton { Tag:string tag } || !int.TryParse(tag,out int value) || value is < -1 or > 3) return;
        var id=_displays[_layoutIndex].Id;
        DisplayRotation? angle=value<0 ? null : (DisplayRotation)value;
        if (Settings.DiagramRotation(id)==angle) return;
        Settings.DiagramRotation(id,angle);
        DrawDisplayMap();
    }

    void SelectDisplayOnMap(int index)
    {
        if (_layoutIndex == index) return;
        bool redraw=index/DisplayPageSize!=DisplayStart/DisplayPageSize;
        EditLayout(index,redraw);
        SyncMapVisuals(true);
        if (SystemParameters.ClientAreaAnimation)
            ScreenOptions.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(.55, 1, Motion.Ms(125)));
    }

    void MakeDisplayCardMovable(Button card, int index)
    {
        if (Math.Min(DisplayPageSize,_displays.Length-DisplayStart)<2) return;
        DiagramKeys(card, index);
        card.PreviewMouseDown += (_, down) =>
        {
            if (down.ChangedButton != MouseButton.Left || _cancelMapMove != null) return;
            for (var hit = down.OriginalSource as DependencyObject; hit != null && hit != card;
                 hit = hit is Visual ? VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit))
                if (hit is FrameworkElement element && ReferenceEquals(element.Tag, DisplayRoleDragToken)) return;

            var map = DisplayMap;
            var start = down.GetPosition(map);
            bool editOnly=(Keyboard.Modifiers & ModifierKeys.Control)!=0;
            var baseline = DiagramBounds();
            var boxes = DisplayDiagram.Project(baseline);
            var cards = map.Children.OfType<Button>().ToArray();
            if (cards.Length != boxes.Length || !map.CaptureMouse()) return;
            down.Handled = true;
            card.Focus();
            System.Windows.Controls.Panel.SetZIndex(card, 2);

            bool moved = false;
            int local=index-DisplayStart;
            Rect last = baseline[local];
            _cancelMapMove = Cancel;
            map.MouseMove += Move;
            map.PreviewMouseUp += Up;
            map.PreviewMouseRightButtonDown += Right;
            map.LostMouseCapture += Lost;

            void UpdatePreview(Point position)
            {
                Vector delta = position - start;
                if (!moved && Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                              Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                moved = true;
                last = MoveDiagramCard(baseline, local, delta);
                var preview = (Rect[])baseline.Clone();
                preview[local] = last;
                var arranged = DisplayDiagram.Project(preview);
                for (int i = 0; i < cards.Length; i++)
                {
                    Canvas.SetLeft(cards[i], arranged[i].Left);
                    Canvas.SetTop(cards[i], arranged[i].Top);
                    var scale = cards[i].RenderTransform as ScaleTransform;
                    if (scale == null || scale.IsFrozen) cards[i].RenderTransform = scale = new ScaleTransform();
                    scale.ScaleX = arranged[i].Width / boxes[i].Width;
                    scale.ScaleY = arranged[i].Height / boxes[i].Height;
                }
            }

            void Move(object sender, MouseEventArgs e) => UpdatePreview(e.GetPosition(map));
            void Lost(object sender, MouseEventArgs e) => Cancel();
            void Right(object sender, MouseButtonEventArgs e) { e.Handled = true; Cancel(); }
            void Cancel()
            {
                _cancelMapMove = null;
                map.MouseMove -= Move;
                map.PreviewMouseUp -= Up;
                map.PreviewMouseRightButtonDown -= Right;
                map.LostMouseCapture -= Lost;
                if (map.IsMouseCaptured) map.ReleaseMouseCapture();
                if (map.Children.Contains(card)) System.Windows.Controls.Panel.SetZIndex(card, 0);
                if (!moved) return;
                for (int i = 0; i < cards.Length; i++)
                {
                    Canvas.SetLeft(cards[i], boxes[i].Left);
                    Canvas.SetTop(cards[i], boxes[i].Top);
                    cards[i].ClearValue(RenderTransformProperty);
                }
            }
            void Up(object sender, MouseButtonEventArgs e)
            {
                if (e.ChangedButton != MouseButton.Left) return;
                e.Handled = true;
                UpdatePreview(e.GetPosition(map));
                Cancel();
                if(moved)
                {
                    if(last.Location!=baseline[local].Location) SaveDiagramPosition(index,last);
                    SelectDisplayOnMap(index);
                    DrawDisplayMap();
                    DisplayMap.Children.OfType<Button>().ElementAtOrDefault(local)?.Focus();
                }
                else if(card.InputHitTest(e.GetPosition(card))!=null)
                {
                    if(editOnly) SelectDisplayOnMap(index);
                    else ToggleMapIsland(index);
                }
            }
        };
    }

    internal static Rect MoveDiagramCard(Rect[] baseline, int index, Vector delta)
    {
        double scale = DisplayDiagram.Scale(baseline.Aggregate(Rect.Union));
        var desired = baseline[index];
        desired.Offset(delta / scale);
        if (baseline.Length>1)
        {
            var rest=baseline.Where((_,i)=>i!=index).Aggregate(Rect.Union);
            double limit=Math.Min(desired.Width,desired.Height)*.20;
            desired.X=Math.Clamp(desired.X,rest.Left-desired.Width-limit,rest.Right+limit);
            desired.Y=Math.Clamp(desired.Y,rest.Top-desired.Height-limit,rest.Bottom+limit);
        }
        return DisplayDiagram.Place(desired, baseline.Where((_, i) => i != index), 8 / scale);
    }

    void SaveDiagramPosition(int index, Rect destination)
    {
        var d = _displays[index];
        // Bounds swaps width/height around the same top-left for quarter-turn
        // rotations. Only the subsequent diagonal resize keeps its center.
        var rotated = DisplayDiagram.Bounds(d,Settings.DiagramRotation(d.Id),default);
        Settings.DiagramOffset(d.Id, destination.TopLeft - rotated.TopLeft +
            new Vector((destination.Width-rotated.Width)/2,(destination.Height-rotated.Height)/2));
    }

    void DiagramKeys(Button card, int index)
    {
        card.PreviewKeyDown += (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0) return;
            Vector direction = e.Key switch
            {
                Key.Left => new(-1, 0), Key.Up => new(0, -1), Key.Right => new(1, 0), Key.Down => new(0, 1), _ => default
            };
            if (direction == default) return;
            var baseline = DiagramBounds();
            int local=index-DisplayStart;
            var target = MoveDiagramCard(baseline,local,direction*18);
            e.Handled = true;
            if (target.Location == baseline[local].Location) return;
            SaveDiagramPosition(index, target);
            SelectDisplayOnMap(index);
            DrawDisplayMap();
            DisplayMap.Children.OfType<Button>().ElementAtOrDefault(local)?.Focus();
        };
    }
}
