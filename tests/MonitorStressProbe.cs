using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using DynamicIsland;

internal static class MonitorStressProbe
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process,int flag);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    static void Pump(int ms)
    {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(ms)};
        timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
        timer.Start(); Dispatcher.PushFrame(frame);
    }
    static bool Clear(Rect a,Rect b,double tolerance=1.1)=>a.Right<=b.Left+tolerance || b.Right<=a.Left+tolerance || a.Bottom<=b.Top+tolerance || b.Bottom<=a.Top+tolerance;
    static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
    static int RunCount(string key,int fallback)=>int.TryParse(Environment.GetCommandLineArgs().FirstOrDefault(a=>a.StartsWith(key+"="))?.Split('=')[1],out var v)?v:fallback;

    internal static int Run()
    {
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        int scale=RunCount("--stress-scale",100), seed=RunCount("--stress-seed",1271226);
        int operations=Math.Clamp(RunCount("--stress-ops",300),0,500);
        var random=new Random(seed);
        double x0=SystemParameters.VirtualScreenLeft-24000,y0=SystemParameters.VirtualScreenTop-14000;
        DisplayInfo Make(int i,Rect r, bool primary, DisplayRotation rotation,double inches=0)=>
            new("StressDisplay."+i,r,primary){Number=i+1,Rotation=rotation,Inches=inches};
        DisplayInfo[] connected=[
            Make(0,new Rect(x0,y0,1920,1080),true,DisplayRotation.Default),
            Make(1,new Rect(x0+1920,y0,1920,1080),false,DisplayRotation.Default)
        ];
        Settings.Glass=true;
        Settings.TransparentGlass=true;
        Settings.LiquidGlass=false;
        Settings.HideFullscreen=false;
        Settings.AutoHide=false;
        Settings.Scale=scale;
        Settings.Gap=6;
        Settings.Everywhere=false;
        Settings.Lyrics=false;
        Settings.Layout(connected[0].Id,1);
        Settings.Layout(connected[1].Id,0);
        var w=new MainWindow { IsolatedVisualProbe=true,ReadDisplays=()=>connected,ShowActivated=false,Topmost=false,
            Left=x0,Top=y0,WindowStartupLocation=WindowStartupLocation.Manual };
        MethodInfo M(string n)=>typeof(MainWindow).GetMethod(n,Flags)!;
        FieldInfo F(string n)=>typeof(MainWindow).GetField(n,Flags)!;
        object? Call(string n,params object?[] args)=>M(n).Invoke(w,args);
        w.Loaded-=M("OnLoaded").CreateDelegate<RoutedEventHandler>(w);
        Rect[] Layout()=> (Rect[])Call("DiagramBounds")!;
        bool Shown(int i)=>(bool)Call("IslandShown",i)!;
        int Host()=> (int)F("_primaryIndex").GetValue(w)!;
        int Selected()=> (int)F("_layoutIndex").GetValue(w)!;
        int Active()=>Enumerable.Range(0,connected.Length).Count(Shown);
        IList Screens()=> (IList)F("_screens").GetValue(w)!;
        IList Retiring()=> (IList)F("_retiringScreens").GetValue(w)!;
        var glass=(Glass)F("_glass").GetValue(w)!;
        int checks=0, step=-1;
        string action="setup";
        void Check(bool success,string label)
        {
            checks++;
            if(!success) throw new Exception($"seed={seed}, scale={scale}, operation={step}, action={action}: {label}");
        }
        void Morph(string name)=>Call("MorphTo",Enum.Parse(F("_view").FieldType,name));
        void Panel(string name)=>Call("ShowPanel",Enum.Parse(F("_panel").FieldType,name));
        void Sync()=>Call("CenterOnScreen");
        void Edit(int i)=>Call("SelectDisplayOnMap",i);
        void Open()
        {
            Panel("Flex");
            if(!(bool)F("_monitorPickerOpen").GetValue(w)!) Call("PickScreen");
        }
        void CaptureMap(string name,int selected)
        {
            if(!Environment.GetCommandLineArgs().Contains("--stress-capture")) return;
            Edit(selected); Call("DrawDisplayMap"); Pump(400);
            var view=(FrameworkElement)w.Content;
            view.UpdateLayout();
            int width=(int)Math.Ceiling(view.ActualWidth),height=(int)Math.Ceiling(view.ActualHeight);
            var image=new System.Windows.Media.Imaging.RenderTargetBitmap(width*2,height*2,192,192,PixelFormats.Pbgra32);
            image.Render(view);
            var bounds=w.Pill.TransformToAncestor(view).TransformBounds(w.Pill.Clip.Bounds);
            int left=Math.Clamp((int)Math.Floor(bounds.Left*2)-4,0,image.PixelWidth-1);
            int top=Math.Clamp((int)Math.Floor(bounds.Top*2)-4,0,image.PixelHeight-1);
            int right=Math.Clamp((int)Math.Ceiling(bounds.Right*2)+4,left+1,image.PixelWidth);
            int bottom=Math.Clamp((int)Math.Ceiling(bounds.Bottom*2)+4,top+1,image.PixelHeight);
            var crop=new System.Windows.Media.Imaging.CroppedBitmap(image,new Int32Rect(left,top,right-left,bottom-top));
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(crop));
            var dir=System.IO.Path.Combine(Environment.CurrentDirectory,"out","MonitorStressQA");
            System.IO.Directory.CreateDirectory(dir);
            using var file=System.IO.File.Create(System.IO.Path.Combine(dir,name+".png"));
            encoder.Save(file);
        }
        void AssertMap()
        {
            var boxes=Layout();
            Check(boxes.Length==connected.Length && boxes.All(r=>!r.IsEmpty&&r.Width>0&&r.Height>0&&double.IsFinite(r.X)&&double.IsFinite(r.Y)),"valid finite diagram rectangles");
            Check(boxes.Select((r,i)=>boxes.Skip(i+1).All(b=>Clear(r,b,.01))).All(b=>b),"diagram has no overlapping monitors");
            var projected=DisplayDiagram.Project(boxes);
            Check(projected.All(r=>r.X>=-.01&&r.Y>=-.01&&r.Right<=DisplayDiagram.Width+.1&&r.Bottom<=DisplayDiagram.Height+.1),"projected diagram lies within viewport");
            Check(projected.Select((r,i)=>projected.Skip(i+1).All(b=>Clear(r,b))).All(b=>b),"projected cards do not overlap");
            if((bool)F("_monitorPickerOpen").GetValue(w)!)
            {
                Check(w.DisplayMap.Children.Count==connected.Length,"rendered map matches connected topology");
                Check(w.ScreenOptions.Children.Count==6,"six local role controls available");
                Check(Selected()>=0&&Selected()<connected.Length,"selected screen stays valid");
            }
        }
        void AssertWindows(bool settled)
        {
            Check(Active()>=1 && (Shown(Host())||(bool)F("_hostForActivity").GetValue(w)!),"at least one active connected monitor and valid host");
            var replicas=Screens().Cast<object>().Select(o=>(
                D:(DisplayInfo)o.GetType().GetProperty("Display")!.GetValue(o)!,
                K:o.GetType().GetProperty("Kind")!.GetValue(o)!.ToString()!,
                H:(IntPtr)o.GetType().GetProperty("Handle")!.GetValue(o)!)).ToArray();
            Check(replicas.Select(o=>(o.D.Id,o.K)).Distinct().Count()==replicas.Length&&replicas.All(o=>IsWindow(o.H)&&connected.Any(d=>d.Id==o.D.Id)),"no duplicate or orphan native replica");
            Check(replicas.Count(o=>o.K=="Main")==Active()-(Shown(Host())?1:0),"one main replica for each enabled display besides host");
            Check(glass.GpuFrames==0,"no GPU capture");
            if(settled)
            {
                Check(Retiring().Count==0,"all completed replica fades released");
                Check(w.Root.Opacity>.99,"root settles at visible base");
            }
        }
        void ResetDiagram()
        {
            foreach(var d in connected){Settings.DiagramRotation(d.Id,null);Settings.DiagramOffset(d.Id,default);Settings.Inches(d.Id,0);}
        }
        using var process=Process.GetCurrentProcess();
        void Measure(string name)
        {
            process.Refresh();
            Console.WriteLine($"METRIC {name}: private={process.PrivateMemorySize64/1048576d:F2}MiB ws={process.WorkingSet64/1048576d:F2}MiB managed={GC.GetTotalMemory(false)/1048576d:F2}MiB handles={process.HandleCount} GDI={GetGuiResources(process.Handle,0)} USER={GetGuiResources(process.Handle,1)} activeReplicas={Screens().Count} retiring={Retiring().Count} cpuMs={process.TotalProcessorTime.TotalMilliseconds:F0} allocated={GC.GetTotalAllocatedBytes()}");
        }
        void Quiesce()
        {
            Call("CloseScreenPicker");
            Morph("Idle");
            Pump(650);
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();Pump(240);
            AssertWindows(true);
        }
        DisplayInfo[] Topology(int count)
        {
            var sizes=new[]{new Size(1920,1080),new Size(1080,1920),new Size(3440,1440),new Size(720,1280),new Size(640,480),new Size(5120,1440)};
            var shuffled=sizes.OrderBy(_=>random.Next()).Take(count).ToArray();
            bool vertical=random.Next(2)==0;
            double at=vertical?y0:x0;int primary=random.Next(count);
            return shuffled.Select((s,i)=>{
                double cross=random.Next(-1300,1300);
                var r=new Rect(vertical?x0+cross:at,vertical?at:y0+cross,s.Width,s.Height);
                at+=(vertical?s.Height:s.Width)+random.Next(0,20);
                var rotation=s.Height>s.Width?(random.Next(2)==0?DisplayRotation.Counterclockwise90:DisplayRotation.Counterclockwise270):(random.Next(2)==0?DisplayRotation.Default:DisplayRotation.Inverted);
                return Make(i,r,i==primary,rotation,random.Next(3)==0?0:random.Next(13,56));
            }).ToArray();
        }
        try
        {
            w.Show();Pump(80);
            Call("CenterOnScreen");Call("SyncGlass",false);
            Call("PlayIntro");Pump(420);
            Open();Pump(550);
            // Regressions for the two reported geometry defects are run before any random sampling.
            action="quarter-turn saved offset";ResetDiagram();
            Settings.DiagramRotation(connected[1].Id,DisplayRotation.Counterclockwise90);
            var baseline=Layout();
            var target=baseline[1];target.Offset(100,-290);
            // Deliberately keep destination clear and within the same reachable range.
            Call("SaveDiagramPosition",1,target);
            var actual=Layout()[1];
            Console.WriteLine($"REGRESSION quarter-turn: requested={target}; actual={actual}; offset={Settings.DiagramOffset(connected[1].Id)}");
            Check((actual.TopLeft-target.TopLeft).Length<=1.5,"rotated card saves exact offset, not half original width/height difference");
            CaptureMap("rotated-drag",1);
            Settings.Inches(connected[1].Id,32);
            baseline=Layout();target=MainWindow.MoveDiagramCard(baseline,1,new Vector(-5,-6));
            Call("SaveDiagramPosition",1,target);
            actual=Layout()[1];
            Check((actual.TopLeft-target.TopLeft).Length<=1.5,"rotated + resized card saves exact destination");
            action="resized-before-unknown";ResetDiagram();
            Settings.Inches(connected[0].Id,55);
            var enlarged=Layout();
            Console.WriteLine($"REGRESSION mixed inches: {enlarged[0]} ; {enlarged[1]}");
            Check(Clear(enlarged[0],enlarged[1],.01)&&enlarged[1]==connected[1].Bounds,"resize cannot overlap or move unmodified monitor");
            CaptureMap("mixed-inches",0);
            ResetDiagram();Call("DrawDisplayMap");AssertMap();
            action="legacy malformed settings";
            foreach(string path in new[]{@"Software\DynamicIsland",@"Software\DynamicIsland.Comparison"})
            {
                using var k=Registry.CurrentUser.OpenSubKey(path,true)!;
                k.SetValue("Dock.bad","wrong type"); k.SetValue("DiagramRotation.bad",364);
                k.SetValue("DiagramOffset.bad","NaN;999999"); k.SetValue("MonitorContent.bad",int.MaxValue); k.SetValue("DockInverted.bad","bad");
            }
            Check(Settings.Dock("bad")==0&&Settings.DiagramRotation("bad")==null&&Settings.DiagramOffset("bad")==default&&Settings.MonitorContent("bad")==3&&!Settings.DockInverted("bad"),"malformed legacy values use valid safe fallback");
            action="explicit role settings before host handoff";
            var role=Enum.Parse(typeof(MainWindow).GetNestedType("Role",BindingFlags.NonPublic)!,"Record");
            Call("AssignRole",connected[1],role,true);
            Call("AssignRole",connected[1],role,false);
            Check((Settings.HiddenRoles(connected[1].Id)&64)!=0,"explicit remote disabled role persists for later host handoff");
            Settings.Layout(connected[1].Id,Settings.Layout(connected[1].Id)|1);
            F("_hostDisplayId").SetValue(w,connected[1].Id); Sync();Pump(220);
            Check(Host()==1&&(Convert.ToInt32(Call("EffectiveRoles",connected[1]))&64)==0,"disabled role remains disabled when selected screen becomes host");
            Call("AssignRole",connected[1],role,true);Call("RebuildScreens");
            Check((Settings.HiddenRoles(connected[1].Id)&64)==0,"explicit reenable clears only its own hidden bit");
            Settings.Layout(connected[1].Id,1);
            F("_hostDisplayId").SetValue(w,connected[0].Id);Sync();Pump(220);
            action="rapid replica off/changed dock/on";
            var old=Screens().Cast<object>().Single(o=>o.GetType().GetProperty("Kind")!.GetValue(o)!.ToString()=="Main");
            var oldHandle=(IntPtr)old.GetType().GetProperty("Handle")!.GetValue(old)!;
            Call("SetMonitorPresence",1,false);Pump(25);
            Call("SetMonitorPresence",1,true);Pump(25);
            Check(Screens().Cast<object>().Any(o=>ReferenceEquals(o,old))&&Retiring().Count==0,"unchanged rapid reenable reuses existing HWND");
            Call("SetMonitorPresence",1,false);Pump(25);
            Settings.Dock(connected[1].Id,3);Settings.DockInverted(connected[1].Id,true);
            Call("SetMonitorPresence",1,true);
            Check(!IsWindow(oldHandle)&&Retiring().Count==0,"changed replica geometry closes old retiring HWND immediately");
            Pump(220);AssertWindows(true);
            action="marker input decisions";
            var Release=MainWindow.ResolveMapMarkerRelease;
            Check(Release(false,false,true,false,true,0)==MainWindow.MapMarkerAction.Ignore,"middle/right release does not complete left gesture");
            Check(Release(true,false,true,false,false,0)==MainWindow.MapMarkerAction.Cancel,"click release outside token cancels");
            Check(Release(true,true,false,false,true,1)==MainWindow.MapMarkerAction.Cancel,"dragging a disabled marker cannot toggle or move");
            Check(Release(true,true,true,false,false,-1)==MainWindow.MapMarkerAction.Cancel,"outside map drop cancels");
            Check(Release(true,true,true,false,false,1)==MainWindow.MapMarkerAction.Move,"active marker drag can transfer");
            Check(Release(true,false,false,true,true,0)==MainWindow.MapMarkerAction.Edit,"Ctrl edit-only stays separate from toggle");
            Check(Release(true,false,false,false,true,0)==MainWindow.MapMarkerAction.Toggle,"inactive marker click can enable");
            // Route Escape through the real ScreenPicker PreviewKeyDown without
            // moving the real pointer or sending any OS keyboard input.
            Open();
            bool cancelled=false;
            F("_cancelMapMove").SetValue(w,(Action)(()=>{cancelled=true;F("_cancelMapMove").SetValue(w,null);}));
            var source=PresentationSource.FromVisual(w.ScreenPicker)!;
            var esc=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,source,Environment.TickCount,System.Windows.Input.Key.Escape)
                {RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent};
            w.ScreenPicker.RaiseEvent(esc);
            Check(cancelled&&esc.Handled,"Escape cancels active gesture in normal monitor page");
            action="fullscreen with detached timer rail";
            Call("CloseScreenPicker");
            var timer=(Countdown)F("_countdown").GetValue(w)!;
            Settings.ClockActivitiesInline=false;Settings.ClockActivityPlacement=1;
            timer.Start(TimeSpan.FromMinutes(8));
            // Ensure the fixture actually presents a separate below-rail, not a
            // timer occupying the main compact pill nor a faux render.
            Morph("Idle");Call("UpdateTargets");Pump(600);
            Check(!w.Body.BubbleInside.Box.IsEmpty,"fixture has a real detached below clock rail");
            for(int side=0;side<4;side++)
            foreach(bool reversed in new[]{false,true})
            {
                Settings.Dock(connected[0].Id,side);Settings.DockInverted(connected[0].Id,reversed);
                Call("PlaceDock",connected[0],VisualTreeHelper.GetDpi(w).DpiScaleY);
                Call("UpdateTargets");Pump(250);
                Check(!w.Body.BubbleInside.Box.IsEmpty&&IsWindowVisible(glass.Handle),"detached rail visible before fullscreen hide");
                F("_hiddenByFullscreen").SetValue(w,true);F("_revealedInFullscreen").SetValue(w,false);
                Call("UpdateTargets");Pump(650);
                var actualBounds=(Rect)typeof(Glass).GetField("lastGlassBounds",Flags)!.GetValue(glass)!;
                Console.WriteLine($"RAIL fullscreen {side}/{reversed}: bounds={actualBounds}, helper={IsWindowVisible(glass.Handle)}");
                Check(!IsWindowVisible(glass.Handle)&&!w.Root.IsHitTestVisible,"fullscreen hides pill and detached rail including glass");
                F("_hiddenByFullscreen").SetValue(w,false);
                Call("UpdateTargets");Pump(570);
                Check(IsWindowVisible(glass.Handle)&&!w.Body.BubbleInside.Box.IsEmpty&&w.Root.IsHitTestVisible,"restoration returns same native glass and detached rail");
            }
            // Same detached-rail path for auto-hide at an edge, simulated by
            // the actual HideAtEdge action (without real cursor movement).
            F("_panel").SetValue(w,Enum.Parse(F("_panel").FieldType,"None"));
            F("_hovered").SetValue(w,false);F("_bubbleHovered").SetValue(w,false);
            F("_transientView").SetValue(w,null);F("_forcedView").SetValue(w,null);
            Settings.AutoHide=true;
            Call("HideAtEdge");Pump(680);
            Check((bool)F("_atEdge").GetValue(w)!&&!IsWindowVisible(glass.Handle)&&!w.Root.IsHitTestVisible,"auto-hide also fully hides lower clock rail");
            Settings.AutoHide=false;Call("UpdateTargets");Pump(570);
            Check(IsWindowVisible(glass.Handle)&&w.Root.IsHitTestVisible,"auto-hide off restores the interface");
            timer.Stop();Call("UpdateTargets");
            action="last visible monitor and reconnect";
            Settings.Dock(connected[0].Id,0);Settings.DockInverted(connected[0].Id,false);
            Settings.Layout(connected[0].Id,1);Settings.Layout(connected[1].Id,1);
            Sync();
            Call("SetMonitorPresence",0,false);
            Check(!Shown(0)&&Shown(1)&&Host()==1,"primary can turn off when secondary remains");
            Check(!(bool)Call("SetMonitorPresence",1,false)!&&Shown(1),"last secondary cannot turn off");
            var pairBackup=connected;connected=[pairBackup[0]];Sync();
            Check(Shown(0)&&Settings.Layout(pairBackup[1].Id)==1&&Settings.Layout(pairBackup[0].Id)==0,"unplug fallback leaves disconnected preference untouched");
            connected=pairBackup;Sync();
            Check(!Shown(0)&&Shown(1),"reconnect restores original explicit monitor selection");
            Call("SetMonitorPresence",0,true);Call("SetMonitorPresence",1,false);
            Check(Shown(0)&&!Shown(1)&&!(bool)Call("SetMonitorPresence",0,false)!,"last primary is protected equally");
            Pump(220);AssertWindows(true);
            if(operations==0) {Console.WriteLine($"PASS targeted {checks} checks");return 0;}
            // Use identical starting state for resource checkpoints, with a warm-up batch.
            var fixedPair=connected;
            void FixedState()
            {
                connected=fixedPair;ResetDiagram();
                foreach(var d in connected){Settings.Layout(d.Id,1);Settings.MonitorContent(d.Id,0);Settings.Dock(d.Id,0);Settings.DockInverted(d.Id,false);}
                Settings.Everywhere=false;
                F("_hostDisplayId").SetValue(w,null);F("_hostForActivity").SetValue(w,false);
                F("_hiddenByFullscreen").SetValue(w,false);
                Sync();Quiesce();
            }
            void Act(int op)
            {
                int i=random.Next(connected.Length);
                int[] before=connected.Select(d=>Settings.Layout(d.Id)).ToArray();
                var id=connected[i].Id;
                switch(op)
                {
                    case 0:
                        action="map toggle";
                        Open();bool was=Shown(i);int count=Active();Click((Button)w.DisplayMap.Children[i]);
                        Check((was&&count==1)?Shown(i):Shown(i)!=was,"click toggles exactly once except last enabled");
                        Check(Enumerable.Range(0,connected.Length).All(j=>(Settings.Layout(connected[j].Id)&~1)==(before[j]&~1)),"click preserves six roles");
                        if(was&&count==1) Check(before.SequenceEqual(connected.Select(d=>Settings.Layout(d.Id))),"blocked last monitor has no profile write");
                        break;
                    case 1:
                        action="edit only";
                        Open();Edit(i);
                        Check(Selected()==i&&before.SequenceEqual(connected.Select(d=>Settings.Layout(d.Id))),"selecting a monitor doesn't change visibility");
                        break;
                    case 2:
                        action="diagram drag";
                        Open();Edit(i);
                        var bounds=Layout();
                        var requested=MainWindow.MoveDiagramCard(bounds,i,new Vector(random.Next(-200,201),random.Next(-90,91)));
                        if(connected.Length>1) Call("SaveDiagramPosition",i,requested);
                        Call("DrawDisplayMap");
                        Check(before.SequenceEqual(connected.Select(d=>Settings.Layout(d.Id))),"drag does not toggle the island");
                        break;
                    case 3:
                        action="display reconnect / topology";
                        connected=Topology(random.Next(1,7));Sync();
                        Check(connected.Length==Enumerable.Range(0,connected.Length).Count(j=>connected[j].Bounds.Width>0),"all reconnected IDs valid");
                        break;
                    case 4:
                        action="dock orientation while morphing";
                        Open();Edit(i);
                        var dock=(UniformGrid)w.FlexView.FindName("DockChoices");
                        ((RadioButton)dock.Children[random.Next(4)]).IsChecked=true;
                        var rotations=(UniformGrid)w.FlexView.FindName("DockRotationChoices");
                        ((RadioButton)rotations.Children[random.Next(2)]).IsChecked=true;
                        Check(Settings.Dock(id) is >=0 and <=3,"valid dock after real radio event");
                        break;
                    case 5:
                        action="diagram rotation";
                        Open();Edit(i);
                        Click((Button)w.FlexView.FindName("DisplayDiagramOptions"));
                        Check(w.FlexView.Height==488,"shared scale keeps the picker height fixed");
                        var angles=(UniformGrid)w.FlexView.FindName("DisplayDiagramRotationChoices");
                        ((RadioButton)angles.Children[random.Next(5)]).IsChecked=true;
                        Check(before.SequenceEqual(connected.Select(d=>Settings.Layout(d.Id))),"diagram orientation independent of presence");
                        break;
                    case 6:
                        action="local role toggle";
                        Open();Edit(i);
                        var tile=(ToggleButton)w.ScreenOptions.Children[random.Next(6)];
                        tile.IsChecked=tile.IsChecked!=true;
                        Check(Enumerable.Range(0,connected.Length).Where(j=>j!=i).All(j=>Settings.Layout(connected[j].Id)==before[j]),"activity selection doesn't modify other monitors");
                        break;
                    case 7:
                        action="local closed/open setting";
                        Open();Edit(i);
                        int content=random.Next(4);
                        Settings.MonitorContent(id,content);
                        Call("EditLayout",i,true);
                        Call("RebuildScreens");
                        Check(Settings.MonitorContent(id)==content,"closed/open choice is independent of main role bit");
                        break;
                    case 8:
                        action="rapid parent and child navigation";
                        Open();Click(w.ScreenPickerBack);
                        Pump(18);Open();break;
                    case 9:
                        action="compact/Medium/MediaBig/sidebar";
                        Morph(new[]{"Idle","Toast","MediaBig","Menu","Flex"}[random.Next(5)]);break;
                    case 10:
                        action="resolved fullscreen hide/restore";
                        F("_hiddenByFullscreen").SetValue(w,true);
                        F("_revealedInFullscreen").SetValue(w,false);
                        Call("UpdateTargets");Pump(24);
                        F("_hiddenByFullscreen").SetValue(w,false);
                        Call("UpdateTargets");break;
                    case 11:
                        action="host handoff";
                        if(Shown(i))
                        {
                            F("_hostDisplayId").SetValue(w,id);
                            Sync();
                            Check(Host()==i,"intentional host handoff reaches selected monitor");
                        }
                        break;
                }
                Pump(random.Next(15,46));
                AssertWindows(false);
                // Only validate map visuals after opening/while transition retains the picker.
                if((bool)F("_monitorPickerOpen").GetValue(w)!&&Selected()>=0)AssertMap();
            }
            var watch=Stopwatch.StartNew();
            for(step=0;step<48;step++)Act(random.Next(12));
            FixedState();Measure("warm");
            for(step=0;step<operations;step++)
            {
                Act(random.Next(12));
                if((step+1)%100==0||step==operations-1){FixedState();Measure($"after-{step+1}");}
            }
            Console.WriteLine($"PASS seed={seed}, scale={scale}, ops={operations+48}, checks={checks}, elapsed={watch.Elapsed.TotalSeconds:F2}s");
            return 0;
        }
        finally
        {
            ((FrameLoop)F("_shapeLoop").GetValue(w)!).Stop();
            Call("CloseScreens");glass.Hide();w.Close();
            Pump(150);Measure("closed");
        }
    }
}
