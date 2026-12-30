using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland;

public partial class MainWindow
{
    int DisplayNumber(int index) => _displays[index].Number > 0 ? _displays[index].Number : index+1;

    internal static Rect[] MapBounds(DisplayInfo[] screens) =>
        DisplayDiagram.Project(screens.Select(d => d.Bounds).ToArray());

    readonly Dictionary<string, Border> _displayMapMainPills = new();
    sealed record MapVisual(Button Button,Border Surface,TextBlock Number,Border? Ink);
    readonly Dictionary<(int Index,Role Kind),FrameworkElement> _mapGlyphs=new();
    readonly Dictionary<string,MapVisual> _mapVisuals=new();

    void ClearDisplayMap()
    {
        _cancelMapMove?.Invoke();
        _displayMapMainPills.Clear();
        _mapGlyphs.Clear();
        _mapVisuals.Clear();
        DisplayMap.Children.Clear();
    }

    void ToggleMapIsland(int index)
    {
        if((uint)index>=(uint)_displays.Length) return;
        string id=_displays[index].Id;
        SelectDisplayOnMap(index);
        bool changed=SetMonitorPresence(index,!IslandShown(index));
        SyncMapVisuals(true);
        if(_mapVisuals.TryGetValue(id,out var visual) && SystemParameters.ClientAreaAnimation)
            PulseMapCard(visual.Surface);
        if(changed && _displayMapMainPills.TryGetValue(id,out var pill) && pill.Child is Border ink)
            PulseMapCard(ink);
    }

