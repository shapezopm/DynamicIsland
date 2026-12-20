using DynamicIsland;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Reflection;

static class DisplayProbe
{
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr info);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT point);
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int x,y; }
    static void Move(Point p)=>SetCursorPos((int)Math.Round(p.X),(int)Math.Round(p.Y));
    static IEnumerable<FrameworkElement> Tree(DependencyObject d)
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(d);i++)
        {
            var child=VisualTreeHelper.GetChild(d,i);
            if(child is FrameworkElement f)yield return f;
            foreach(var item in Tree(child))yield return item;
        }
    }

    internal static int Run()
    {
        var physical=Native.Displays()[0];
        var b=physical.Bounds;
        string id="Probe"+Guid.NewGuid().ToString("N");
        DisplayInfo[] pair=[
            new(id+"A",new Rect(b.X,b.Y,b.Width/2,b.Height),true){Number=1,Handle=physical.Handle},
            new(id+"B",new Rect(b.X+b.Width/2,b.Y,b.Width/2,b.Height),false){Number=2,Handle=physical.Handle}];
        var w=new MainWindow { ReadDisplays=()=>pair };
        var frame=new DispatcherFrame();
        int result=1;
        var original=Native.CursorPosition;
        w.Show();
        w.Dispatcher.InvokeAsync(async ()=>{
            try
            {
                await Task.Delay(1500);
                Move(new Point(pair[0].Center.X,b.Top+18));
                await Task.Delay(180);
                void Invoke(string name,params object[] args)=>typeof(MainWindow).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(w,args);
                Invoke("Screens_Click",w,new RoutedEventArgs());
                await Task.Delay(700);
                Invoke("PickScreen");
                await Task.Delay(800);
                var map=w.DisplayMap;
                async Task Drag(int source,int dest)
                {
                    if(!map.IsVisible || Native.Down(1))throw new Exception("Unavailable map");
                    var token=Tree(map.Children[source]).First(t=>t.ToolTip?.ToString()?.StartsWith("Часы ·")==true);
                    Point p=token.PointToScreen(new Point(token.ActualWidth/2,token.ActualHeight/2));
                    var box=MainWindow.MapBounds(pair)[dest];
                    Point q=map.PointToScreen(new Point(box.Left+box.Width*.5,box.Top+box.Height*.5));
                    Console.WriteLine($"Drag {p} -> {q}");
                    Move(p);
                    await Task.Delay(150);
                    if (WindowFromPoint(new POINT{x=(int)p.X,y=(int)p.Y})!=new WindowInteropHelper(w).Handle || !token.IsMouseOver)
                        throw new Exception("Map token not under cursor");
                    mouse_event(2,0,0,0,0);
                    try
                    {
                        await Task.Delay(120);
                        for(int n=1;n<=12;n++) {Move(p+(q-p)*(n/12d));await Task.Delay(28);}
                        Console.WriteLine($"Captured {map.IsMouseCaptured}");
                    }
                    finally {mouse_event(4,0,0,0,0);}
                    await Task.Delay(850);
                }
                Window? Clock()=>Application.Current.Windows.Cast<Window>().FirstOrDefault(t=>t.IsVisible && t.Title.EndsWith("· Часы"));
                await Drag(0,1);
                var clock=Clock()??throw new Exception("Missing clock");
                Point at=clock.PointToScreen(new Point(clock.ActualWidth/2,clock.ActualHeight/2));
                Console.WriteLine($"Clock {at}, text={Tree(clock).OfType<TextBlock>().First().Text}, slot={Settings.Slot(pair[1].Id,16)}");
                if(!pair[1].Bounds.Contains(at) || (Settings.Layout(pair[1].Id)&16)==0)throw new Exception("Wrong display");
                await Drag(1,0);
                if(Clock()!=null || (Settings.Layout(pair[1].Id)&16)!=0)throw new Exception("Return failed");
                Console.WriteLine("OK real drag, satellite and return");
                result=0;
            }
            catch(Exception e){Console.WriteLine(e);}
            finally {Move(original);frame.Continue=false;}
        });
        Dispatcher.PushFrame(frame);
        w.Close();
        using var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\DynamicIsland",true);
        foreach(var d in pair)
            foreach(string k in new[]{"Layout."+d.Id,"HiddenRoles."+d.Id,"IslandSlot."+d.Id+".16"})key?.DeleteValue(k,false);
        return result;
    }
}
