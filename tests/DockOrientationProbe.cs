using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DynamicIsland;

sealed partial class WindowProbe
{
    int DockOrientationProbe()
    {
        void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException(label);
            Console.WriteLine("OK "+label);
        }
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
        static bool Near(double a,double b,double tolerance=1.6)=>Math.Abs(a-b)<=tolerance;
        var d=new DisplayInfo("DockOrientationQA",new Rect(-20000,-9000,1920,1200),true){Number=1};
        var pair=new[]{d,new DisplayInfo("DockOrientationQA.Second",new Rect(-18080,-9000,1080,1920),false){Number=2}};
        Field("_displays").SetValue(window,pair);
        Settings.Layout(d.Id,1); Settings.Layout(pair[1].Id,0);
        Check(!Settings.DockInverted(d.Id),"legacy profile uses Auto without a new setting");
        surface=PlaylistSurface();
        surface.Title="DynamicIsland • isolate dock orientation";
        surface.Show();
        var root=(FrameworkElement)surface.Content;
        double dpi=VisualTreeHelper.GetDpi(surface).DpiScaleY;
        var viewType=Field("_view").FieldType;
        var panelType=Field("_panel").FieldType;
        void Morph(string name)=>Method("MorphTo").Invoke(window,[Enum.Parse(viewType,name)]);
        void Panel(string name)=>Method("ShowPanel").Invoke(window,[Enum.Parse(panelType,name)]);
        void Dock(int side,bool invert)
        {
            Settings.Dock(d.Id,side);
            Settings.DockInverted(d.Id,invert);
            Method("PlaceDock").Invoke(window,[d,dpi]);
        }
        double Distance(int side,Point p)=>side switch {1=>root.ActualHeight-p.Y,2=>p.X,3=>root.ActualWidth-p.X,_=>p.Y};
        void Pose(int side,bool invert,string state)
        {
            var box=window.Pill.Clip.Bounds;
            var bounds=window.Pill.TransformToAncestor(root).TransformBounds(box);
            var head=window.Pill.TranslatePoint(new Point(box.Left+box.Width/2,box.Top),root);
            var foot=window.Pill.TranslatePoint(new Point(box.Left+box.Width/2,box.Bottom),root);
            double outer=Math.Min(Distance(side,head),Distance(side,foot));
            double expected=((Spring)Field("_topGap").GetValue(window)!).Value +
                ((Spring)Field("_offsetY").GetValue(window)!).Value*window.RootSize.ScaleX;
            Check(Near(window.DockTurn.Angle,DockOrientation.Angle(side,invert),.01) &&
                (invert?Distance(side,head)>Distance(side,foot):Distance(side,head)<Distance(side,foot)),
                $"{side}/{invert}/{state}: logical header has correct reading orientation and cardinal angle");
            Check(Near(outer,expected,2.4) &&
                bounds.Left>=-1.6&&bounds.Top>=-1.6&&bounds.Right<=root.ActualWidth+1.6&&bounds.Bottom<=root.ActualHeight+1.6,
                $"{side}/{invert}/{state}: shell remains attached to edge, inside host ({outer:F1}, expected {expected:F1}; {bounds})");
            Check((side>=2?bounds.Height/Math.Max(box.Width,.01):bounds.Width/Math.Max(box.Width,.01))>.30 &&
                root.InputHitTest(new Point(bounds.X+bounds.Width/2,bounds.Y+bounds.Height/2))!=null,
                $"{side}/{invert}/{state}: projected shape and hit area are nondegenerate");
            var point=window.Pill.TranslatePoint(new Point(box.X+box.Width*.2,box.Y+box.Height*.3),root);
            var local=root.TranslatePoint(point,window.Pill);
            Check(Near(local.X,box.X+box.Width*.2,.2)&&Near(local.Y,box.Y+box.Height*.3,.2),
                $"{side}/{invert}/{state}: native pointer coordinates roundtrip");
            Check(Near(DockOrientation.Gesture(DockOrientation.Rotate(new Vector(0,40),DockOrientation.Angle(side,false)),side,invert).Y,40,.001),
                $"{side}/{invert}/{state}: pull always points physically inward");
        }
        try
        {
            // Validate the same production WPF transforms, not drawings of an island.
            foreach(int side in Enumerable.Range(0,4))
                foreach(bool invert in new[]{false,true})
                {
                    Dock(side,invert);
                    Morph("Idle"); RenderFor(450); Pose(side,invert,"Compact");
                    if(side>=2) CaptureIconPage($"dock-{side}-{(invert?"inverted":"auto")}-compact");
                    Morph("Toast"); RenderFor(510);
                    window.ToastTitle.Text="Новый трек"; window.ToastArtist.Text="Средний островок";
                    Pose(side,invert,"Medium");
                    if(side>=2) CaptureIconPage($"dock-{side}-{(invert?"inverted":"auto")}-medium");
                    Morph("Menu"); RenderFor(700); Pose(side,invert,"Expanded");
                    if(side>=2) CaptureIconPage($"dock-{side}-{(invert?"inverted":"auto")}-expanded");
                    Morph("Idle"); RenderFor(100);
                    Dock(side,!invert);
                    Morph("Toast"); RenderFor(550); Pose(side,!invert,"reversed mid-morph");
                }
            // Inject an immutable fake playback clock, never start media services
            // or issue a real track seek. Hit test the same timeline on the actual
            // rotated full media view and feed the same local X into the seek model.
            Settings.Lyrics=false;
            Settings.SeekIos=true;
            var media=(MediaService)Field("_media").GetValue(window)!;
            var clock=(PlaybackClock)typeof(MediaService).GetField("_clock",Flags)!.GetValue(media)!;
            void Media(string name,object value)=>typeof(MediaService).GetField(name,Flags)!.SetValue(media,value);
            var duration=TimeSpan.FromSeconds(182);
            Media("_title","Новый трек"); Media("_artist","Исполнитель QA");
            Media("_duration",duration); Media("_sourceDuration",new TrackDuration(duration,DurationOrigin.MediaSession));
            Media("_positionQuality",PositionQuality.MediaSession);
            clock.AnchorPosition(duration*.58);
            bool HitWithin(IInputElement? hit,FrameworkElement target)
            {
                for(var at=hit as DependencyObject;at!=null;at=at is Visual?VisualTreeHelper.GetParent(at):LogicalTreeHelper.GetParent(at))
                    if(ReferenceEquals(at,target)) return true;
                return false;
            }
            foreach(int side in Enumerable.Range(0,4))
                foreach(bool inverted in new[]{false,true})
                {
                    Dock(side,inverted);
                    Morph("MediaBig"); RenderFor(450);
                    window.TitleBig.Text="Новый трек"; window.ArtistBig.Text="Исполнитель QA";
                    Method("SyncSeekStyle").Invoke(window,[false]); RenderFor(60);
                    Pose(side,inverted,"PlayerBig");
                    var timeline=window.SeekArea;
                    double inset=IosSeekBar.Inset(timeline.ActualWidth);
                    Point local=new(inset+(timeline.ActualWidth-2*inset)*.63,timeline.ActualHeight/2);
                    var physical=timeline.TranslatePoint(local,root);
                    var input=root.TranslatePoint(physical,timeline);
                    Check(HitWithin(root.InputHitTest(physical),timeline) && Near(window.SeekFractionAt(input.X),.63,.02),
                        $"{side}/{inverted}: native hit test and real iOS seek mapping use the rotated layout");
                    Field("_scrubbing").SetValue(window,true);
                    Field("_scrubFraction").SetValue(window,window.SeekFractionAt(input.X));
                    int seeks=0;
                    window.CompleteScrub(value=>{if(Near(value,.63,.02)) seeks++;});
                    window.CompleteScrub(_=>seeks++);
                    Check(seeks==1,$"{side}/{inverted}: one completion requests the correct logical fraction, never twice");
                    Vector axis=DockOrientation.Rotate(new Vector(1,0),DockOrientation.Angle(side,inverted));
                    Check(Near(Scrubber.ProjectedShare(axis*50,axis,200),.25,.0001)&&Near(Scrubber.ProjectedShare(axis*(-50),axis,200),-.25,.0001),
                        $"{side}/{inverted}: settings slider projects drag onto its physical axis in both directions");
                    if(side>=2) CaptureIconPage($"dock-{side}-{(inverted?"inverted":"auto")}-player");
                }
            Media("_title",""); Media("_artist","");
            // Native inline selector and persistence; its values do not touch diagram rotation.
            Dock(0,false);
            Panel("Flex"); RenderFor(460);
            Click(window.FlexDisplayRow); RenderFor(350);
            Check(window.ScreenPicker.IsVisible&&window.FlexView.Height==488,"picker starts with rotation row");
            var choices=(UniformGrid)window.FlexView.FindName("DockRotationChoices");
            Check(choices.IsVisible && choices.Children.Count==2,"permanent rotation row");
            ((RadioButton)choices.Children[1]).IsChecked=true; RenderFor(450);
            Check(Settings.DockInverted(d.Id)&&Settings.Dock(d.Id)==0&&Settings.DiagramRotation(d.Id)==null&&window.DockTurn.Angle==180,
                "inversion persists independently of actual dock and Windows diagram rotation");
            ((RadioButton)choices.Children[0]).IsChecked=true; RenderFor(450);
            Check(!Settings.DockInverted(d.Id)&&window.DockTurn.Angle==0,"Auto restores original edge reading direction");
            Check(choices.IsVisible && window.FlexView.Height==488,"rotation keeps monitor height");
            foreach(string toolbar in new[]{"ScreenInches","DisplayDiagramOptions"})
            {
                Click((Button)window.FlexView.FindName(toolbar)); RenderFor(220);
                var scale=(FrameworkElement)window.FlexView.FindName(toolbar=="ScreenInches"?"InchesChoices":"DisplayDiagramRotationChoices");
                Check(choices.IsVisible && scale.IsVisible && window.FlexView.Height==488,
                    "island rotation and selected scheme scale remain visible without resizing: "+toolbar);
            }
            // Isolated real offscreen satellite window, exact orientation signature.
            Settings.Layout(pair[1].Id,1);
            Settings.Dock(pair[1].Id,2);
            Settings.DockInverted(pair[1].Id,false);
            Method("RebuildScreens").Invoke(window,null);
            Method("BuildScreens").Invoke(window,null);
            RenderFor(230);
            var extra=Application.Current.Windows.Cast<Window>().Single(w=>w.Title=="Dynamic Island · Остров");
            Console.WriteLine($"Replica width={extra.Width:F2}, height={extra.Height:F2}, angle={((RotateTransform)((Border)extra.Content).LayoutTransform).Angle:F2}; dock={Settings.Dock(pair[1].Id)}");
            Check(Near(extra.Width,34,1.2)&&extra.Height>extra.Width&&((RotateTransform)((Border)extra.Content).LayoutTransform).Angle==-90,
                "secondary compact replica follows left-edge Auto orientation");
            Settings.DockInverted(pair[1].Id,true);
            Method("BuildScreens").Invoke(window,null);
            RenderFor(240);
            var rotated=Application.Current.Windows.Cast<Window>().Single(w=>w.Title=="Dynamic Island · Остров");
            Check(!ReferenceEquals(extra,rotated)&&!extra.IsVisible&&((RotateTransform)((Border)rotated.Content).LayoutTransform).Angle==90,
                "replica signature replaces only changed orientation with no orphan window");
            Method("CloseScreens").Invoke(window,null);

            // Exercise the real native compositor helper while the mock WPF root
            // is offscreen. The probe passes the actual production Body matrix
            // to exactly the same Glass.Cut used by the live window; no capture.
            Click(window.ScreenPickerBack); RenderFor(350);
            Dock(2,false); Morph("Toast"); RenderFor(550);
            var glass=(Glass)Field("_glass").GetValue(window)!;
            ((FrameLoop)Field("_shapeLoop").GetValue(window)!).Stop();
            try
            {
                Settings.Glass=true;
                glass.Show();
                if(glass.IsOn)
                {
                    Matrix matrix=((Transform)window.Body.TransformToAncestor(root)).Value;
                    matrix.Scale(dpi,dpi);
                    foreach(var material in new[]{(false,false),(true,false),(false,true)})
                    {
                        Settings.TransparentGlass=material.Item1; Settings.LiquidGlass=material.Item2;
                        glass.Cut(window.Body.PillInside,window.Body.BubbleInside,window.Body.OppositeBubbleInside,window.Body.ClockRailInside,matrix);
                        // Before the first valid shape the native helper must stay hidden.
                        // Once Cut publishes a visible shape its HWND bounds must match.
                        GetWindowRect(Handle,out var front);
                        GetWindowRect(glass.Handle,out var helper);
                        Check(front.Left==helper.Left&&front.Top==helper.Top&&front.Right==helper.Right&&front.Bottom==helper.Bottom,
                            "native material helper HWND aligns to the exact rotated front window after valid Cut");
                        Rect actual=(Rect)typeof(Glass).GetField("lastGlassBounds",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(glass)!;
                        Rect expected=Rect.Transform(Rect.Union(Rect.Union(window.Body.PillInside.Box,window.Body.BubbleInside.Box),
                            Rect.Union(window.Body.OppositeBubbleInside.Box,window.Body.ClockRailInside.Box)),matrix);
                        Check(Near(actual.Left,expected.Left,.05)&&Near(actual.Top,expected.Top,.05)&&Near(actual.Width,expected.Width,.05)&&Near(actual.Height,expected.Height,.05)&&glass.GpuFrames==0,
                            "native glass helper uses identical rotated body bounds without GPU capture");
                    }
                }
                else Console.WriteLine("SKIP native compositor unavailable in test host");
            }
            finally { glass.Hide(); Settings.Glass=false; }
            return 0;
        }
        finally { Method("CloseScreens").Invoke(window,null); surface.Close(); }
    }
}
