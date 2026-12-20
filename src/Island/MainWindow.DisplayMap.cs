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

    internal static Rect[] MapBounds(DisplayInfo[] screens)
    {
        if (screens.Length==0) return [];
        var area=screens.Select(d=>d.Bounds).Aggregate(Rect.Union);
        double scale=Math.Min(300/area.Width,124/area.Height);
        return screens.Select(d=>new Rect(
            152+(d.Bounds.Left-area.Left-area.Width/2)*scale+2,
            64+(d.Bounds.Top-area.Top-area.Height/2)*scale+2,
            Math.Max(1,d.Bounds.Width*scale-4), Math.Max(1,d.Bounds.Height*scale-4))).ToArray();
    }

    void DrawDisplayMap()
    {
        DisplayMap.Children.Clear();
        var boxes=MapBounds(_displays);
        for (int n=0;n<boxes.Length;n++)
        {
            int index=n;
            var d=_displays[n];
            Rect box=boxes[n];
            bool home=n==_primaryIndex;
            bool selected=n==(_layoutIndex<0 ? _primaryIndex : _layoutIndex);
            var contents=new Grid();
            var card=new Border { Width=box.Width,Height=box.Height,CornerRadius=new CornerRadius(8), BorderThickness=new Thickness(selected?1.5:1),
                BorderBrush=selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(78,255,255,255)),
                Background=new SolidColorBrush(Color.FromArgb((byte)(selected?38:14),255,255,255)),Child=contents };
            var roles=EffectiveRoles(d);
            var active=Roles.Where(r=>r.Kind!=Role.Main && (roles&r.Kind)!=0).ToArray();
            bool main=(roles&Role.Main)!=0;
            var number=new TextBlock { Text=DisplayNumber(n).ToString(), FontSize=Math.Clamp(box.Height*.2,10,17),
                FontWeight=FontWeights.SemiBold,Foreground=selected?Brushes.White:_dim,HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,main?10:0,0,active.Length>0?Math.Min(30,box.Height*.4):0) };
            contents.Children.Add(number);
            if (main)
            {
                double width=Math.Min(36,box.Width*.39);
                var pill=new Border { Width=width,Height=7,Background=home?(Brush)FindResource("Green"):_dim,
                    CornerRadius=new CornerRadius(4),VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center,
                    Margin=new Thickness(0,5,0,0),RenderTransform=new TranslateTransform((d.Anchor-1)*Math.Max(0,(box.Width-width)/2-6),0) };
                contents.Children.Add(pill);
                Draggable(pill,index,Role.Main,home?"Основной остров":"Копия острова");
            }
            if (active.Length>0)
            {
                int columns=Math.Min(active.Length,Math.Max(1,(int)((box.Width-6)/17)));
                var icons=new System.Windows.Controls.Primitives.UniformGrid { Columns=columns,Width=columns*18 };
                foreach (var (role,name,icon) in active.OrderBy(r=>SlotOf(d,r.Kind)))
                {
                    var glyph=RoleSymbol(role,icon,12,Brushes.White);
                    var token=new Border { Background=Brushes.Transparent,Height=18,Width=18,CornerRadius=new CornerRadius(5),Child=glyph };
                    token.MouseEnter+=(_,_)=>token.Background=new SolidColorBrush(Color.FromArgb(60,255,255,255));
                    token.MouseLeave+=(_,_)=>token.Background=Brushes.Transparent;
                    if (_slots.TryGetValue((d.Id,role),out int slot))
                    {
                        var stack=new Grid();
                        token.Child=null;
                        stack.Children.Add(glyph);
                        stack.Children.Add(new Border { Background=_dim,Width=5,Height=1.5,CornerRadius=new CornerRadius(1),
                            VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,
                            RenderTransform=new TranslateTransform((slot-1)*5,0) });
                        token.Child=stack;
                    }
                    icons.Children.Add(token);
                    Draggable(token,index,role,name);
                }
                contents.Children.Add(new Viewbox { Child=icons,StretchDirection=StretchDirection.DownOnly,
                    MaxHeight=box.Height*.43,Margin=new Thickness(3,0,3,3),VerticalAlignment=VerticalAlignment.Bottom });
            }
            string title=$"Экран {DisplayNumber(n)} · {d.Bounds.Width} × {d.Bounds.Height}"+(home?" · Остров":"");
            var button=new Button { Width=box.Width,Height=box.Height,Content=card,
                Style=(Style)FindResource("PlainButton"),HorizontalContentAlignment=HorizontalAlignment.Stretch,
                VerticalContentAlignment=VerticalAlignment.Stretch,ToolTip=title,Cursor=System.Windows.Input.Cursors.Hand };
            System.Windows.Automation.AutomationProperties.SetName(button,title);
            var normal=card.BorderBrush;
            button.MouseEnter+=(_,_)=>card.BorderBrush=Brushes.White;
            button.MouseLeave+=(_,_)=>card.BorderBrush=normal;
            button.Click+=(_,_)=>{
                if (_layoutIndex==index) return;
                EditLayout(index);
                if (SystemParameters.ClientAreaAnimation)
                    ScreenOptions.BeginAnimation(OpacityProperty,new DoubleAnimation(.55,1,Motion.Ms(125)));
            };
            Canvas.SetLeft(button,box.Left);
            Canvas.SetTop(button,box.Top);
            DisplayMap.Children.Add(button);
        }
    }

    internal static (int Screen,int Slot) MapDrop(Rect[] boxes,Point point)
    {
        for (int n=0;n<boxes.Length;n++)
            if (boxes[n].Contains(point))
                return (n,Math.Clamp((int)(3*(point.X-boxes[n].Left)/boxes[n].Width),0,2));
        return (-1,-1);
    }

    Action? _cancelMapMove;

    void Draggable(FrameworkElement token,int source,Role role,string name)
    {
        token.Cursor=Cursors.SizeAll;
        int slot=SlotOf(_displays[source],role);
        token.ToolTip=name+" · "+(slot==0?"слева":slot==1?"по центру":"справа")+" · перетащите на схеме";
        ToolTipService.SetInitialShowDelay(token,250);
        // Handle before the parent button captures the click.
        token.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler((_,down)=>{
            if (down.ChangedButton!=MouseButton.Left || _cancelMapMove!=null) return;
            down.Handled=true;
            var start=down.GetPosition(DisplayMap);
            var boxes=MapBounds(_displays);
            var hint=new TextBlock { Foreground=Brushes.White,FontSize=11,FontWeight=FontWeights.SemiBold };
            var ghost=new Border { Background=Brushes.Black,BorderBrush=_dim,BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(10),Padding=new Thickness(8,3,8,3),Child=hint,IsHitTestVisible=false };
            var marker=new Border { Background=(Brush)FindResource("Green"),Height=6,CornerRadius=new CornerRadius(3),IsHitTestVisible=false };
            bool dragging=false;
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
                if (!dragging) { dragging=true; DisplayMap.Children.Add(marker); DisplayMap.Children.Add(ghost); }
                var (target,slot)=MapDrop(boxes,p);
                marker.SetVisible(target>=0);
                if (target>=0)
                {
                    var box=boxes[target];
                    marker.Width=Math.Min(32,box.Width*.36);
                    Canvas.SetLeft(marker,box.Left+box.Width/2-marker.Width/2+(slot-1)*Math.Max(0,(box.Width-marker.Width)/2-6));
                    Canvas.SetTop(marker,box.Top+6);
                }
                hint.Text=target<0?"Отмена":name+" · "+DisplayNumber(target)+" · "+(slot==0?"слева":slot==1?"центр":"справа");
                ghost.Measure(new Size(300,60));
                Canvas.SetLeft(ghost,Math.Clamp(p.X-ghost.DesiredSize.Width/2,0,Math.Max(0,304-ghost.DesiredSize.Width)));
                Canvas.SetTop(ghost,p.Y>94?p.Y-30:Math.Max(0,p.Y+10));
            }
            void Up(object s,MouseButtonEventArgs e)
            {
                e.Handled=true;
                var (target,slot)=MapDrop(boxes,e.GetPosition(DisplayMap));
                Cancel();
                if (!dragging) { EditLayout(source); return; }
                if (target>=0) MoveOnMap(source,target,role,slot);
            }
        }));
    }

    void MoveOnMap(int source,int target,Role role,int slot)
    {
        var from=_displays[source];
        var to=_displays[target];
        if (role==Role.Main)
        {
            Settings.Anchor(to.Id,slot);
            if (source!=target && from==Home)
            {
                Settings.Display=to.Id;
                Settings.SaveDisplay();
            }
            else if (source!=target && !Settings.Everywhere)
            {
                AssignRole(from,role,false);
                if (to!=Home) AssignRole(to,role,true);
            }
        }
        else
        {
            if (source!=target) AssignRole(from,role,false,true);
            AssignRole(to,role,true);
            Settings.Slot(to.Id,(int)role,slot);
        }
        _layoutIndex=target;
        CenterOnScreen();
        CheckFullscreen();
        UpdateTargets();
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