    static void AnimateMapColor(SolidColorBrush brush,Color target,bool animate)
    {
        Color current=brush.Color;
        if(animate && Equals(brush.GetAnimationBaseValue(SolidColorBrush.ColorProperty),target)) return;
        brush.BeginAnimation(SolidColorBrush.ColorProperty,null);
        brush.Color=target;
        if(animate && current!=target) brush.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(current,target,Motion.Ms(170)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }

    static void PulseMapCard(Border card)
    {
        var zoom=card.RenderTransform as ScaleTransform;
        if(zoom==null || zoom.IsFrozen) card.RenderTransform=zoom=new ScaleTransform();
        card.RenderTransformOrigin=new Point(.5,.5);
        var current=zoom.ScaleX;
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        zoom.ScaleX=zoom.ScaleY=1;
        var motion=new DoubleAnimationUsingKeyFrames {FillBehavior=FillBehavior.Stop};
        motion.KeyFrames.Add(new LinearDoubleKeyFrame(current,KeyTime.FromTimeSpan(TimeSpan.Zero)));
        motion.KeyFrames.Add(new EasingDoubleKeyFrame(.965,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(85)),
            new CubicEase{EasingMode=EasingMode.EaseOut}));
        motion.KeyFrames.Add(new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(235)),
            new CubicEase{EasingMode=EasingMode.EaseOut}));
        zoom.AnimateScale(motion);
    }

    void SyncMapVisuals(bool animate)
    {
        int count=EnabledDisplayCount();
        for(int i=0;i<_displays.Length;i++)
        {
            var d=_displays[i];
            if(!_mapVisuals.TryGetValue(d.Id,out var v)) continue;
            bool selected=i==(_layoutIndex<0?_primaryIndex:_layoutIndex);
            bool enabled=IslandShown(i),locked=enabled && count==1;
            bool hover=v.Button.IsMouseOver || v.Button.IsKeyboardFocused;
            Color edge=Colors.White;
            edge.A=(byte)(selected?255:hover?180:enabled?112:78);
            Color fill=Colors.White;
            fill.A=(byte)(selected?38:hover?25:enabled?22:14);
            AnimateMapColor((SolidColorBrush)v.Surface.BorderBrush,edge,animate&&SystemParameters.ClientAreaAnimation);
            AnimateMapColor((SolidColorBrush)v.Surface.Background,fill,animate&&SystemParameters.ClientAreaAnimation);
            AnimateMapColor((SolidColorBrush)v.Number.Foreground,Color.FromArgb((byte)(selected||enabled?255:153),255,255,255),animate&&SystemParameters.ClientAreaAnimation);
            if(v.Ink!=null) AnimateMapColor((SolidColorBrush)v.Ink.Background,enabled?((SolidColorBrush)FindResource("Green")).Color:Colors.Gray,animate&&SystemParameters.ClientAreaAnimation);
            string action=locked ? IslandLocale.T("settings.lastScreen", "Последний включённый экран") : enabled ? IslandLocale.T("settings.hideIsland", "Скрыть остров") : IslandLocale.T("settings.showIsland", "Показать остров");
            string tip=DisplayCaption(i) + " · " + action + " · " + IslandLocale.T("settings.ctrlConfigure", "Ctrl + щелчок: настройки без переключения");
            if(v.Ink?.Parent is FrameworkElement token) token.ToolTip=tip;
            v.Button.ToolTip=tip+" · "+DiagramRotationLabel(d,Settings.DiagramRotation(d.Id));
            System.Windows.Automation.AutomationProperties.SetHelpText(v.Button,v.Button.ToolTip.ToString());
        }
    }

    void DrawDisplayMap()
    {
        bool restoreFocus=DisplayMap.IsKeyboardFocusWithin;
        ClearDisplayMap();
        SyncDisplayDiagramOptions();
        var boxes=DisplayDiagram.Project(DiagramBounds());
        var pager=(Button)FlexView.FindName("DisplayPageNext");
        pager.Visibility=_displays.Length>DisplayPageSize?Visibility.Visible:Visibility.Collapsed;
        pager.Content=$"{DisplayStart/DisplayPageSize+1}/{(_displays.Length+DisplayPageSize-1)/DisplayPageSize} ›";
        for (int n=DisplayStart;n<DisplayStart+boxes.Length;n++)
        {
            int index=n;
            var d=_displays[n];
            Rect box=boxes[n-DisplayStart];
            bool home=n==_primaryIndex;
            bool selected=n==(_layoutIndex<0 ? _primaryIndex : _layoutIndex);
            bool solo=boxes.Length==1;
            var contents=new Grid { ClipToBounds=true };
            var manual=Settings.DiagramRotation(d.Id);
            var rotation=manual ?? d.Rotation;
            if (rotation is { } angle && (angle!=DisplayRotation.Default || manual.HasValue) && box.Width>=22 && box.Height>=19)
                contents.Children.Add(RotationMark(angle, manual.HasValue));
            var card=new Border { Width=box.Width,Height=box.Height,CornerRadius=new CornerRadius(Math.Min(8,Math.Min(box.Width,box.Height)*.19)),
                BorderThickness=new Thickness(1),
                BorderBrush=new SolidColorBrush(Color.FromArgb((byte)(selected?255:78),255,255,255)),
                Background=new SolidColorBrush(Color.FromArgb((byte)(selected?38:14),255,255,255)),Child=contents };
            int dock=Settings.Dock(d.Id);
            var roles=EffectiveRoles(d);
            var active=Roles.Where(r=>r.Kind!=Role.Main).ToArray();
            bool main=IslandShown(n), marker=HasMapPill(box);
            double innerW=box.Width-2,innerH=box.Height-2;
            bool verticalDock=dock>=2;
            var metrics=MapPillMetrics(verticalDock?new Rect(0,0,box.Height,box.Width):box,solo);
            double mark=marker?metrics.Height+2*metrics.Inset:0;
            double top=dock==0?mark:0,foot=dock==1?mark:0,sideReserve=verticalDock?mark:0;
            double left=dock==2?sideReserve:0,right=dock==3?sideReserve:0;
            double numberSize=solo?32:Math.Clamp(box.Height*.24,10,21);
            double reserve=Math.Min(numberSize,Math.Max(10,(innerH-top-foot)*.33))/.73+3;
            var layout=DisplayActivityIconLayout.Plan(innerW-left-right-6,innerH-top-foot-reserve-3,active.Length,solo);
            double bottom=foot+(layout.IsVisible?layout.Height+3:0);
            double numberRoom=innerH-top-bottom-3;
            double font=Math.Max(1,Math.Min(Math.Min((innerW-left-right)*.68,numberRoom*.73),numberSize));
            var number=new TextBlock { Text=DisplayNumber(n).ToString(), FontSize=font,
                FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromArgb((byte)(selected?255:153),255,255,255)),HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(left,top,right,bottom),IsHitTestVisible=false };
            contents.Children.Add(number);
            Border? markerInk=null;
            if (marker)
            {
                int side=dock;
                bool vertical=side>=2;
                var (width,height,inset)=MapPillMetrics(vertical ? new Rect(0,0,box.Height,box.Width) : box,solo);
                var ink=new Border {Width=vertical?height:width,Height=vertical?width:height,CornerRadius=new CornerRadius(height/2),
                    Background=new SolidColorBrush(main?((SolidColorBrush)FindResource("Green")).Color:Colors.Gray)};
                markerInk=ink;
                var pill=new Border { Width=vertical?height+2*inset:width+4,Height=vertical?width+4:height+2*inset,
                    Background=Brushes.Transparent,Child=ink,Focusable=true,
                    VerticalAlignment=side==0?VerticalAlignment.Top:side==1?VerticalAlignment.Bottom:VerticalAlignment.Center,
                    HorizontalAlignment=side==2?HorizontalAlignment.Left:side==3?HorizontalAlignment.Right:HorizontalAlignment.Center };
                _displayMapMainPills[d.Id]=pill;
                contents.Children.Add(pill);
                Draggable(pill,index,home ? MainIslandLabel() : IslandLocale.T("settings.screenIsland", "Островок на экране"));
                pill.Cursor=Cursors.Hand;
                System.Windows.Automation.AutomationProperties.SetName(pill,IslandLocale.T("settings.island", "Остров") + " · " + DisplayNumber(n));
                pill.PreviewKeyDown+=(_,e)=>{
                    if(e.Key is not (Key.Space or Key.Enter)) return;
                    e.Handled=true;
                    if((Keyboard.Modifiers & ModifierKeys.Control)!=0) SelectDisplayOnMap(index);
                    else ToggleMapIsland(index);
                    _displayMapMainPills.GetValueOrDefault(d.Id)?.Focus();
                };
            }
            if (layout.IsVisible)
            {
                var icons=new System.Windows.Controls.Primitives.UniformGrid {
                    Columns=layout.Columns,Rows=layout.Rows,Width=layout.Width,Height=layout.Height,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,
                    Margin=new Thickness(left+3,0,right+3,foot+3),IsHitTestVisible=false,
                };
                foreach (var (role,name,icon) in active)
                {
                    var glyph=RoleSymbol(role,icon,layout.GlyphSize,Brushes.White);
                    _mapGlyphs[(n,role)]=glyph;
                    glyph.Opacity=(roles&role)!=0 ? 1 : .24;
                    icons.Children.Add(new Border { Width=layout.CellSize,Height=layout.CellSize,Child=glyph });
                }
                contents.Children.Add(icons);
            }
            string title=DisplayCaption(n) + " · " + DisplayResolution(d) + (home ? " · " + IslandLocale.T("settings.island", "Остров") : "");
            string description=DiagramRotationLabel(d,manual);
            if (boxes.Length>1) description+=" · " + IslandLocale.T("settings.dragDiagram", "Перетащите для перемещения на схеме");
            var button=new Button { Width=box.Width,Height=box.Height,Content=card,
                Style=(Style)FindResource("PlainButton"),HorizontalContentAlignment=HorizontalAlignment.Stretch,
                VerticalContentAlignment=VerticalAlignment.Stretch,ToolTip=title+" · "+description,Focusable=true,Cursor=Cursors.Hand };
            System.Windows.Automation.AutomationProperties.SetName(button,title);
            System.Windows.Automation.AutomationProperties.SetHelpText(button,description);
            button.MouseEnter+=(_,_)=>SyncMapVisuals(true);
            button.MouseLeave+=(_,_)=>SyncMapVisuals(true);
            button.IsKeyboardFocusedChanged+=(_,_)=>SyncMapVisuals(true);
            button.Click+=(_,_)=>{
                if((Keyboard.Modifiers & ModifierKeys.Control)!=0) SelectDisplayOnMap(index);
                else ToggleMapIsland(index);
            };
            button.PreviewKeyDown+=(_,e)=>{
                if((Keyboard.Modifiers & ModifierKeys.Control)!=0 && e.Key is Key.Enter or Key.Space)
                { e.Handled=true; SelectDisplayOnMap(index); }
            };
            _mapVisuals[d.Id]=new(button,card,number,markerInk);
            MakeDisplayCardMovable(button,index);
            Canvas.SetLeft(button,box.Left);
            Canvas.SetTop(button,box.Top);
            DisplayMap.Children.Add(button);
        }
        SyncMapVisuals(false);
        if (restoreFocus && _layoutIndex>=DisplayStart && _layoutIndex<DisplayStart+boxes.Length)
            ((Button)DisplayMap.Children[_layoutIndex-DisplayStart]).Focus();
    }

    static bool HasMapPill(Rect box) => box.Width>=19 && box.Height>=19;

    static (double Width,double Height,double Inset) MapPillMetrics(Rect box,bool solo)
    {
        double width=Math.Min(solo?50:36,box.Width*.39);
        double height=solo ? 8 : box.Height>=40 ? 7 : 3.5;
        double inset=solo ? 7 : box.Height>=40 ? 5 : 2;
        return (width,height,inset);
    }

    internal static int MapDrop(Rect[] boxes,Point point) => Array.FindIndex(boxes,b=>b.Contains(point));

    internal enum MapMarkerAction { Ignore,Cancel,Edit,Toggle,Move }
    internal static MapMarkerAction ResolveMapMarkerRelease(bool left,bool dragged,bool canMove,bool editOnly,bool inside,int target)
    {
        if(!left) return MapMarkerAction.Ignore;
        if(dragged) return canMove && target>=0 ? MapMarkerAction.Move : MapMarkerAction.Cancel;
        return !inside ? MapMarkerAction.Cancel : editOnly ? MapMarkerAction.Edit : MapMarkerAction.Toggle;
    }

    Action? _cancelMapMove;

    void Draggable(FrameworkElement token,int source,string name)
    {
        token.Tag=DisplayRoleDragToken;
        token.Cursor=Cursors.SizeAll;
        ToolTipService.SetInitialShowDelay(token,250);
        // Handle before the parent button captures the click.
        token.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler((_,down)=>{
            if (down.ChangedButton!=MouseButton.Left || _cancelMapMove!=null) return;
            down.Handled=true;
            var start=down.GetPosition(DisplayMap);
            bool editOnly=(Keyboard.Modifiers & ModifierKeys.Control)!=0;
            var boxes=DisplayDiagram.Project(DiagramBounds());
            var sides=_displays.Skip(DisplayStart).Take(DisplayPageSize).Select(d=>Settings.Dock(d.Id)).ToArray();
            var hint=new TextBlock { Foreground=Brushes.White,FontSize=11,FontWeight=FontWeights.SemiBold };
            var ghost=new Border { Background=Brushes.Black,BorderBrush=_dim,BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(10),Padding=new Thickness(8,3,8,3),Child=hint,IsHitTestVisible=false };
            var marker=new Border { Background=(Brush)FindResource("Green"),Height=6,CornerRadius=new CornerRadius(3),IsHitTestVisible=false };
            bool dragging=false;
            bool canMove=IslandShown(source) && boxes.Length>1 && !editOnly;
            if (!DisplayMap.CaptureMouse()) return;
            _cancelMapMove=Cancel;
            DisplayMap.MouseMove+=Move;
            DisplayMap.PreviewMouseUp+=Up;
            DisplayMap.LostMouseCapture+=Lost;
            DisplayMap.PreviewMouseRightButtonDown+=Right;
            void Lost(object s,MouseEventArgs e)=>Cancel();
            void Right(object s,MouseButtonEventArgs e) { e.Handled=true; Cancel(); }
            void Cancel()
            {
                _cancelMapMove=null;
                DisplayMap.MouseMove-=Move;
                DisplayMap.PreviewMouseUp-=Up;
                DisplayMap.LostMouseCapture-=Lost;
                DisplayMap.PreviewMouseRightButtonDown-=Right;
                if (DisplayMap.IsMouseCaptured) DisplayMap.ReleaseMouseCapture();
                DisplayMap.Children.Remove(ghost);
                DisplayMap.Children.Remove(marker);
            }
            void Move(object s,MouseEventArgs e)
            {
                Point p=e.GetPosition(DisplayMap);
                if (!dragging && (p-start).Length<5) return;
                if (!dragging)
                {
                    dragging=true;
                    if(canMove) { DisplayMap.Children.Add(marker); DisplayMap.Children.Add(ghost); }
                }
                if(!canMove) return;
                int target=MapDrop(boxes,p);
                marker.SetVisible(target>=0);
                if (target>=0)
                {
                    var box=boxes[target];
                    int side=sides[target];
                    bool vertical=side>=2;
                    var (width,height,inset)=MapPillMetrics(vertical?new Rect(0,0,box.Height,box.Width):box,boxes.Length==1);
                    marker.Width=vertical?height:width;
                    marker.Height=vertical?width:height;
                    Canvas.SetLeft(marker,side==2?box.Left+inset:side==3?box.Right-inset-height:box.Left+(box.Width-width)/2);
                    Canvas.SetTop(marker,side==0?box.Top+inset:side==1?box.Bottom-inset-height:box.Top+(box.Height-width)/2);
                }
                hint.Text=target < 0 ? IslandLocale.T("settings.cancel", "Отмена") : name + " · " + DisplayCaption(DisplayStart + target);
                ghost.Measure(new Size(DisplayDiagram.Width-4,60));
                Canvas.SetLeft(ghost,Math.Clamp(p.X-ghost.DesiredSize.Width/2,0,Math.Max(0,DisplayDiagram.Width-ghost.DesiredSize.Width)));
                Canvas.SetTop(ghost,p.Y>DisplayDiagram.Height-34 ? p.Y-30 : Math.Max(0,p.Y+10));
            }
            void Up(object s,MouseButtonEventArgs e)
            {
                if(e.ChangedButton!=MouseButton.Left) return;
                e.Handled=true;
                var point=e.GetPosition(DisplayMap);
                int target=MapDrop(boxes,point);
                var action=ResolveMapMarkerRelease(true,dragging||(point-start).Length>=5,canMove,editOnly,
                    token.InputHitTest(e.GetPosition(token))!=null,target);
                Cancel();
                if(action==MapMarkerAction.Edit) SelectDisplayOnMap(source);
                else if(action==MapMarkerAction.Toggle) ToggleMapIsland(source);
                else if(action==MapMarkerAction.Move) MoveOnMap(source,DisplayStart+target);
            }
        }));
    }

    void MoveOnMap(int source,int target)
    {
        if(source==target) return;
        MoveIslandBetweenDisplays(_displays[source].Id,_displays[target].Id);
        SelectDisplayOnMap(target);
        SyncMapVisuals(true);
    }

    readonly List<Window> _labels=[];
    void CloseLabels()
    {
        foreach (var label in _labels) label.Close();
        _labels.Clear();
    }

    async void Identify_Click(object sender,RoutedEventArgs e)
    {
        if (_labels.Count>0) return;
        try
        {
            for (int n=0;n<_displays.Length;n++)
            {
                var d=_displays[n];
                var label=new Window { Width=132,Height=82,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                    ShowActivated=false,ShowInTaskbar=false,AllowsTransparency=true,Topmost=true,Background=Brushes.Transparent,
                    Content=new Border { Background=new SolidColorBrush(Color.FromArgb(235,12,12,14)),CornerRadius=new CornerRadius(26),
                        BorderBrush=_dim,BorderThickness=new Thickness(1),Child=new TextBlock { Text=DisplayNumber(n).ToString(),
                            FontSize=44,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,
                            VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center } } };
                _labels.Add(label);
                double dpi=Native.ScaleAt(d.Center);
                Native.PlaceAt(new WindowInteropHelper(label).EnsureHandle(),d.Center,d.Center.Y-label.Height*dpi/2,label.Width,label.Height,dpi);
                label.Show();
                if (SystemParameters.ClientAreaAnimation) label.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,Motion.Ms(140)));
            }
            await Task.Delay(1800);
        }
        catch (Exception ex) { App.Log(ex); }
        finally { CloseLabels(); }
    }
}
