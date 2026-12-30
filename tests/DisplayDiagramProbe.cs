using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls.Primitives;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland;

sealed partial class WindowProbe
{
    int DisplayDiagramProbe()
    {
        static void Check(bool success, string label)
        {
            if (!success) throw new InvalidOperationException(label);
            Console.WriteLine("OK " + label);
        }
        static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, b));
        static void Select(RadioButton radio) =>
            ((ISelectionItemProvider)UIElementAutomationPeer.CreatePeerForElement(radio)!).Select();

        Check(Enumerable.Range(0, 4).All(i => Native.DisplayModeRotation(0x80, (uint)i) == (DisplayRotation)i),
            "Windows orientation flag decodes all four DEVMODE orientations including 180");
        Check(Native.DisplayModeRotation(0, 0) == null && Native.DisplayModeRotation(0x80, 4) == null,
            "Windows no flag or invalid orientation is unknown, not forced to normal");
        var physical = Native.Displays();
        Console.WriteLine("Physical display metadata: " + string.Join("; ", physical.Select(d =>
            $"#{d.Number} {d.Bounds.Width}x{d.Bounds.Height} " + (d.Rotation is { } angle ? $"{(int)angle * 90}°" : "unknown"))));

        DisplayInfo[] pair =
        [
            new("DiagramQA.Left", new Rect(0, 0, 1920, 1080), true)
                { Number = 1, Rotation = DisplayRotation.Default },
            new("DiagramQA.Right", new Rect(1920, -180, 1080, 1920), false)
                { Number = 2, Rotation = DisplayRotation.Counterclockwise90 }
        ];
        Rect[] os = pair.Select(d => d.Bounds).ToArray();
        var unknown = pair[1] with { Rotation = null };
        Check(DisplayDiagram.Bounds(unknown, null, default) == unknown.Bounds &&
              DisplayDiagram.Bounds(unknown, DisplayRotation.Inverted, default).Width == 1920,
            "unknown rotation retains reported bounds in Auto; manual 180 uses landscape shape");
        var collision = DisplayDiagram.Place(new Rect(30, 30, 30, 30), [new(0, 0, 200, 200), new(-70, 0, 70, 200)], 0);
        Check(collision.Bottom == 0 && collision.X == 30, "collision resolves to nearest position free of both neighbors");
        var snapped = DisplayDiagram.Place(new Rect(202, 25, 30, 30), [new(0, 0, 200, 200)], 4);
        Check(snapped.Left == 200 && snapped.Top == 25, "nearby edges snap without overlap");
        Check(Settings.DiagramOffset(pair[1].Id) == default && Settings.DiagramRotation(pair[1].Id) == null,
            "an older profile with no diagram values uses native layout and Auto");

        if (Environment.GetCommandLineArgs().Contains("--min-scale"))
            ((Spring)Field("_userScale").GetValue(window)!).Snap(.85);
        Field("_displays").SetValue(window, pair);
        surface = PlaylistSurface();
        surface.Title = "DynamicIsland • diagram QA";
        surface.Show();
        try
        {
            Type panel = Field("_panel").FieldType;
            Method("ShowPanel").Invoke(window, [Enum.Parse(panel, "Flex")]);
            RenderFor(725);
            Click((Button)window.FlexView.FindName("FlexDisplayRow"));
            RenderFor(600);
            var map = window.DisplayMap;
            Check(map.IsVisible && map.Children.Count == 2, "normal entry point displays two synthetic monitor cards");
            Method("SelectDisplayOnMap").Invoke(window,[1]);
            RenderFor(170);
            Button Card(int index) => (Button)map.Children[index];
            Border TagFor(int index) => PackDescendants<Border>(Card(index)).Single(b => Equals(b.Tag, "DiagramUpperEdge"));
            var rotateButton = (Button)window.FlexView.FindName("DisplayDiagramOptions");
            var inline=(Grid)window.FlexView.FindName("DisplayDiagramInline");
            var inchesPanel=(Grid)window.FlexView.FindName("InchesPanel");
            var normal=(Grid)window.FlexView.FindName("MonitorControlsInset");
            var sizes=(MonitorRuler)window.FlexView.FindName("InchesChoices");
            var choices=(MonitorRuler)window.FlexView.FindName("DisplayDiagramRotationChoices");
            var diagonal=(Button)window.FlexView.FindName("ScreenInches");
            var auto=(Button)window.FlexView.FindName("AutoInches");
            var identify=(Button)window.FlexView.FindName("ScreenNumber");
            var dock=(UniformGrid)window.FlexView.FindName("DockChoices");
            var inversion=(UniformGrid)window.FlexView.FindName("DockRotationChoices");
            var sizeValue=(TextBlock)window.FlexView.FindName("SizeValue");
            var rotationValue=(TextBlock)window.FlexView.FindName("RotationValue");
            RadioButton Option(int value) => choices.Children.OfType<RadioButton>().Single(i => Equals(i.Tag,value.ToString()));
            static Rect BoundsIn(FrameworkElement element, Visual ancestor) =>
                element.TransformToAncestor(ancestor).TransformBounds(new Rect(element.RenderSize));
            static bool Same(Rect a, Rect b) => Math.Abs(a.X-b.X)<.5 && Math.Abs(a.Y-b.Y)<.5 &&
                Math.Abs(a.Width-b.Width)<.5 && Math.Abs(a.Height-b.Height)<.5;
            var shell = window.Pill.Clip.Bounds;
            var dockBounds = BoundsIn(dock,window.ScreenPicker);
            var roleBounds = BoundsIn(window.ScreenOptions,window.ScreenPicker);
            var rulerBounds = BoundsIn(inchesPanel,window.ScreenPicker);
            var mapBounds = BoundsIn(map,window.ScreenPicker);
            void FixedLayout(bool angle, string label)
            {
                var panel=angle?inline:inchesPanel;
                Check(window.FlexView.Height==488 && Same(shell,window.Pill.Clip.Bounds) &&
                      Same(dockBounds,BoundsIn(dock,window.ScreenPicker)) &&
                      Same(roleBounds,BoundsIn(window.ScreenOptions,window.ScreenPicker)) &&
                      Same(rulerBounds,BoundsIn(panel,window.ScreenPicker)) &&
                      Same(mapBounds,BoundsIn(map,window.ScreenPicker)) &&
                      inline.IsVisible==angle && sizes.IsVisible==!angle && choices.IsVisible==angle &&
                      dock.Children.OfType<RadioButton>().Count(b=>b.IsVisible && b.IsEnabled)==4 &&
                      inversion.IsVisible && window.ScreenOptions.Children.Count==6,
                    label+": only the scale changes; shell, map, arrows, inversion and six roles stay put");
            }
            Check(rotateButton.IsVisible && rotateButton.Focusable && diagonal.IsVisible && diagonal.Focusable &&
                  auto.IsVisible && auto.Focusable && identify.IsVisible && identify.Focusable &&
                  AutomationProperties.GetName(identify) == "Определить экраны" &&
                  PackDescendants<TextBlock>(identify).Any(t=>t.Text=="2") &&
                  BoundsIn(identify,window.ScreenPicker).Right>=window.ScreenPicker.ActualWidth-10 &&
                  BoundsIn(identify,window.ScreenPicker).Bottom<=mapBounds.Top && BoundsIn(identify,window.ScreenPicker).Left>=BoundsIn(window.ScreenPickerBack,window.ScreenPicker).Right+2,
                "mode buttons and Auto are accessible; separate Identify glyph and number sit above the map in the right header column");
            var expanded = pair.ToArray();
            expanded[1] = expanded[1] with { Number=11, Bounds=new Rect(1920,-180,15360,8640) };
            Field("_displays").SetValue(window, expanded);
            Method("EditLayout").Invoke(window,[1,true]); RenderFor(130);
            var chipBounds=BoundsIn(identify,window.ScreenPicker);
            var headline=PackDescendants<TextBlock>(window.ScreenPickerBack).Single();
            var digits=PackDescendants<TextBlock>(identify).Single(t=>t.Text=="11");
            Check(BoundsIn(headline,window.ScreenPicker).Right<chipBounds.Left &&
                  BoundsIn(digits,window.ScreenPicker).Right<=chipBounds.Right &&
                  headline.Text.Contains("15360") && headline.Text.Contains("8640"),
                "long resolution and two-digit screen number fit independent header targets");
            var point=new Point(chipBounds.X+chipBounds.Width/2,chipBounds.Y+chipBounds.Height/2);
            Check(window.ScreenPicker.InputHitTest(point) is DependencyObject hit &&
                  (hit==identify || identify.IsAncestorOf(hit)),
                "the visible monitor chip is independently hit-testable");
            Field("_displays").SetValue(window,pair);
            Method("EditLayout").Invoke(window,[1,true]); RenderFor(150);
            var labels=(System.Collections.IList)Field("_labels").GetValue(window)!;
            Click(identify); RenderFor(120);
            Check(labels.Count==pair.Length && window.ScreenPicker.IsVisible && map.Children.Count==pair.Length,
                "clicking Identify creates the screen labels without routing to Back");
            Method("CloseLabels").Invoke(window,null);
            Check(labels.Count==0,"Identify labels close through the existing route");

            Check(sizes.Children.OfType<RadioButton>().Count()==20 && sizes.Children.OfType<RadioButton>().All(b=>b.IsChecked!=true) &&
                  sizeValue.Text=="Авто" &&
                  !string.IsNullOrEmpty(AutomationProperties.GetItemStatus(auto)),
                "all twenty diagonal stops exist and Auto does not mark a manual choice");
            FixedLayout(false,"initial entry");
            CaptureIconPage("monitor-ios-auto");

            Check(Card(1).ActualHeight > Card(1).ActualWidth && TagFor(1).HorizontalAlignment == HorizontalAlignment.Left &&
                  TagFor(1).VerticalAlignment == VerticalAlignment.Center &&
                  AutomationProperties.GetHelpText(Card(1)).Contains("Windows: 90°"),
                "Auto portrait uses native bounds and marks the rotated upper edge");
            CaptureIconPage("display-diagram-portrait");
            Click(rotateButton);
            RenderFor(185);
            FixedLayout(true,"switch to diagram angle");
            Check(inline.IsVisible && normal.IsVisible && map.IsVisible && Option(-1).IsChecked==true &&
                  ReferenceEquals(PresentationSource.FromVisual(inline),PresentationSource.FromVisual(map)) &&
                  choices.Children.OfType<RadioButton>().All(b=>b.IsVisible && choices.IsAncestorOf(b) &&
                      BoundsIn(b,choices).Left>=-.5 && BoundsIn(b,choices).Right<=choices.ActualWidth+.5),
                "five angle stops are simultaneously visible in the same WPF host, with Auto centered");
            static void Wheel(UniformGrid scale,int delta) =>
                scale.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,delta)
                    { RoutedEvent=UIElement.PreviewMouseWheelEvent });
            static bool Centered(UniformGrid ruler)
            {
                var radio=ruler.Children.OfType<RadioButton>().Single(b=>b.IsChecked==true);
                var center=radio.TranslatePoint(new Point(radio.ActualWidth/2,0),ruler).X;
                var text=(TextBlock)radio.Template.FindName("Label",radio);
                return Math.Abs(center-ruler.ActualWidth/2)<1 && text.RenderTransform.Value.M11>1.05;
            }
            static void KeyPress(RadioButton radio, Key key)
            {
                var source=PresentationSource.FromVisual(radio) ?? throw new InvalidOperationException("No WPF source for key routing");
                var keyEvent=new KeyEventArgs(Keyboard.PrimaryDevice,source,Environment.TickCount,key){RoutedEvent=Keyboard.PreviewKeyDownEvent};
                radio.RaiseEvent(keyEvent);
                if(!keyEvent.Handled) throw new InvalidOperationException("Ruler ignored "+key);
            }
            bool AngleTargets() => choices.Children.OfType<RadioButton>().All(b=>
                BoundsIn(b,choices).Width>20 && BoundsIn(b,choices).Left>=-.5 &&
                BoundsIn(b,choices).Right<=choices.ActualWidth+.5 &&
                choices.InputHitTest(b.TranslatePoint(new Point(b.ActualWidth/2,b.ActualHeight/2),choices)) != null);
            static bool Graduations(MonitorRuler ruler)
            {
                var marks=VisualTreeHelper.GetDrawing(ruler).Children.OfType<GeometryDrawing>()
                    .Where(g=>g.Bounds.Width<=2.1 && g.Bounds.Height>=2.9 && g.Bounds.Bottom<=ruler.ActualHeight).ToArray();
                return marks.Count(g=>g.Bounds.Height<=3.1)>=6 &&
                    marks.Count(g=>g.Bounds.Height is >=5.9 and <=6.1)>=2 &&
                    marks.Any(g=>g.Bounds.Height>=7.9 && Math.Abs(g.Bounds.X+g.Bounds.Width/2-ruler.ActualWidth/2)<=1);
            }
            Check(Centered(choices) && AngleTargets() && Graduations(choices),
                "angle starts centered with all five hit targets and graduated major/minor marks");
            Wheel(choices,-120);
            Check(Option(0).IsChecked==true,"wheel selects zero degrees after Auto");
            Wheel(choices,120);
            Check(Option(-1).IsChecked==true,"wheel returns to Auto");

            RenderFor(300);
            double origin=BoundsIn(Option(3),choices).X;
            Select(Option(3));
            RenderFor(35);
            if(SystemParameters.ClientAreaAnimation)
            {
                double midpoint=BoundsIn(Option(3),choices).X, target=(choices.ActualWidth-Option(3).ActualWidth)/2;
                Check(midpoint>Math.Min(origin,target)+.02 && midpoint<Math.Max(origin,target)-.02,
                    "shortest wrap path visibly animates between the start and the center");
            }
            RenderFor(320);
            Check(Option(3).IsChecked==true && Centered(choices) && AngleTargets(),
                "selecting 270 rolls it to center and all five targets remain visible");
            Wheel(choices,-120); RenderFor(280);
            Check(Option(-1).IsChecked==true && Centered(choices) && AngleTargets(),
                "wheel wraps from 270 to Auto with no duplicate targets");
            Select(Option(3)); RenderFor(290);
            KeyPress(Option(3),Key.Home);
            Check(Option(-1).IsChecked==true,"Home selects the Windows angle");
            KeyPress(Option(-1),Key.End);
            Check(Option(3).IsChecked==true,"End selects 270 degrees");
            Wheel(choices,120); Wheel(choices,120); Wheel(choices,-120); RenderFor(320);
            Check(Option(2).IsChecked==true,"reversing wheel selects 180 degrees");
            CaptureIconPage("monitor-ios-angle");
            Check(Settings.DiagramRotation(pair[1].Id) == DisplayRotation.Inverted && Card(1).ActualWidth > Card(1).ActualHeight &&
                  TagFor(1).VerticalAlignment == VerticalAlignment.Bottom && Option(2).IsChecked==true &&
                  AutomationProperties.GetHelpText(Card(1)).Contains("180° вручную"),
                "selecting 180 changes the preview aspect and uses a distinct bottom edge");
            var rotated = (Rect[])Method("DiagramBounds").Invoke(window, null)!;
            var oldOffset = Canvas.GetLeft(Card(1));
            var moved = MainWindow.MoveDiagramCard(rotated, 1, new Vector(-240, 14));
            Check(moved.Right <= rotated[0].Left,
                "same drag projection code moves second display left and avoids overlap");
            Method("SaveDiagramPosition").Invoke(window, [1, moved]);
            Method("DrawDisplayMap").Invoke(window, null);
            RenderFor(130);
            Check(Settings.DiagramOffset(pair[1].Id) != default && Canvas.GetLeft(Card(1)) < oldOffset &&
                  Canvas.GetLeft(Card(1)) + Card(1).ActualWidth <= Canvas.GetLeft(Card(0)),
                "persisted drag position redraws the real WPF cards in their new relative order");
            Check(pair.Select(d => d.Bounds).SequenceEqual(os) &&
                  ((DisplayInfo[])Field("_displays").GetValue(window)!).Select(d => d.Bounds).SequenceEqual(os),
                "diagram changes never modify native bounds used for floating windows");
            Method("SelectDisplayOnMap").Invoke(window,[0]); RenderFor(120);
            Check(inline.IsVisible && Option(-1).IsChecked==true && Settings.DiagramRotation(pair[1].Id)==DisplayRotation.Inverted,
                "selecting another screen while inline updates its Auto value without overwriting the first rotation");
            Method("SelectDisplayOnMap").Invoke(window,[1]); RenderFor(120);
            Check(inline.IsVisible && Option(2).IsChecked==true, "returning to the previous screen restores its manual angle");
            Click(diagonal); RenderFor(200);
            FixedLayout(false,"switch back to diagonal");
            Check(normal.IsVisible && window.ScreenOptions.IsVisible &&
                window.ScreenOptions.Columns==3 && window.ScreenOptions.Rows==2 && rotationValue.Text=="180°",
                "both mode values remain visible after changing the ruler");
            Click(rotateButton); RenderFor(170);
            Check(inline.IsVisible && Option(2).IsChecked==true,"reselecting the angle mode retains the chosen value");
            foreach(var screen in pair) Settings.DiagramOffset(screen.Id,default);
            Method("DrawDisplayMap").Invoke(window,null);
            RenderFor(105);
            Check(Settings.DiagramOffset(pair[1].Id) == default && Canvas.GetLeft(Card(1)) > Canvas.GetLeft(Card(0)) &&
                  TagFor(1).VerticalAlignment == VerticalAlignment.Bottom,
                "layout reset restores Windows order without discarding the independent rotation choice");
            Select(Option(-1));
            RenderFor(105);
            Check(Settings.DiagramRotation(pair[1].Id) == null && Card(1).ActualHeight > Card(1).ActualWidth,
                "By Windows removes the manual override and restores portrait");
            Click(diagonal); Click(rotateButton); Click(diagonal); Click(rotateButton); Click(rotateButton); RenderFor(200);
            FixedLayout(true,"rapid switching with repeated click");
            Check(inline.IsVisible && normal.IsVisible && Option(-1).IsChecked==true,
                "repeat selecting the same mode does not close it or disturb Auto");
            Click(window.ScreenPickerBack);
            RenderFor(520);
            Check(!window.ScreenPicker.IsVisible && !inline.IsVisible && map.Children.Count == 0 && Mouse.Captured is not MonitorRuler && window.FlexView.Height==429,
                "Back exits on the first click and clears hidden diagram work");
            Click((Button)window.FlexView.FindName("FlexDisplayRow")); RenderFor(500);
            FixedLayout(false,"reopen");
            Check(window.ScreenPicker.IsVisible && normal.IsVisible && auto.IsVisible && sizeValue.Text=="Авто",
                "reopening shows the permanent diagonal scale in Auto");
            Wheel(sizes,-120);
            Check(sizeValue.Text!="Авто" && normal.IsVisible && Settings.Inches(pair[0].Id)==25,
                "size wheel advances from the 24-inch hint to the next valid value and persists it");
            RenderFor(320);
            Check(Centered(sizes) && Graduations(sizes),"size wheel centers selected size and paints major/minor marks");
            CaptureIconPage("monitor-ios-diagonal");
            var first=(RadioButton)sizes.Children[0];
            Select(first); RenderFor(320);
            Check(Centered(sizes) && Settings.Inches(pair[0].Id)==13 && Graduations(sizes),"first size is centered with graduated marks stopping at the end");
            CaptureIconPage("monitor-ios-minimum");
            var last=(RadioButton)sizes.Children[sizes.Children.Count-1];
            KeyPress(first,Key.End); RenderFor(320);
            Check(Centered(sizes) && last.IsChecked==true && Settings.Inches(pair[0].Id)==55 && Graduations(sizes),"End centers the last size with graduated marks stopping at the end");
            CaptureIconPage("monitor-ios-maximum");
            Wheel(sizes,-120);
            Check(Settings.Inches(pair[0].Id)==55,"wheel is clamped at the largest size");
            KeyPress(last,Key.Home); RenderFor(310);
            Check(first.IsChecked==true && Settings.Inches(pair[0].Id)==13,"Home selects the smallest size");
            Click(auto); RenderFor(275);
            Check(sizeValue.Text=="Авто" && Settings.Inches(pair[0].Id)==0 &&
                  sizes.Children.OfType<RadioButton>().All(b=>b.IsChecked!=true) &&
                  !string.IsNullOrEmpty(AutomationProperties.GetItemStatus(auto)),
                "Auto removes the manual choice and leaves the detected-size hint");
            // Persistence is by stable DisplayInfo.Id, not map order or a common ruler index.
            Wheel(sizes,-120);
            Method("SelectDisplayOnMap").Invoke(window,[1]); RenderFor(235);
            Check(Settings.Inches(pair[0].Id)==25 && sizeValue.Text=="Авто",
                "second monitor retains its independent Auto setting");
            Click(rotateButton); Select(Option(1)); RenderFor(265);
            Click(diagonal); Wheel(sizes,-120); RenderFor(270);
            int secondSize=Settings.Inches(pair[1].Id);
            Check(secondSize>0 && Settings.DiagramRotation(pair[1].Id)==DisplayRotation.Counterclockwise90 &&
                  Settings.DiagramRotation(pair[0].Id)==null,"mode switching preserves independent size and angle state");
            foreach(int side in new[]{3,1,2,0})
            {
                Select((RadioButton)dock.Children[side]); RenderFor(110);
                Check(Settings.Dock(pair[1].Id)==side,"edge selection is independent: "+side);
                FixedLayout(false,"edge "+side);
            }
            Select((RadioButton)inversion.Children[1]); RenderFor(335);
            Check(Settings.DockInverted(pair[1].Id) && Settings.DiagramRotation(pair[1].Id)==DisplayRotation.Counterclockwise90 &&
                    Settings.Inches(pair[1].Id)==secondSize && pair.Select(d=>d.Bounds).SequenceEqual(os),
                "lower inversion changes only the island, not the diagram or Windows metadata");
            Click(rotateButton); RenderFor(220);
            Check(rotationValue.Text=="90°" && Option(1).IsChecked==true,"angle and value restore after independent controls");
            Click(window.ScreenPickerBack); RenderFor(485);
            Click((Button)window.FlexView.FindName("FlexDisplayRow")); RenderFor(500);
            Method("SelectDisplayOnMap").Invoke(window,[1]); RenderFor(185);
            Check(Settings.Inches(pair[1].Id)==secondSize && sizeValue.Text==secondSize+"″" &&
                  rotationValue.Text=="90°" && Settings.DockInverted(pair[1].Id),
                "both labelled values and inversion survive Back, reopen and monitor selection");
            Check(window.DiscordVoicePage.FindName("DuckingSegments") is Segments,"Discord call page contains ducking selector");
            Check(RowList.GetSuppressHover((Grid)window.MiniSettingsView.FindName("MiniTimeHost")),"mini time avoids sliding hover");
            return 0;
        }
        finally { surface.Close(); }
    }
}
