using System.Collections;
using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DynamicIsland;
using Microsoft.Win32;

sealed partial class WindowProbe
{
    int PackStateProbe()
    {
        using var settings = Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey,true)
            ?? throw new InvalidOperationException("Expected private test profile.");
        settings.SetValue("CompactPacks",0,RegistryValueKind.DWord);
        surface=PlaylistSurface();
        surface.Title="DynamicIsland • chooser state QA";
        surface.Show();
        try
        {
            void Check(bool yes,string msg)
            {
                if(!yes) throw new InvalidOperationException(msg);
                Console.WriteLine("OK "+msg);
            }
            var panels=Field("_panel").FieldType;
            var kind=Field("_view").FieldType;
            var pages=(IDictionary)Field("_views").GetValue(window)!;
            void Open(string panel)=>Method("ShowPanel").Invoke(window,[Enum.Parse(panels,panel)]);
            void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
            FrameworkElement Page(string name)=>(FrameworkElement)pages[Enum.Parse(kind,name)]!;
            Open("MiniSettings"); RenderFor(510);
            var mini=Page("MiniSettings");
            var miniBack=PackDescendants<Button>(mini).Single(b=>Equals(b.Content,"МИНИ-ОСТРОВОК"));
            var miniArrow=PackDescendants<Icon>(miniBack).Single();
            var oldShape=PackPixels(miniArrow);
            double width=miniArrow.ActualWidth, height=miniArrow.ActualHeight;
            Open("Look"); RenderFor(550);
            var look=Page("Look");
            Method("ScrollLook").Invoke(window,[50]); RenderFor(850);
            var open=(Button)look.FindName("OpenIconPacks");
            CaptureIconPage("look-packs");
            Click(open); RenderFor(595);
            var chooser=Page("IconPacks");
            var back=(Button)chooser.FindName("IconPacksBack");
            var arrow=PackDescendants<Icon>(back).Single();
            Check(back.Template==miniBack.Template&&width==arrow.ActualWidth&&height==arrow.ActualHeight&&
                oldShape.Any(x=>x>0)&&oldShape.SequenceEqual(PackPixels(arrow)),
                "native Mini arrow has identical dimensions and silhouette");
            Check(chooser.FindName("PackMode")==null&&chooser.FindName("PackSegments")==null&&
                PackDescendants<Button>(chooser).SequenceEqual(new[]{back}),"the obsolete selector has no visual or tab target");
            var list=(RowList)chooser.FindName("IconPackChoices");
            var focused=(RadioButton)chooser.FindName("AnimatedPack");
            var puffy=(RadioButton)chooser.FindName("PuffyPack");
            var scroll=(ScrollViewer)chooser.FindName("IconPackScroll");
            var cards=list.Children.Cast<RadioButton>().ToArray();
            var puffyPeer=(ISelectionItemProvider?)UIElementAutomationPeer.CreatePeerForElement(puffy)
                ?? throw new InvalidOperationException("Missing native radio UIA.");
            puffyPeer.Select();
            RadioButton[] Outlined()=>cards.Where(card=>((SolidColorBrush)((Border)card.Template.FindName("Ring",card)).BorderBrush).Color.A>=0x90).ToArray();
            void One(string step)
            {
                Check(cards.Count(c=>c.IsChecked==true)==1&&puffy.IsChecked==true&&puffyPeer.IsSelected&&
                    Settings.MiniIconPack==IslandIconPack.Puffy&&Outlined().SequenceEqual(new[]{puffy}),step);
            }
            One("only Puffy is selected, persisted, and marked by the solid outline");

            // Simulate native IsKeyboardFocused offscreen using WPF's readonly state key.
            // This exercises the real template trigger without focusing the user's PC.
            var flags=BindingFlags.Static|BindingFlags.NonPublic;
            var focusKey=(DependencyPropertyKey)typeof(UIElement).GetField("IsKeyboardFocusedPropertyKey",flags)!.GetValue(null)!;
            focused.SetValue(focusKey,true);
            chooser.UpdateLayout();
            One("neighbor focus cannot paint a second active outline");
            var focusCue=(Rectangle)((ControlTemplate)focused.FocusVisualStyle.Setters.OfType<Setter>()
                .Single(x=>x.Property==Control.TemplateProperty).Value).LoadContent();
            Check(focusCue.StrokeDashArray.Count==2&&focusCue.Margin.Left>=4&&focusCue.Stroke is not null,
                "keyboard-only focus cue is visible, dashed, and inset from the selected ring");
            focused.ClearValue(focusKey);
            Check((string)back.Content=="НАБОРЫ ИКОНОК","chooser uses uppercase native back caption");
            Check(cards.All(c=>Math.Abs(c.ActualHeight-62)<1)&&scroll.ScrollableHeight<1&&
                Equals(settings.GetValue("CompactPacks"),0),"legacy Large profile opens compact without rewriting its old preference");

            double y=0;
            bool pressing=false,captured=false;
            var ordering=Field("_packOrdering").GetValue(window)!;
            typeof(PackOrdering).GetField("input",BindingFlags.Instance|BindingFlags.NonPublic)!
                .SetValue(ordering,new PackOrdering.PointerInput(_=>y,()=>captured=true,()=>captured=false,()=>pressing,()=>ModifierKeys.None));
            void ButtonEvent(UIElement row,RoutedEvent evt)
            {
                row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=evt});
            }
            void Move(UIElement row,double to)
            {
                y=to;
                row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.PreviewMouseMoveEvent});
            }
            scroll.ScrollToHome();
            RenderFor(75);
            One("compact mode restores the chosen pack without extra outlines");
            double at=puffy.TranslatePoint(new Point(0,puffy.ActualHeight/2),scroll).Y;
            pressing=true;
            y=at;
            ButtonEvent(puffy,Mouse.PreviewMouseDownEvent);
            Move(puffy,at-(puffy.ActualHeight+8));
            var isReordering=typeof(RowList).GetField("_reordering",BindingFlags.Instance|BindingFlags.NonPublic)!;
            Check(captured&&(bool)isReordering.GetValue(list)!,"real routed drag suppresses the traveling pointer highlight");
            One("selected Puffy remains the sole outline while Animated moves aside");
            pressing=false;
            ButtonEvent(list,Mouse.PreviewMouseUpEvent);
            RenderFor(290);
            Check(!captured&&!(bool)isReordering.GetValue(list)!&&list.Children.IndexOf(puffy)<list.Children.IndexOf(focused)
                &&Settings.IconPackOrder=="Dynamic,Puffy,Animated","Puffy lands above Animated, drop persists and releases capture");
            focused.SetValue(focusKey,true);
            One("selected Puffy is the only highlighted pack after drop with neighboring keyboard focus");
            focused.ClearValue(focusKey);
            CaptureIconPage("iconpacks-single-puffy");
            settings.SetValue("CompactPacks",1,RegistryValueKind.DWord);
            Click(back); RenderFor(35); Click(open); RenderFor(525);
            One("quick back/reopen keeps exactly one selected pack on the cached page");
            Click(back); RenderFor(530);
            Check(((TextBlock)look.FindName("PackNameText")).Text=="PuffyPack","Look displays selected pack");
            var fresh=(FrameworkElement)Method("Page").Invoke(new MainWindow(),[Enum.Parse(kind,"IconPacks")])!;
            var restored=(RowList)fresh.FindName("IconPackChoices");
            Check(restored.Children.OfType<RadioButton>().Single(r=>r.IsChecked==true).Tag is IslandIconPack.Puffy
                &&((RadioButton)restored.Children[1]).Tag is IslandIconPack.Puffy&&
                restored.Children.OfType<RadioButton>().All(c=>c.Height==62)&&fresh.FindName("PackMode")==null&&
                Equals(settings.GetValue("CompactPacks"),1),"legacy Compact and freshly opened profiles use the same layout without changing selection or order");
            return 0;
        }
        finally { surface.Close(); }
    }

}
