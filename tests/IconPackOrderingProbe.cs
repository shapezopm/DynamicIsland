using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland;

sealed partial class WindowProbe
{
    int PackOrderingProbe()
    {
        double y=0;
        bool pressed=false,captured=false,allowCapture=true;
        int grab=0,release=0;
        ModifierKeys mods=ModifierKeys.None;
        var list=new RowList();
        var font=IslandFonts.Text;
        surface=new Window
        {
            Title="Icon pack reorder • offscreen QA", Left=-15000,Top=-15000,
            ShowActivated=false,ShowInTaskbar=false, Width=330,Height=245,FontFamily=font
        };
        var scroll=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        surface.Content=scroll;
        foreach(var name in new[]{"Dynamic","Animated","Puffy"})
            list.Children.Add(new RadioButton
            {
                Tag=name,Content=name,Height=62,HorizontalContentAlignment=HorizontalAlignment.Center,
                GroupName="ReorderQA", IsChecked=name=="Dynamic"
            });
        var rows=list.Children.Cast<RadioButton>().ToArray();
        Settings.IconPackOrder="";
        var ordering=new PackOrdering(list,scroll,new PackOrdering.PointerInput(_=>y,
            ()=> {grab++; if(!allowCapture)return false; captured=true; return true;},
            ()=> {release++;captured=false;},()=>pressed,()=>mods));
        surface.Show();
        try
        {
            RenderFor(130);
            void Check(bool yes,string msg){if(!yes)throw new InvalidOperationException(msg); Console.WriteLine("OK "+msg);}
            string Order()=>string.Join(",",list.Children.Cast<RadioButton>().Select(r=>r.Tag));
            bool MouseButtonOn(UIElement source,RoutedEvent evt)
            {
                var e=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=evt};
                source.RaiseEvent(e);return e.Handled;
            }
            bool MoveOn(UIElement source,double next)
            {
                y=next;
                var e=new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.PreviewMouseMoveEvent};
                source.RaiseEvent(e);return e.Handled;
            }
            bool KeyOn(UIElement row,Key key)
            {
                var e=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(row)!,Environment.TickCount,key){RoutedEvent=Keyboard.PreviewKeyDownEvent};
                row.RaiseEvent(e);return e.Handled;
            }
            void Down(RadioButton row,double at)
            {
                pressed=true;y=at;
                Check(!MouseButtonOn(row,Mouse.PreviewMouseDownEvent),"whole-card down is not swallowed");
            }
            bool Up(UIElement element) {pressed=false;return MouseButtonOn(element,Mouse.PreviewMouseUpEvent);}
            string start=Order();
            Down(rows[1],87);
            Check(grab==0&&!MoveOn(rows[1],87+SystemParameters.MinimumVerticalDragDistance/2)&&!Up(rows[1]),
                "normal click and subthreshold jitter are not captured or suppressed");
            Check(start==Order()&&Settings.IconPackOrder=="","plain click doesn't reorder any pack");

            Down(rows[1],90);
            Check(MoveOn(rows[1],164)&&captured&&grab==1&&list.ForceCursor,"whole row initiates capture above native threshold");
            Check(Up(list)&&!captured&&release==1&&!list.ForceCursor&&rows[1].Opacity==1,
                "drag swallows click on release and returns pointer/visual ownership");
            Check(rows[0].IsChecked==true&&rows[1].IsChecked==false&&Order()=="Dynamic,Puffy,Animated"&&Settings.IconPackOrder==Order(),
                "drop changes native order and persists without changing selection");
            RenderFor(195);
            Check(((TranslateTransform)rows[1].RenderTransform).Y==0,"drop settles back to normal layout");

            mods=ModifierKeys.Control;
            Check(KeyOn(rows[1],Key.Up)&&Order()==start&&Settings.IconPackOrder==start,"actual Ctrl+Up route reorders and persists");
            Check(KeyOn(rows[1],Key.Down)&&Order()=="Dynamic,Puffy,Animated","actual Ctrl+Down route reorders");
            mods=ModifierKeys.None;
            string committed=Order();
            Down(rows[1],159);MoveOn(rows[1],76);
            Check(KeyOn(rows[1],Key.Escape)&&!captured&&!list.ForceCursor&&Order()==committed,"Escape abandons order and clears capture");
            pressed=false;

            Down(rows[2],92);MoveOn(rows[2],160);
            var lost=new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.LostMouseCaptureEvent};
            list.RaiseEvent(lost);
            Check(!captured&&Order()==committed,"routed capture loss cancels without committing");
            pressed=false;

            Down(rows[2],92);MoveOn(rows[2],160);
            list.IsHitTestVisible=false;
            Check(!captured&&Order()==committed&&!list.ForceCursor,"outgoing/back transition cancels before the page fades");
            list.IsHitTestVisible=true;
            pressed=false;

            Down(rows[2],92);MoveOn(rows[2],160);
            list.Visibility=Visibility.Collapsed;
            Check(!captured&&Order()==committed,"hide cancels a live drag");
            list.Visibility=Visibility.Visible; pressed=false; RenderFor(130);

            allowCapture=false;
            Down(rows[2],92);
            Check(MoveOn(rows[2],160)&&!captured&&!list.ForceCursor,"unavailable capture recovers cleanly");
            Up(rows[2]);
            allowCapture=true;

            scroll.ScrollToHome(); RenderFor(115);
            Down(rows[2],75);
            MoveOn(rows[2],scroll.ViewportHeight-1);
            RenderFor(195);
            Check(captured&&scroll.VerticalOffset>1,"dragging at the scroll edge scrolls the tall list");
            Check(KeyOn(rows[2],Key.Escape)&&!captured&&Order()==committed,"edge scroll cancellation preserves last settled order");
            pressed=false;
            return 0;
        }
        finally { surface.Close(); }
    }
}
