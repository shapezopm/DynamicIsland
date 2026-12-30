using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DynamicIsland;

sealed partial class WindowProbe
{
    int DisplayDiagramAdaptiveProbe()
    {
        int assertions = 0;
        void Check(bool success, string label)
        {
            if (!success) throw new InvalidOperationException(label);
            assertions++;
            Console.WriteLine("OK " + label);
        }
        static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, b));
        static Rect BoundsIn(FrameworkElement child, Visual host) =>
            child.TransformToAncestor(host).TransformBounds(new Rect(child.RenderSize));
        static bool ContainsRect(Rect outer, Rect inner, double slack = 1) =>
            inner.Left >= outer.Left - slack && inner.Top >= outer.Top - slack &&
            inner.Right <= outer.Right + slack && inner.Bottom <= outer.Bottom + slack;
        static bool Separate(Rect a, Rect b) => a.Right <= b.Left + .55 || a.Left >= b.Right - .55 ||
                                                a.Bottom <= b.Top + .55 || a.Top >= b.Bottom - .55;
        static bool InsideCard(IInputElement? hit, Button button)
        {
            for (var node = hit as DependencyObject; node != null; node = node is Visual ?
                VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
                if (ReferenceEquals(node, button)) return true;
            return false;
        }
        static DisplayInfo[] Screens(string name, params Rect[] rectangles) =>
            rectangles.Select((r, i) => new DisplayInfo($"AdaptiveQA.{name}.{i}", r, i == 0)
            {
                Number = i + 1,
                Rotation = r.Height > r.Width ? DisplayRotation.Counterclockwise90 : DisplayRotation.Default
            }).ToArray();

        var single = Screens("Single", new Rect(0, 0, 1920, 1200));
        var right = Screens("Right", new Rect(0, 0, 1920, 1200), new Rect(1920, -180, 1080, 1920));
        var left = Screens("Left", new Rect(0, 0, 1920, 1200), new Rect(-1080, -180, 1080, 1920));
        var stacked = Screens("Stack", new Rect(0, 0, 1920, 1080), new Rect(310, -1600, 900, 1600));
        var triple = Screens("Three", new Rect(0, 0, 2560, 1440),
            new Rect(-1200, 100, 1200, 1920), new Rect(1700, -900, 1600, 900));
        var four = Screens("Four", new Rect(0, 0, 2560, 1440),
            new Rect(-1200, -250, 1200, 1920), new Rect(2560, 190, 3440, 1440), new Rect(285, -1152, 2048, 1152));
        var five = Screens("Five", new Rect(0, 0, 1920, 1080),
            new Rect(-3440, -300, 3440, 1440), new Rect(1920, -170, 1080, 1920),
            new Rect(180, 1080, 1440, 900), new Rect(120, -1100, 1800, 1100));
        var six = Screens("Six", new Rect(0, 0, 1920, 1200),
            new Rect(1920, -200, 1080, 1920), new Rect(-2560, -190, 2560, 1440),
            new Rect(40, -1640, 2560, 1440), new Rect(-1320, 1250, 1600, 900),
            new Rect(3000, 240, 3440, 1440));
        var sixRow = Screens("SixRow", new Rect(0, 0, 5120, 1440),
            new Rect(5120, 100, 1280, 720), new Rect(6400, -300, 1080, 1920),
            new Rect(7480, 0, 3440, 1440), new Rect(10920, 120, 2560, 1080),
            new Rect(13480, 60, 1920, 1080));

        var plan = new (string Name, DisplayInfo[] Displays, string? Screenshot)[]
        {
            ("single centered", single, "display-adaptive-one"),
            ("landscape plus portrait right", right, "display-adaptive-two"),
            ("portrait left mirror", left, null),
            ("portrait above offset", stacked, null),
            ("three mixed L shape", triple, null),
            ("four mixed aspect ratios", four, null),
            ("five around center", five, null),
            ("six asymmetric mixed", six, "display-adaptive-six"),
            ("six tight horizontal ultrawide", sixRow, "display-adaptive-six-row"),
        };

        // No real HWND placement, mouse movement, app services, or live settings: the probe host and
        // per-process HKCU override come from RunIconPacks, and the monitor fixture is entirely local.
        Field("_displays").SetValue(window, single);
        surface = PlaylistSurface();
        surface.Title = "DynamicIsland • adaptive monitor map QA";
        surface.Show();
        try
        {
            Method("ShowPanel").Invoke(window, [Enum.Parse(Field("_panel").FieldType, "Flex")]);
            RenderFor(680);
            var open = (Button)window.FlexView.FindName("FlexDisplayRow");
            var close = window.ScreenPickerBack;
            var map = window.DisplayMap;
            var roles = new[] { "Погода", "Discord", "Уведомления", "Часы", "Таймер", "Запись OBS" };
            foreach (var (name, screens, screenshot) in plan)
            {
                Field("_displays").SetValue(window, screens);
                Field("_primaryIndex").SetValue(window, 0);
                var osBefore = screens.Select(d => d.Bounds).ToArray();
                Click(open);
                RenderFor(565);
                Button[] Cards() => map.Children.OfType<Button>().ToArray();
                var cards = Cards();
                Rect MapSurface() => new(new Point(), map.RenderSize);
                Check(map.IsVisible && map.IsHitTestVisible && cards.Length == screens.Length && window.FlexView.Height==488 &&
                      ((MonitorRuler)window.FlexView.FindName("InchesChoices")).IsVisible,
                      $"{name}: fixed-height picker opens every display with visible diagonal scale");
                var boxes = cards.Select(c => BoundsIn(c, map)).ToArray();
                Check(boxes.Select((a, i) => boxes.Skip(i + 1).All(b => Separate(a, b))).All(x => x)
                      && boxes.All(b => ContainsRect(MapSurface(), b)),
                    $"{name}: every rendered card fits the visible canvas without overlap [{string.Join("; ", boxes.Select(b => $"{b.Width:F1}×{b.Height:F1}"))}]");
                Check(boxes.All(b => b.Width >= 24 && b.Height >= 22), $"{name}: all cards keep a usable target on dense arrangements");
                Check(Enumerable.Range(0, screens.Length).All(i => boxes[i].Width > boxes[i].Height == (screens[i].Bounds.Width > screens[i].Bounds.Height)),
                    $"{name}: landscape and portrait remain visually distinct");
                if (screens.Length == 1)
                {
                    var q = boxes[0];
                    Check(q.Width >= 140 && q.Height >= 70 &&
                          Math.Abs(q.Left + q.Width / 2 - map.ActualWidth / 2) <= 3,
                        $"{name}: one large display stays centered");
                }
                else
                {
                    for (int i = 0; i < screens.Length; i++)
                    for (int j = i + 1; j < screens.Length; j++)
                    {
                        if (osBefore[i].Right <= osBefore[j].Left && osBefore[i].Top < osBefore[j].Bottom && osBefore[i].Bottom > osBefore[j].Top)
                            Check(boxes[i].Right <= boxes[j].Left + .9, $"{name}: screen {i + 1} stays to the left of {j + 1}");
                        if (osBefore[i].Left >= osBefore[j].Right && osBefore[i].Top < osBefore[j].Bottom && osBefore[i].Bottom > osBefore[j].Top)
                            Check(boxes[i].Left + .9 >= boxes[j].Right, $"{name}: screen {i + 1} stays to the right of {j + 1}");
                        if (osBefore[i].Bottom <= osBefore[j].Top && osBefore[i].Left < osBefore[j].Right && osBefore[i].Right > osBefore[j].Left)
                            Check(boxes[i].Bottom <= boxes[j].Top + .9, $"{name}: screen {i + 1} stays above {j + 1}");
                        if (osBefore[i].Top >= osBefore[j].Bottom && osBefore[i].Left < osBefore[j].Right && osBefore[i].Right > osBefore[j].Left)
                            Check(boxes[i].Top + .9 >= boxes[j].Bottom, $"{name}: screen {i + 1} stays below {j + 1}");
                    }
                }
                var picker=window.ScreenPicker;
                var toPicker=map.TransformToAncestor(picker);
                var fromPicker=toPicker.Inverse ?? throw new InvalidOperationException("Scaled map needs an inverse transform");
                var mapped=toPicker.TransformBounds(MapSurface());
                Check(mapped.Width<=map.ActualWidth && mapped.Height<=map.ActualHeight &&
                    ContainsRect(new Rect(picker.RenderSize),mapped),
                    $"{name}: Viewbox scales the whole diagram into one visible pointer surface");
                foreach (int i in Enumerable.Reverse(Enumerable.Range(0, screens.Length)))
                {
                    var card = Cards()[i];
                    var number = PackDescendants<TextBlock>(card).SingleOrDefault(t => t.Text == screens[i].Number.ToString());
                    Check(number != null && number.IsVisible && number.FontSize >= 10 &&
                          number.ActualWidth >= 3 && number.ActualHeight >= 10 &&
                          ContainsRect(BoundsIn(card, map), BoundsIn(number, map)),
                        $"{name}: number {i + 1} is fully contained and readable ({number?.FontSize:F1} DIP font; {number?.ActualWidth:F1}×{number?.ActualHeight:F1} DIP glyph)");
                    var rect = BoundsIn(number!, map);
                    Check(InsideCard(map.InputHitTest(new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2)), card) &&
                          AutomationProperties.GetName(card).StartsWith($"Экран {i + 1} ", StringComparison.Ordinal),
                        $"{name}: on-screen number {i + 1} hits its intended named target");
                    var local = new Point(rect.Left + rect.Width/2, rect.Top + rect.Height/2);
                    var pointer = toPicker.Transform(local);
                    var pointerLocal = fromPicker.Transform(pointer);
                    Check((pointerLocal-local).Length<.05 &&
                          MainWindow.MapDrop(boxes,pointerLocal)==i &&
                          InsideCard(picker.InputHitTest(pointer),card),
                        $"{name}: scaled pointer and local drag target both resolve to display {i+1}");
                    var marker=PackDescendants<Border>(card).FirstOrDefault(b=>b.Focusable &&
                        AutomationProperties.GetName(b)==$"Остров · {screens[i].Number}");
                    if(marker!=null)
                    {
                        var markerBounds=BoundsIn(marker,picker);
                        Check(picker.InputHitTest(new Point(markerBounds.Left+markerBounds.Width/2,
                              markerBounds.Top+markerBounds.Height/2)) is DependencyObject markerHit &&
                              (markerHit==marker || marker.IsAncestorOf(markerHit)),
                            $"{name}: drag marker remains hit-testable inside the scaled card for display {i+1}");
                    }
                    var nativeButton = (IInvokeProvider?)new ButtonAutomationPeer(card).GetPattern(PatternInterface.Invoke);
                    Check(nativeButton != null && card.IsEnabled, $"{name}: display {i + 1} supports native UI Automation Invoke");
                    Method("SelectDisplayOnMap").Invoke(window,[i]);
                    RenderFor(72);
                    Check((int)Field("_layoutIndex").GetValue(window)! == i &&
                          close.Content.ToString()!.StartsWith($"ЭКРАН {i + 1}", StringComparison.Ordinal),
                        $"{name}: edit-only route {i + 1} selects the same monitor in the real picker");
                    var visibleRoles = window.ScreenOptions.Children.OfType<ToggleButton>()
                        .Select(AutomationProperties.GetName).ToArray();
                    Check(visibleRoles.SequenceEqual(roles) && window.ScreenOptions.IsVisible,
                        $"{name}: all six role controls remain available for screen {i + 1}");
                }
                Check(screens.Select(d => d.Bounds).SequenceEqual(osBefore), $"{name}: physical display metadata has not changed");

                if (screenshot != null)
                {
                    int selected = screens.Length == 1 ? 0 : screens.Length == 2 ? 1 : screens.Length - 1;
                    Method("SelectDisplayOnMap").Invoke(window,[selected]);
                    RenderFor(220);
                    CaptureIconPage(screenshot);
                }
                if (ReferenceEquals(screens, six))
                {
                    Method("SelectDisplayOnMap").Invoke(window,[1]);
                    RenderFor(135);
                    var rotate = (Button)window.FlexView.FindName("DisplayDiagramOptions");
                    Click(rotate);
                    var angles = (UniformGrid)window.FlexView.FindName("DisplayDiagramRotationChoices");
                    var manual = angles.Children.OfType<RadioButton>().Single(i => Equals(i.Tag, "2"));
                    manual.IsChecked = true;
                    RenderFor(130);
                    var rotated = Cards().Select(c => BoundsIn(c, map)).ToArray();
                    Check(window.FlexView.Height==488 && angles.IsVisible &&
                          !((MonitorRuler)window.FlexView.FindName("InchesChoices")).IsVisible &&
                          rotated.Length == 6 && rotated[1].Width > rotated[1].Height &&
                          rotated.All(b => ContainsRect(MapSurface(), b)) &&
                          rotated.Select((a, i) => rotated.Skip(i + 1).All(b => Separate(a, b))).All(x => x),
                        "six asymmetric mixed: manual 180° reflows the map without overlap");
                    Check(AutomationProperties.GetHelpText(Cards()[1]).Contains("180° вручную") &&
                          screens.Select(d => d.Bounds).SequenceEqual(osBefore),
                        "six asymmetric mixed: rotation only affects the preview");
                    var arrange = (Rect[])Method("DiagramBounds").Invoke(window, null)!;
                    var location = MainWindow.MoveDiagramCard(arrange, 1, new Vector(0, -180));
                    Method("SaveDiagramPosition").Invoke(window, [1, location]);
                    Method("DrawDisplayMap").Invoke(window, null);
                    RenderFor(140);
                    Check(Settings.DiagramOffset(screens[1].Id) != default && Cards().Length == 6 &&
                          Cards().All(c => ContainsRect(MapSurface(), BoundsIn(c, map))) &&
                          screens.Select(d => d.Bounds).SequenceEqual(osBefore),
                        "six asymmetric mixed: drag projection and saved offset redraw all six without moving native windows");
                    CaptureIconPage("display-adaptive-six-rotated");
                }
                Click(close);
                RenderFor(469);
                Check(!window.ScreenPicker.IsVisible && !map.IsVisible && map.Children.Count == 0,
                    $"{name}: Back cleans up the diagram before the next topology");
            }
            Console.WriteLine($"Adaptive display diagram: {plan.Length} topologies, {assertions} assertions.");
            return 0;
        }
        finally { surface.Close(); }
    }
}
