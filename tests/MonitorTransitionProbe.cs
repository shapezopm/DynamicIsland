using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland;

sealed partial class WindowProbe
{
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetThreadDesktop")]
    static extern IntPtr GetThreadDesktopForCards(uint thread);
    [System.Runtime.InteropServices.DllImport("kernel32.dll",EntryPoint="GetCurrentThreadId")]
    static extern uint GetCurrentThreadIdForCards();
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,EntryPoint="GetUserObjectInformationW")]
    static extern bool GetObjectNameForCards(IntPtr handle,int index,System.Text.StringBuilder name,int bytes,out int used);

    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="PostMessageW")]
    static extern bool PostCardKey(IntPtr hwnd,uint msg,IntPtr key,IntPtr flags);

    int MonitorMotion()
    {
        void Check(bool success, string label)
        {
            if (!success) throw new InvalidOperationException(label);
            Console.WriteLine("OK " + label);
        }
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
        static double X(UIElement element) => element.RenderTransform.Value.OffsetX;
        static bool Near(double a, double b) => Math.Abs(a-b)<.05;

        // A separate layered window, virtual displays, and the isolated HKCU
        // provided by RunIconPacks. Do not move the real pointer or main HWND.
        DisplayInfo[] pair =
        [
            new("MonitorMotion.Left",new Rect(0,0,1800,1020),true){Number=1},
            new("MonitorMotion.Right",new Rect(1800,0,1200,1020),false){Number=2},
        ];
        if(Environment.GetCommandLineArgs().Contains("--min-scale"))
            ((Spring)Field("_userScale").GetValue(window)!).Snap(.85);
        Field("_displays").SetValue(window,pair);
        Settings.Layout(pair[0].Id,1); Settings.Layout(pair[1].Id,0);
        surface=PlaylistSurface();
        surface.Title="DynamicIsland • monitor motion QA";
        surface.Show();
        try
        {
            Type panel=Field("_panel").FieldType;
            Method("ShowPanel").Invoke(window,[Enum.Parse(panel,"Flex")]);
            RenderFor(725);
            var view=window.FlexView;
            var rows=window.FlexRows;
            var picker=window.ScreenPicker;
            var map=window.DisplayMap;
            var mapBand=picker.Children.OfType<FrameworkElement>().Single(element=>element.IsAncestorOf(map));
            var identify=(Button)view.FindName("ScreenNumber");
            var open=(Button)view.FindName("FlexDisplayRow");
            var close=window.ScreenPickerBack;
            var flexHeader=rows.Children[0];
            bool WantsMotion=SystemParameters.ClientAreaAnimation;

            Check(rows.IsVisible && rows.IsHitTestVisible && !picker.IsVisible && Near(view.Height,429),
                "normal Flex page starts with its native header and the 429 DIP shell target");

            Click(open);
            RenderFor(24);
            Check(picker.IsVisible && picker.IsHitTestVisible && !rows.IsHitTestVisible && Near(view.Height,488),
                "opening immediately routes input to the picker and requests its content height");
            Check(Near(X(close),0)&&Near(X(flexHeader),0)&&
                picker.Children.Cast<UIElement>().Where(child=>Grid.GetRow(child)==0).All(child=>Near(X(child),0)),
                "both native headers stay anchored while content moves");
            Check(picker.Children.OfType<FrameworkElement>().Any(e=>Grid.GetRow(e)==0 && e.IsAncestorOf(close) && e.IsAncestorOf(identify) && Near(X(e),0)) && !mapBand.IsAncestorOf(identify),"Identify stays anchored above the moving map, beside Back");
            Check(WantsMotion ? X(mapBand)>0 && X(mapBand)<=56.05 : Near(X(mapBand),0),
                "opening content originates from the right and never travels a screen-width");
            RenderFor(78);
            double forward=X(mapBand);
            Check(WantsMotion ? forward>0 && forward<56 : Near(forward,0),
                "incoming map approaches its rest position smoothly");

            Click(close);
            RenderFor(24);
            double earlyReturn=X(open);
            Check(rows.IsVisible&&rows.IsHitTestVisible&&!picker.IsHitTestVisible&&Near(view.Height,429),
                "Back changes input and shell target before its outgoing opacity finishes");
            Check(Math.Abs(earlyReturn)<=56.05 && Math.Abs(X(mapBand))<=56.05 && Near(X(close),0) && Near(X(flexHeader),0),
                "interrupted reverse keeps all body poses bounded and leaves headers fixed");
            double beforeReopen=X(mapBand);
            Click(open);
            double afterReopen=X(mapBand);
            Check(Near(beforeReopen,afterReopen)||!WantsMotion,
                "quick reopen retargets from the actual displayed map pose, not a new full slide");
            RenderFor(530);
            CaptureIconPage("monitor");
            var closed=(Button)((Grid)((Segments)view.FindName("MonitorClosed")).Parent).Parent;
            var opened=(Button)((Grid)((Segments)view.FindName("MonitorOpen")).Parent).Parent;
            // The common group uses the actual RowList's single moving highlight,
            // not independent hover layers. Keep the six existing tiles outside.
            var group=(RowList)view.FindName("MonitorUnifiedRows");
            var card=(Border)view.FindName("MonitorUnifiedCard");
            FrameworkElement[] groupedRows=[
                (FrameworkElement)view.FindName("MonitorDockRow"),
                (FrameworkElement)view.FindName("MonitorScaleMode"),
                (FrameworkElement)view.FindName("MonitorScaleSurface"),
                closed,opened,(FrameworkElement)view.FindName("DockRotationRow")];
            Check(ReferenceEquals(card.Child,group) && groupedRows.All(row=>card.IsAncestorOf(row)),
                "arrows, mode buttons, scale and three monitor rows belong to one continuous native card");
            Console.WriteLine($"Monitor group actual={group.ActualWidth:F3}x{group.ActualHeight:F3} card={card.ActualWidth:F3}x{card.ActualHeight:F3} dpi={VisualTreeHelper.GetDpi(group).DpiScaleY:F3}");
            foreach (var row in groupedRows)
                Console.WriteLine($"Monitor row {row.Name} {row.ActualWidth:F3}x{row.ActualHeight:F3} y={row.TranslatePoint(new Point(),group).Y:F3}");
            // UseLayoutRounding: 34 logical DIP becomes 42 or 43 physical pixels at 125% DPI.
            double physicalPixel=1/VisualTreeHelper.GetDpi(group).DpiScaleY;
            var nativeRows=new[]{groupedRows[0],closed,opened,groupedRows[^1]};
            Check(nativeRows.All(row=>Math.Abs(row.ActualHeight-34)<=physicalPixel+.05 &&
                Near(row.ActualWidth,group.ActualWidth)) &&
                groupedRows.All(row=>row.ActualHeight>=25 && row.ActualWidth>=group.ActualWidth-16) &&
                groupedRows.Zip(groupedRows.Skip(1),(a,b)=>
                    a.TranslatePoint(new Point(),group).Y+a.ActualHeight<=b.TranslatePoint(new Point(),group).Y+.05).All(x=>x) &&
                groupedRows[^1].TranslatePoint(new Point(0,groupedRows[^1].ActualHeight),group).Y<=group.ActualHeight+physicalPixel+.05,
                "native rows keep full-width hover; added mode and scale rows fit without overlap");
            var choices=(System.Windows.Controls.Primitives.UniformGrid)view.FindName("DockRotationChoices");
            var dock=(FrameworkElement)view.FindName("DockChoices");
            Check(choices.IsVisible && Near(dock.ActualWidth,group.ActualWidth-24),"permanent rotation and full-width arrows");
            Method("SelectDisplayOnMap").Invoke(window,[1]); RenderFor(200);
            var baseline=window.ScreenOptions.TranslatePoint(new Point(),picker).Y;
            foreach(int choice in new[]{1,0})
            {
                ((RadioButton)choices.Children[choice]).IsChecked=true; RenderFor(285);
                Check(choices.IsVisible && Near(view.Height,488) && Near(window.ScreenOptions.TranslatePoint(new Point(),picker).Y,baseline),"rotation keeps activity tiles stationary");
            }
            Method("SelectDisplayOnMap").Invoke(window,[0]); RenderFor(210);
            var lower=window.ScreenOptions;
            string[] labels=["Погода","Discord","Уведомления","Часы","Таймер","Запись OBS"];
            var tiles=lower.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>().ToArray();
            Check(!card.IsAncestorOf(lower) && lower.Columns==3 && lower.Rows==2 &&
                tiles.Select(t=>System.Windows.Automation.AutomationProperties.GetName(t)).SequenceEqual(labels) &&
                tiles.All(t=>ReferenceEquals(t.Style,window.FindResource("MonitorActivityCard")) && t.Margin==new Thickness(3)),
                "all six activity tiles retain their own 3 by 2 grid, order and hit areas");
            Check(card.TranslatePoint(new Point(),picker).Y+card.ActualHeight <= lower.TranslatePoint(new Point(),picker).Y &&
                Math.Abs(lower.ActualHeight-120)<=physicalPixel+.05,"group fits above restored activity tiles without overlap");
            Console.WriteLine("Restored activity sizes: " + string.Join("; ",tiles.Select(t=>$"{t.ActualWidth:F2}x{t.ActualHeight:F2}"))+" DIP");
            Check(tiles.All(t=>Math.Abs(t.ActualWidth-98)<=physicalPixel+.05 && Math.Abs(t.ActualHeight-54)<=physicalPixel+.05),
                "all six cards restore 98 x 54 DIP within device-pixel rounding");
            // The picker must fit inside the shell, not just its own Grid.
            // A stale fixed picker height clipped the last row despite positive tile bounds.
            foreach (var t in tiles)
            {
                var label=PackDescendants<TextBlock>(t).Single();
                var bottom=t.TranslatePoint(new Point(t.ActualWidth/2,t.ActualHeight),window.Pill);
                var inkBottom=label.TranslatePoint(new Point(label.ActualWidth/2,label.ActualHeight),window.Pill);
                Check(window.Pill.Clip.FillContains(bottom) && window.Pill.Clip.FillContains(inkBottom) &&
                    t.TranslatePoint(new Point(0,t.ActualHeight),view).Y<=view.ActualHeight-8,
                    "entire activity tile and text lie inside visible shell: "+label.Text);
            }
            var native=tiles.Cast<MonitorActivityCard>().ToArray();
            foreach(var t in native)
            {
                double midpoint=t.ActualWidth/2;
                bool Centered(FrameworkElement child) => Math.Abs(child.TranslatePoint(new Point(child.ActualWidth/2,0),t).X-midpoint)<.9;
                Check(t.Focusable && Centered(t.Symbol) && Centered(t.Label) && Centered(t.Indicator) &&
                    t.Label.ActualWidth+t.Label.Margin.Left+t.Label.Margin.Right>=t.Label.DesiredSize.Width-.9 &&
                    t.Symbol.TranslatePoint(new Point(0,t.Symbol.ActualHeight),t).Y<=t.Label.TranslatePoint(new Point(),t).Y+.9 &&
                    t.Label.TranslatePoint(new Point(0,t.Label.ActualHeight),t).Y<=t.Indicator.TranslatePoint(new Point(),t).Y,
                    "centered icon, exact label and separate indicator fit: "+t.Label.Text);
            }
            Check(((SolidColorBrush)native[5].Symbol.Fill).Color==Colors.Salmon,"OBS icon keeps its red identity");
            var activity=native[0];
            Color Ink()=>((SolidColorBrush)activity.Indicator.Background).Color;
            double Press()=>((ScaleTransform)activity.Face.RenderTransform).ScaleX;
            double StatusScale()=>((ScaleTransform)activity.Indicator.RenderTransform).ScaleX;
            bool initial=activity.IsChecked==true;
            int originalFlags=Settings.Layout(pair[0].Id);
            var activeInk=(SolidColorBrush)window.FindResource("Green");
            activity.ApplyVisualState(false,false,false,true,false);
            Check(Ink().A==0&&Near(Press(),1)&&Near(StatusScale(),1),"inactive pill is empty and its face is at rest");
            activity.ApplyVisualState(false,true,false,true,WantsMotion);
            RenderFor(50);
            Check(!WantsMotion || (Ink().A>0&&Ink().A<255),"neutral hover fill animates from transparent");
            RenderFor(235);
            Check(Ink()==Color.FromRgb(139,142,146)&&activity.IsChecked==initial && Settings.Layout(pair[0].Id)==originalFlags,
                "neutral hover fills the pill but never changes checked state or settings");
            CaptureIconPage("monitor-card-neutral-hover");
            activity.ApplyVisualState(false,true,true,true,WantsMotion);
            RenderFor(105);
            Check(Near(Press(),.98)&&Near(activity.ActualWidth,tiles[1].ActualWidth),"press compresses only the visual face and preserves the hit rectangle");
            CaptureIconPage("monitor-card-pressed");
            activity.ApplyVisualState(false,false,false,true,WantsMotion);
            RenderFor(285);
            Check(Ink().A==0&&Near(Press(),1),"release/leave after cancellation restores the outline without toggling");
            activity.ApplyVisualState(true,true,false,true,WantsMotion);
            RenderFor(45);
            Check(!WantsMotion||Ink()!=activeInk.Color,"selected feedback transitions rather than jumping");
            RenderFor(210);
            Check(Ink()==activeInk.Color && Math.Abs(StatusScale()-1.22)<.015,"checked feedback fills with green and expands the pill");

            activity.ApplyVisualState(false,true,false,true,WantsMotion);
            RenderFor(40);
            activity.ApplyVisualState(true,false,false,true,WantsMotion);
            RenderFor(260);
            Check(Ink()==activeInk.Color&&Near(StatusScale(),1.22),"interrupted motions settle to the latest state");
            Check(native.All(t=>t.Focusable && ReferenceEquals(t.FocusVisualStyle,window.FindResource("MonitorCardKeyboardCue"))),
                "all six cards keep a separate keyboard-only WPF focus visual");
            activity.ApplyVisualState(false,false,false,false,false);
            Check(activity.Face.Opacity<.5 && Near(Press(),1),"disabled feedback cannot look pressed");
            activity.ApplyVisualState(initial,false,false,true,false);

            // Exercise the real TogglePattern (the same routed checked event as
            // pointer/Space); target secondary monitor to verify local settings.
            Method("SelectDisplayOnMap").Invoke(window,[1]); RenderFor(230);
            // Exercise the same TogglePattern/Checked route for every real card.
            // Keep pointer outside the off-screen test surface; no user cursor or foreground change.
            var mapNodes=map.Children.Cast<UIElement>().ToArray();
            var cardSet=window.ScreenOptions.Children.OfType<MonitorActivityCard>().ToArray();
            // Optional real WPF focus experiment. Only allowed on the named private desktop;
            // it is never activated/switched into the user's session.
            bool privateFocus=Environment.GetCommandLineArgs().Contains("--private-card-focus");
            if(privateFocus)
            {
                var desktop=GetThreadDesktopForCards(GetCurrentThreadIdForCards());
                var name=new System.Text.StringBuilder(256);
                Check(GetObjectNameForCards(desktop,2,name,512,out _) && name.ToString().StartsWith("IslandCardFocusQA-",StringComparison.Ordinal),
                    "focus test uses a separate Windows desktop");
                surface.Activate();
            }
            foreach (var t in cardSet)
            {
                var toggle=(System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(t)!;
                if(privateFocus)
                {
                    System.Windows.Input.Keyboard.Focus(t);
                    Check(t.IsKeyboardFocused && !t.IsMouseOver,"card has actual WPF focus with pointer outside its bounds: "+t.Label.Text);
                }
                bool before=t.IsChecked==true;
                for(int pass=0;pass<2;pass++)
                {
                    toggle.Toggle(); RenderFor(285);
                    Check(map.Children.Cast<UIElement>().SequenceEqual(mapNodes),"activity toggles preserve map nodes");
                    Check(!t.IsMouseOver && t.IsChecked==(pass==0?!before:before) &&
                        cardSet.All(c=>((SolidColorBrush)c.Face.BorderBrush).Color.A==(c.IsChecked==true?47:35)),
                        "post-toggle idle outlines depend only on each card's checked state: "+t.Label.Text+"/"+pass);
                }
            }
            if(privateFocus)
            {
                var t=cardSet[2];
                System.Windows.Input.Keyboard.Focus(t);
                var hwnd=new System.Windows.Interop.WindowInteropHelper(surface).Handle;
                void KeyTap(int key,int scan)
                {
                    if(!PostCardKey(hwnd,0x100,(IntPtr)key,(IntPtr)(1|(scan<<16))) ||
                       !PostCardKey(hwnd,0x101,(IntPtr)key,(IntPtr)unchecked((int)(0xC0000001u|((uint)scan<<16)))))
                        throw new InvalidOperationException("private WM_KEYDOWN/UP failed");
                    RenderFor(250);
                }
                KeyTap(0x09,0x0F);
                Check(cardSet[3].IsKeyboardFocused,"Tab moves keyboard focus to the next activity");
                var f=cardSet[3];
                var layer=System.Windows.Documents.AdornerLayer.GetAdornerLayer(f);
                Check(layer?.GetAdorners(f)?.Any()==true,"keyboard navigation draws its own visible focus adorner");
                bool old=f.IsChecked==true;
                KeyTap(0x20,0x39);
                Check(f.IsChecked!=old,"Space toggles the focused activity once");
                KeyTap(0x20,0x39);
                Check(f.IsChecked==old,"Space can undo the selection");
            }
            // Show two enabled cards, then restore exactly the starting test state.
            var demo=cardSet.Take(2).Select(c=>(System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(c)!).ToArray();
            foreach(var toggle in demo) toggle.Toggle();
            RenderFor(250);
            if(privateFocus) System.Windows.Input.Keyboard.ClearFocus();
            Check(cardSet[0].IsChecked==true && cardSet[1].IsChecked==true &&
                ((SolidColorBrush)cardSet[0].Face.BorderBrush).Color==((SolidColorBrush)cardSet[1].Face.BorderBrush).Color,
                "two independently activated cards settle to the same checked outline");
            CaptureIconPage("monitor-settled-after-clicks");
            foreach(var toggle in demo) toggle.Toggle();
            RenderFor(285);
            var localCard=(MonitorActivityCard)window.ScreenOptions.Children[0];
            var peer=(System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(localCard)!;
            int secondaryFlags=Settings.Layout(pair[1].Id);
            peer.Toggle();
            Check(Settings.Layout(pair[1].Id)==(secondaryFlags^2) && Settings.Layout(pair[0].Id)==originalFlags,
                "native toggle changes exactly the local monitor flag");
            RenderFor(250); CaptureIconPage("monitor-card-enabled");
            peer.Toggle(); peer.Toggle(); peer.Toggle(); RenderFor(250);
            Check(Settings.Layout(pair[1].Id)==secondaryFlags && Settings.Layout(pair[0].Id)==originalFlags,
                "rapid toggles end on the final state without changing the other monitor");
            Method("SelectDisplayOnMap").Invoke(window,[0]); RenderFor(240);
            Check(window.ScreenOptions.Children.OfType<MonitorActivityCard>().Count()==6,
                "switching screens rebuilds six accessible cards");
            var hoverApply=typeof(RowList).GetMethod("ApplyHover",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
            var hoverAdvance=typeof(RowList).GetMethod("Advance",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
            var shape=(RectangleGeometry)typeof(RowList).GetField("_shape",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(group)!;
            var fill=(SolidColorBrush)typeof(RowList).GetField("_fill",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(group)!;
            void AnimateRow(FrameworkElement? row,int frames)
            {
                hoverApply.Invoke(group,[row]);
                for(int frame=0;frame<frames;frame++) hoverAdvance.Invoke(group,[1d/60]);
            }
            AnimateRow(groupedRows[0],55);
            Check(fill.Opacity>=.11 && Near(shape.Rect.Width,group.ActualWidth),
                "native row highlight fills the first segment row");
            double topRow=shape.Rect.Y;
            AnimateRow(opened,4);
            Check(fill.Opacity>=.11 && shape.Rect.Y>=topRow &&
                (!WantsMotion || shape.Rect.Y < opened.TranslatePoint(new Point(),group).Y),
                "hover remains lit while moving from the first to last row");
            AnimateRow(opened,65);
            Check(Math.Abs(shape.Rect.Y-opened.TranslatePoint(new Point(),group).Y)<.7 &&
                Near(shape.Rect.Width,group.ActualWidth),"hover lands at the entire last row");
            CaptureIconPage("monitor-hover");
            AnimateRow(null,65);
            Check(fill.Opacity<.01,"group highlight disappears cleanly when leaving");
            int first=Settings.MonitorContent(pair[0].Id), second=Settings.MonitorContent(pair[1].Id);
            Click(closed);
            Check(Settings.MonitorContent(pair[0].Id)==(first^1) && Settings.MonitorContent(pair[1].Id)==second,"closed choice is local");
            Click(opened);
            Check(Settings.MonitorContent(pair[0].Id)==(first^3),"open choice is independent");
            Click(opened); Click(closed);
            Check(picker.IsVisible && picker.IsHitTestVisible && !rows.IsVisible && map.Children.Count==2
                && window.ScreenOptions.Children.Count==6 && Near(X(mapBand),0),
                "late completion from Back cannot clean up the reopened picker");

            var marker=PackDescendants<Border>(map).Single(element => element.Focusable && element.Child is Border &&
                Equals(System.Windows.Automation.AutomationProperties.GetName(element),"Остров · 1"));
            Check(marker.HorizontalAlignment==HorizontalAlignment.Center && Near(X(marker),0),
                "the island marker stays centered on the selected edge");
            var boxes=MainWindow.MapBounds(pair);
            Check(MainWindow.MapDrop(boxes,new Point(boxes[1].Left+2,boxes[1].Top+3))==1 &&
                MainWindow.MapDrop(boxes,new Point(boxes[1].Right-2,boxes[1].Top+3))==1 &&
                MainWindow.MapDrop(boxes,new Point(-9,-5))==-1,
                "dropping anywhere on a display selects that display, not an offset");
            foreach(string buttonName in new[]{"ScreenInches","DisplayDiagramOptions"})
            {
                var button=(Button)view.FindName(buttonName);
                Click(button); RenderFor(180);
                var inline=(FrameworkElement)view.FindName(buttonName=="ScreenInches"?"InchesPanel":"DisplayDiagramInline");
                CaptureIconPage("monitor-"+buttonName);
                var other=(FrameworkElement)view.FindName(buttonName=="ScreenInches"?"DisplayDiagramInline":"InchesPanel");
                Check(group.IsVisible && inline.IsVisible && inline.ActualHeight>=25 && !other.IsVisible &&
                    Near(view.Height,488) && Near(window.ScreenOptions.TranslatePoint(new Point(),picker).Y,baseline),
                    buttonName+" shows the same fixed-size scale surface and does not move the role cards");
                Click(button); RenderFor(180);
                Check(inline.IsVisible && !other.IsVisible && Near(view.Height,488),
                    "repeating "+buttonName+" does not close or resize the shared scale");
            }

            Click(close);
            RenderFor(24);
            Check(WantsMotion ? X(open)<0 && X(open)>=-56.05 : Near(X(open),0),
                "steady Back brings the parent content from the left with short travel");
            RenderFor(520);
            Check(rows.IsVisible && !picker.IsVisible && rows.IsHitTestVisible && map.Children.Count==0
                && window.ScreenOptions.Children.Count==0 && Near(X(open),0),
                "Back settles once, clears hidden work, and restores the original body transform");

            window.SwitchMonitorSubpage(picker,rows,true,()=>{},animate:false);
            Check(picker.IsVisible&&picker.IsHitTestVisible&&!rows.IsVisible&&Near(X(mapBand),0),
                "reduced motion shows only the destination immediately");
            window.SwitchMonitorSubpage(rows,picker,false,()=>{},animate:false);
            Check(rows.IsVisible&&rows.IsHitTestVisible&&!picker.IsVisible&&Near(X(open),0),
                "reduced-motion Back immediately restores the parent and its input");
            // Exercise the real compact composition and tap route, not just the two
            // persisted flags. No shell, actual track/session, display or cursor is used.
            _ = window.MiniSettingsView;
            Settings.MiniComponents = MiniComponent.Weekday;
            var testTime = new DateTime(2026,1,1,18,24,0);
            var active = Field("_primaryIndex");
            var viewField = Field("_view");
            var panelField = Field("_panel");
            Settings.MonitorContent(pair[0].Id,1); // closed clock, open media
            Settings.MonitorContent(pair[1].Id,2); // closed media, open clock
            foreach (int i in new[]{0,1,0})
            {
                active.SetValue(window,i);
                Method("UpdateMiniIsland").Invoke(window,[testTime,null]);
                bool clock = i == 0;
                Check((window.IdleClock.Visibility == Visibility.Visible) == clock &&
                    (window.IdleWeekday.Visibility == Visibility.Visible) != clock,
                    $"monitor {i+1}: effective closed contents follow this display on switch");
                Check(window.MiniHours.IsChecked == false && window.MiniMinutes.IsChecked == false &&
                    Settings.MiniComponents == MiniComponent.Weekday,
                    "per-screen clock never changes or misrepresents global mini-island preferences");
                foreach (string closedView in new[]{"Idle","Media"})
                {
                    panelField.SetValue(window,Enum.Parse(panelField.FieldType,"None"));
                    viewField.SetValue(window,Enum.Parse(viewField.FieldType,closedView));
                    Method("ToggleOpen").Invoke(window,null);
                    string panelName = panelField.GetValue(window)!.ToString()!;
                    Check(panelName == (i == 1 ? "ClockFace" : "Player"),
                        $"monitor {i+1}: tap from {closedView} selects its own {panelName}");
                    Check(Method("TargetView").Invoke(window,null)!.ToString() == "IdleBig",
                        "no-track player and explicit clock both have a visible expanded fallback");
                }
            }
            return 0;
        }
        finally { surface.Close(); }
    }
}
