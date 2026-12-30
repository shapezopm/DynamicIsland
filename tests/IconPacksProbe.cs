using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using DynamicIsland;

sealed partial class WindowProbe
{
    [DllImport("advapi32.dll")]
    static extern int RegOverridePredefKey(nint key, nint replacement);

    internal static int RunIconPacks()
    {
        // All settings reads, including fallback reads by the comparison profile,
        // are private to this process. No global window hooks or live integrations.
        var args=Environment.GetCommandLineArgs();
        string kind=args.Contains("--player-ios-seek-probe") ? "PlayerIosSeek" : args.Contains("--karaoke-rail-picker-probe") ? "KaraokeRailPicker" : args.Contains("--karaoke-timing-probe") ? "KaraokeTiming" : args.Contains("--mini-progress-probe") ? "MiniProgress" : args.Contains("--colors-check") ? "Color135" :
            args.Contains("--glass-production-pixels-probe") ? "GlassProduction" :
            args.Contains("--display-diagram-adaptive-probe") ? "DisplayAdaptive" :
            args.Contains("--mini-cover-chooser-probe") ? "AppearanceCover" : "IconPacks";
        using var mutex = new Mutex(true, "DynamicIsland." + kind + ".VisualProbe", out bool owns);
        if (!owns) throw new InvalidOperationException("Another " + kind + " probe is running.");
        string id = @"Software\DynamicIsland." + kind + ".Probe." + Guid.NewGuid().ToString("N");
        using var hive = Registry.CurrentUser.CreateSubKey(id, true, RegistryOptions.Volatile);
        // A non-volatile descendant cannot be created below a volatile key.
        // Pre-create both expected paths with the same lifetime as this hive.
        using (var sw = hive.CreateSubKey("Software", true, RegistryOptions.Volatile))
        {
            using var comparison = sw.CreateSubKey("DynamicIsland.Comparison", true, RegistryOptions.Volatile);
            using var main = sw.CreateSubKey("DynamicIsland", true, RegistryOptions.Volatile);
            if (kind == "KaraokeRailPicker")
            {
                int legacy = args.Contains("--legacy-plain") || args.Contains("--saved-ios") ? 0 : 1;
                main.SetValue("KaraokeMd3", legacy, RegistryValueKind.DWord);
                comparison.SetValue("KaraokeMd3", legacy, RegistryValueKind.DWord);
                if (args.Contains("--saved-ios"))
                {
                    main.SetValue("KaraokeRailStyle", 2, RegistryValueKind.DWord);
                    comparison.SetValue("KaraokeRailStyle", 2, RegistryValueKind.DWord);
                    main.SetValue("SeekIos", 1, RegistryValueKind.DWord);
                    comparison.SetValue("SeekIos", 1, RegistryValueKind.DWord);
                }
            }
            if (kind == "GlassProduction")
            {
                using var personalize = sw.CreateSubKey(@"Microsoft\Windows\CurrentVersion\Themes\Personalize", true, RegistryOptions.Volatile);
                personalize.SetValue("EnableTransparency",1,RegistryValueKind.DWord);
            }
        }
        nint hkcu = unchecked((nint)(int)0x80000001);
        if (RegOverridePredefKey(hkcu, hive.Handle.DangerousGetHandle()) != 0)
            throw new InvalidOperationException("Could not isolate the probe settings.");
        try
        {

            if (args.Contains("--display-modes-divider-probe"))
                return RunDisplayModesDivider();
            if (args.Contains("--monitor-stress-probe")) return MonitorStressProbe.Run();
            if (args.Contains("--dock-opacity-probe")) return DockOpacityProbe.Run();
            if (args.Contains("--glass-production-pixels-probe")) return new WindowProbe().GlassProductionPixels();
            var probe = new WindowProbe();
            if (args.Contains("--karaoke-rail-picker-probe")) return probe.KaraokeRailPicker();
            if (args.Contains("--karaoke-timing-probe")) return probe.KaraokeTiming();
            if (args.Contains("--mini-progress-probe")) return probe.MiniProgressProbe();
            if (args.Contains("--lyric-demo-only-probe")) return probe.LyricDemoOnly();
            if (args.Contains("--colors-check"))
            {
                Settings.Lyrics=false;
                Settings.Glass=false;
                var host=probe.PlaylistSurface();
                host.Show();
                var previous=SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(host.Dispatcher));
                try { probe.Tour(_=>{}); return 0; }
                finally { SynchronizationContext.SetSynchronizationContext(previous); host.Close(); }
            }
            if (args.Contains("--mini-cover-chooser-probe")) return probe.MiniCoverChooser();
            if (args.Contains("--karaoke-rail-preview-probe")) return probe.KaraokeRailPreviewAnimation();
            if (args.Contains("--player-ios-seek-probe")) return probe.PlayerIosSeek();
            if (args.Contains("--karaoke-rail-material-probe")) return probe.KaraokeRailMaterial();
            if (args.Contains("--karaoke-header-probe")) return probe.KaraokeHeader();
            if (args.Contains("--player-lyric-offset-chrome-probe")) return probe.PlayerLyricOffsetChrome();
            if (args.Contains("--player-lyric-input-probe")) return probe.PlayerLyricInput();
            if (args.Contains("--player-reading-probe")) return probe.PlayerReading();
            if (args.Contains("--obs-record-layout-probe")) return probe.ObsRecordLayout();
            if (args.Contains("--dock-orientation-probe")) return probe.DockOrientationProbe();
            if (args.Contains("--monitor-motion-probe")) return probe.MonitorMotion();
            if (args.Contains("--display-diagram-probe")) return probe.DisplayDiagramProbe();
            if (args.Contains("--display-diagram-adaptive-probe")) return probe.DisplayDiagramAdaptiveProbe();
            if (args.Contains("--icon-pack-ordering-probe")) return probe.PackOrderingProbe();
            if (args.Contains("--icon-pack-state-probe")) return probe.PackStateProbe();
            if (args.Contains("--icon-hover-replay-probe")) return probe.PackHoverReplay();
            if (args.Contains("--menu-icon-polish-probe")) return probe.MenuIconPolish();
            return probe.IconPacks();
        }
        finally
        {
            if (RegOverridePredefKey(hkcu, 0) != 0) throw new InvalidOperationException("Could not release probe hive.");
            hive.Close();
            Registry.CurrentUser.DeleteSubKeyTree(id, false);
        }
    }

    static IEnumerable<T> PackDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); ++i)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T item) yield return item;
            foreach (var other in PackDescendants<T>(child)) yield return other;
        }
    }

    static byte[] PackPixels(FrameworkElement element)
    {
        var bmp=new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth),(int)Math.Ceiling(element.ActualHeight),96,96,PixelFormats.Pbgra32);
        var dv=new DrawingVisual(); var r=new Rect(element.RenderSize); using(var dc=dv.RenderOpen()) dc.DrawRectangle(new VisualBrush(element){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=r,Stretch=Stretch.Fill},null,r); bmp.Render(dv);
        int stride=bmp.PixelWidth*4;
        var pixels=new byte[stride*bmp.PixelHeight];
        bmp.CopyPixels(pixels,stride,0);
        return pixels;
    }

    static byte[] OriginalArtPixels(Glyph glyph, double seconds)
    {
        const int n=64;
        var dv=new DrawingVisual();
        using(var dc=dv.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(n/24d,n/24d));
            if(!OriginalIconArt.Draw(dc, Brushes.White,glyph,seconds))
                throw new InvalidOperationException("Renderer does not cover "+glyph);
            dc.Pop();
        }
        var bmp=new RenderTargetBitmap(n,n,96,96,PixelFormats.Pbgra32); bmp.Render(dv);
        var pixels=new byte[n*n*4]; bmp.CopyPixels(pixels,n*4,0);
        return pixels;
    }

    static void CheckPackGrid(Action<bool,string> check)
    {
        var kinds = Enum.GetValues<Glyph>().Distinct().Where(g => g != Glyph.LyricEffects).ToArray();
        var board = new DrawingVisual();
        int height = (kinds.Length + 2) / 3 * 38;
        using (var dc = board.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black,null,new Rect(0,0,780,height));
            for (int i=0; i<kinds.Length; i++)
            {
                int x = i / (height/38) * 260, y = i % (height/38) * 38;
                dc.DrawText(new FormattedText(kinds[i].ToString(),System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,new Typeface("Segoe UI"),12,Brushes.LightGray,1),new Point(x+3,y+10));
                foreach (var pack in Enum.GetValues<IslandIconPack>())
                {
                    var icon = new Icon { Kind=kinds[i], OriginalStill=true, Fill=Brushes.White };
                    IconPackTheme.SetPack(icon,pack);
                    icon.Measure(new Size(24,24));
                    icon.Arrange(new Rect(0,0,24,24));
                    var image = new RenderTargetBitmap(24,24,96,96,PixelFormats.Pbgra32);
                    image.Render(icon);
                    var pixels = new byte[24*24*4];
                    image.CopyPixels(pixels,96,0);
                    if (!pixels.Any(v=>v>0)) throw new Exception($"Empty {pack} {kinds[i]}");
                    dc.DrawImage(image,new Rect(x+96+37*(int)pack,y+6,24,24));
                }
            }
        }
        check(true, "all three packs render every distinct Icon role");
        if (!Environment.GetCommandLineArgs().Contains("--capture-icon-packs")) return;
        var result = new RenderTargetBitmap(780,height,96,96,PixelFormats.Pbgra32);
        result.Render(board);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(result));
        Directory.CreateDirectory("out/IconPacksQA");
        using var file = File.Create("out/IconPacksQA/all-icons.png");
        png.Save(file);
    }

    static void CheckOriginalArt(Action<bool,string> check)
    {
        var list=Enum.GetValues<Glyph>().Distinct().Where(OriginalIconArt.HasMotion).ToArray();
        check(list.Length==62,$"all 62 authored animated roles covered (actual {list.Length})");
        var frames=new[]{.17,.3,.48,.67,.84,1.05,1.23};
        foreach(var glyph in list)
        {
            var idle=OriginalArtPixels(glyph,0);
            check(idle.Any(p=>p>0),glyph+" renders independently constructed idle geometry");
            check(frames.Any(t=>!idle.SequenceEqual(OriginalArtPixels(glyph,t))),glyph+" moves during the original cue");
            var last=OriginalArtPixels(glyph,OriginalIconArt.Duration);
            check(idle.Zip(last,(x,y)=>Math.Abs(x-y)).Average()<.6,glyph+" returns to its idle pose");
        }
    }

    void CaptureIconPage(string stem, Action<bool>? dimensions = null)
    {
        if (!Environment.GetCommandLineArgs().Contains("--capture-icon-packs")) return;
        var root=(FrameworkElement)surface.Content;
        root.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth),(int)Math.Ceiling(root.ActualHeight),96,96,PixelFormats.Pbgra32);
        bmp.Render(root);
        var bounds=window.Pill.TransformToAncestor(root).TransformBounds(window.Pill.Clip.Bounds);
        var from=bounds.TopLeft;
        var to=bounds.BottomRight;
        int x=Math.Clamp((int)Math.Floor(from.X)-2,0,bmp.PixelWidth-1), y=Math.Clamp((int)Math.Floor(from.Y)-2,0,bmp.PixelHeight-1);
        int right=Math.Clamp((int)Math.Ceiling(to.X)+2,x+1,bmp.PixelWidth), bottom=Math.Clamp((int)Math.Ceiling(to.Y)+2,y+1,bmp.PixelHeight);
        var crop=new CroppedBitmap(bmp,new Int32Rect(x,y,right-x,bottom-y));
        string dir=Path.Combine(Environment.CurrentDirectory,"out","IconPacksQA");
        Directory.CreateDirectory(dir);
        var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(crop));
        string ending=Environment.GetCommandLineArgs().Contains("--max-scale")?"-max.png":".png";
        using var output=File.Create(Path.Combine(dir,stem+ending)); png.Save(output);
        dimensions?.Invoke(crop.PixelWidth>=320 && crop.PixelHeight is >=266 and <=272);
    }

    void VerifyPackNavigation(Action<bool,string> check)
    {
        bool motion=SystemParameters.ClientAreaAnimation;
        var panels=Field("_panel").FieldType;
        var viewType=Field("_view").FieldType;
        var views=(IDictionary)Field("_views").GetValue(window)!;
        void Open(string name)=>Method("ShowPanel").Invoke(window,[Enum.Parse(panels,name)]);
        FrameworkElement PageAt(string name) => (FrameworkElement)views[Enum.Parse(viewType,name)]!;
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
        bool AnyMoving(FrameworkElement page)=>PackDescendants<Icon>(page).Any(icon=>icon.IsPackMotionActive && icon.CanEnterAnimatedPage);
        Open("Menu"); RenderFor(475);
        var main=(Grid)PageAt("Menu");
        check(AnyMoving(main)==motion,"first lazy menu enters after the visible fade");
        CaptureIconPage("animated-menu-entry");
        Open("Settings"); RenderFor(320);
        var settings=(Grid)PageAt("Settings");
        var gear=PackDescendants<Icon>(settings).First(i=>i.Kind==Glyph.CloudSun);
        check(AnyMoving(settings)==motion && gear.IsPackMotionActive==motion,"native Menu → Settings transition starts a presented, cached-page entrance");
        check(((SolidColorBrush)gear.Fill).Color==Color.FromArgb(0xE6,0xEF,0xF4,0xFC),"Settings RowIcon uses exact original menu ink");
        if(motion)
        {
            var a=PackPixels(gear); RenderFor(118); var b=PackPixels(gear);
            check(a.Any(p=>p>0)&&!a.SequenceEqual(b),"destination glyph pixels change after actual navigation, without calling Play");
        }
        var miniButton=PackDescendants<Button>(settings).Single(b=>Equals(b.Tag,"MiniSettings"));
        Click(miniButton); RenderFor(270);
        check(!AnyMoving(settings),"leaving Settings cancels previous entrance even before the shell settles");
        var mini=(Grid)PageAt("MiniSettings");
        var miniBack=PackDescendants<Button>(mini).First(b=>Equals(b.Content,"МИНИ-ОСТРОВОК"));
        Click(miniBack); RenderFor(320);
        check(ReferenceEquals(settings,PageAt("Settings")) && AnyMoving(settings)==motion,"actual back button replays entrance on cached destination");
        Click(miniButton); RenderFor(20); Click(miniBack); RenderFor(320);
        check(AnyMoving(settings)==motion && !AnyMoving(mini),"rapid interrupted forward/back replays only the final destination");
        RenderFor(1630);
        check(!AnyMoving(settings),"no page entrance frame loop survives after one pass");

        foreach(var route in new (string Panel,string View)[]
        {
            ("Menu","Menu"),("MiniSettings","MiniSettings"),("Look","Look"),
            ("Discord","Discord"),("DiscordVoice","DiscordVoice"),("DiscordPlugin","DiscordPlugin"),
            ("Flex","Flex"),("Actions","Actions"),("Smart","Smart"),("LyricsSettings","LyricsSettings"),("LyricsSources","LyricsSources"),
            ("TimerSet","TimerSet"),("ClockSettings","ClockSettings"),("ClockAlarm","ClockAlarm"),
            ("ClockStopwatch","ClockStopwatch"),("Record","RecordSet"),("IconPacks","IconPacks")
        })
        {
            Open(route.Panel); RenderFor(430);
            if (route.View=="Look") { Method("ScrollLook").Invoke(window,[50]); RenderFor(850); }
            var destination=PageAt(route.View);
            var eligible=PackDescendants<Icon>(destination).Where(i=>i.CanEnterAnimatedPage && PageIconEntrance.IsPresented(i)).ToArray();
            Glyph[] expected = route.View switch
            {
                "Discord" => [Glyph.Headphones,Glyph.Plugins],
                "DiscordPlugin" => [Glyph.CopyPath],
                "MiniSettings" => [Glyph.Calendar],
                "Look" => [Glyph.IconSets],
                _ => []
            };
            foreach (var glyph in expected)
                check(eligible.Any(i=>i.Kind==glyph && i.IsPackMotionActive==motion), route.View+" presents "+glyph);
            if (expected.Length > 0)
            {
                RenderFor(1650);
                var rows = PackDescendants<Button>(destination)
                    .Where(b=>PackDescendants<Icon>(b).Any(i=>expected.Contains(i.Kind))).ToArray();
                foreach (var row in rows)
                    row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
                foreach (var glyph in expected)
                    check(eligible.Any(i=>i.Kind==glyph && i.IsPackMotionActive==motion),route.View+" hover "+glyph);
                CaptureIconPage("hover-"+route.View);
            }
            if (route.View=="IconPacks")
            {
                check(destination.IsVisible && !AnyMoving(destination), "all gallery samples stay still on entry");
            }
            else if(eligible.Length==0)
                check(destination.IsVisible && !AnyMoving(destination),route.View+" has no visible eligible role");
            else
                check(eligible.Any(i=>i.IsPackMotionActive)==motion,route.View+" opens with real eligible cues ("+string.Join(",",eligible.Select(i=>i.Kind).Distinct())+")");
        }
        var look=(Grid)PageAt("Look");
        Open("Look"); RenderFor(1850);
        // A real artwork RowIcon toggled inside an active page exercises the
        // same notification as an inner tab without reentering the view.
        var shown=PackDescendants<Icon>(look).First(i=>i.CanEnterAnimatedPage && PageIconEntrance.IsPresented(i));
        shown.Visibility=Visibility.Collapsed; RenderFor(55); shown.Visibility=Visibility.Visible; RenderFor(130);
        check(shown.IsPackMotionActive==motion,"a revealed icon inside an active tab starts without a window morph");
        Open("Menu"); RenderFor(260);
        var tier=(Grid)PageAt("Menu");
        var red=PackDescendants<Icon>(tier).First(i=>i.Kind==Glyph.Power);
        check(((SolidColorBrush)red.Fill).Color==Color.FromRgb(0xFF,0x45,0x3A),"semantic destructive red keeps its native override");
    }

    int IconPacks()
    {
        surface=PlaylistSurface();
        surface.Title="DynamicIsland 1.36 • Icon packs QA";
        surface.Show();
        try
        {
            void Check(bool ok,string msg) { if(!ok) throw new InvalidOperationException(msg); Console.WriteLine("OK "+msg); }
            CheckOriginalArt(Check);
            CheckPackGrid(Check);
            CheckPuffyArtwork(Check);
            var panels = Field("_panel").FieldType;
            var views = (IDictionary)Field("_views").GetValue(window)!;
            var key = Enum.Parse(Field("_view").FieldType,"IconPacks");
            void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
            bool In(string name) => (string?)Field("_panel").GetValue(window)?.ToString()==name;
            Method("ShowPanel").Invoke(window,[Enum.Parse(panels,"Settings")]); RenderFor(420);
            Check(!views.Contains(key),"catalog not materialized by ordinary Settings");
            Check(PackDescendants<Icon>(window.SettingsView).All(i=>!i.IsPackMotionActive),"Classic settings entry starts no pack animation");
            var entry = PackDescendants<Button>(window.SettingsView).Single(b=>Equals(b.Tag,"MiniSettings"));
            Click(entry); RenderFor(500);
            Check(In("MiniSettings"),"normal Settings button opens Mini");
            Method("ShowPanel").Invoke(window,[Enum.Parse(panels,"Look")]); RenderFor(550);
            Method("ScrollLook").Invoke(window,[50]); RenderFor(850);
            var open=(Button)window.LookView.FindName("OpenIconPacks");
            var bbox=open.TransformToAncestor(window.LookView).TransformBounds(new Rect(open.RenderSize));
            Check(open.IsVisible && bbox.Bottom<=window.LookView.ActualHeight+1 && bbox.Width>100,"last row fits scrolled Look");
            Check(!views.Contains(key),"Look keeps gallery lazy");
            CaptureIconPage("look-packs");
            Click(open); RenderFor(620);
            Check(In("IconPacks") && views.Contains(key),"real entry row and native morph open icon packs");
            var page=(Grid)views[key]!;
            var items=(StackPanel)page.FindName("IconPackChoices");
            var scroll=(ScrollViewer)page.FindName("IconPackScroll");
            var back=(Button)page.FindName("IconPacksBack");
            var basic=(RadioButton)page.FindName("DynamicPack");
            var animated=(RadioButton)page.FindName("AnimatedPack");
            var puffy=(RadioButton)page.FindName("PuffyPack");
            var sample=(Icon)page.FindName("AnimatedPackSample");
            var still=(Icon)page.FindName("DynamicPackSample");
            var hud=PackDescendants<Icon>(window.VolumeView).First();
            var picks=items.Children.OfType<RadioButton>().ToArray();
            Check(picks.SequenceEqual(new[]{basic,animated,puffy}) && picks.All(p=>p.IsEnabled && p.Focusable),"all three installed packs are keyboard-selectable");
            Check(basic.IsChecked==true && animated.IsChecked!=true && Settings.MiniIconPack==IslandIconPack.Dynamic,"defaults to Dynamic Island");
            var galleries=PackDescendants<Canvas>(items).ToArray();
            Check(page.Width==window.MiniSettingsView.Width && Math.Abs(items.ActualWidth-page.ActualWidth+24)<1 &&
                picks.All(c=>Math.Abs(c.ActualHeight-62)<1),"single compact cards use the native width and 12-DIP gutters");
            Check(galleries.Length==3 && galleries.All(g=>g.Children.Count==13 && g.Children.Cast<UIElement>().All(item=>item is Icon)) &&
                still.Kind==Glyph.Loud && sample.Kind==Glyph.Wifi,"all three mosaics reuse complete existing constellation art");
            Check(PackDescendants<TextBlock>(items).Select(t=>t.Text).SequenceEqual(new[]{
                "Dynamic Island","@kotovprojects  ·  v1.0","Animated Island","@kotovprojects  ·  v1.0",
                "PuffyPack","@yzewe  ·  v1.1"}),"compact pack names, authors and versions");
            var header=(RowList)page.FindName("IconPackHeader");
            Rect At(FrameworkElement child,Visual root)=>child.TransformToAncestor(root).TransformBounds(new Rect(child.RenderSize));
            var edge=At(items,page);
            var heading=At(header,page);
            var backLabel=PackDescendants<TextBlock>(back).Single();
            var miniHeader=PackDescendants<Button>(window.MiniSettingsView).First(b=>RowList.GetIsBackAction(b));
            miniHeader.ApplyTemplate();
            var miniLabel=PackDescendants<TextBlock>(miniHeader).Single();
            static double TextWidth(TextBlock label)=>new FormattedText(label.Text,System.Globalization.CultureInfo.CurrentUICulture,
                label.FlowDirection,new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch),
                label.FontSize,Brushes.White,VisualTreeHelper.GetDpi(label).PixelsPerDip).WidthIncludingTrailingWhitespace;
            Check(Math.Abs(edge.Left-12)<.5&&Math.Abs(page.ActualWidth-edge.Right-12)<.5&&Math.Abs(heading.Left-edge.Left)<.5&&Math.Abs(heading.Right-edge.Right)<.5,
                "header and compact cards use the same symmetric gutters");
            Check(PackDescendants<Button>(page).SequenceEqual(new[]{back})&& !PackDescendants<Segments>(page).Any() &&
                backLabel.Text=="НАБОРЫ ИКОНОК"&&backLabel.ActualWidth>=TextWidth(backLabel)-.5,
                "retired view selector is absent; the only ordinary button is the full uppercase back action");
            Check(back.Template==miniHeader.Template&&backLabel.Style==miniLabel.Style&&
                backLabel.FontSize==miniLabel.FontSize&&backLabel.FontFamily==miniLabel.FontFamily&&backLabel.FontWeight==miniLabel.FontWeight,
                "back typography is the existing Mini Island BackButton/Caption");
            Check(items is RowList { FollowRowMotion:true, MatchHighlightToRowWidth:true },"same moving hover surface as Settings");
            var renderRoot=(FrameworkElement)surface.Content;
            var rendered=new RenderTargetBitmap((int)Math.Ceiling(renderRoot.ActualWidth),(int)Math.Ceiling(renderRoot.ActualHeight),
                96,96,PixelFormats.Pbgra32);
            rendered.Render(renderRoot);
            foreach (var card in picks)
            {
                var title=(TextBlock)card.Template.FindName("Title",card);
                var credits=(TextBlock)card.Template.FindName("Credits",card);
                var miniArt=(System.Windows.Controls.Primitives.UniformGrid)card.Template.FindName("MiniArt",card);
                var mosaic=(Viewbox)card.Template.FindName("Mosaic",card);
                var constellation=(Canvas)card.Content;
                var border=(Border)card.Template.FindName("Ring",card);
                var dragHint=card.ToolTip?.ToString();
                var textBounds=At(title,card);
                var artBounds=At(mosaic,card);
                var inViewport=At(card,scroll);
                Check(Math.Abs(card.ActualWidth-items.ActualWidth)<.5&& card.Template.FindName("Grip",card)==null&&dragHint?.Contains("Ctrl")==true &&
                    inViewport.Top>=-.5&&inViewport.Bottom<=scroll.ActualHeight+.5,
                    card.Name+": full draggable row fits vertically with no handle decoration");
                Check(miniArt is { IsVisible:true, Rows:2, Columns:2 }&&miniArt.Children.Count==4&&At(miniArt,card).Right<textBounds.Left,
                    card.Name+": existing left cluster remains separate from text");
                Check(title.ActualWidth>=TextWidth(title)-.5&&credits.ActualWidth>=TextWidth(credits)-.5&&
                    textBounds.Right<artBounds.Left-3&&At(credits,card).Right<artBounds.Left-3,
                    card.Name+": full title and credits fit before right art");
                Check(mosaic is {IsVisible:true, IsHitTestVisible:false }&&mosaic.Opacity<.55&&
                    mosaic.Opacity>.25&&artBounds.Right<card.ActualWidth-5,
                    card.Name+": right mosaic has a subdued, passive, inset surface");
                Check(constellation.Children.OfType<Icon>().All(g=>IconPackTheme.GetPack(g)==(IslandIconPack)card.Tag),
                    card.Name+": every mosaic glyph keeps its own pack");
                var pixelsAt=At(mosaic,renderRoot);
                int x=(int)Math.Ceiling(pixelsAt.Left)+3,y=(int)Math.Ceiling(pixelsAt.Top)+3;
                int w=(int)Math.Floor(pixelsAt.Right)-x-3,h=(int)Math.Floor(pixelsAt.Bottom)-y-3;
                byte[] artRaster=new byte[4*w*h];
                rendered.CopyPixels(new Int32Rect(x,y,w,h),artRaster,4*w,0);
                var brightness=artRaster.Where((_,i)=>i%4==0).ToArray();
                Check(brightness.Max()-brightness.Min()>15,card.Name+": art is visibly painted in the final window raster");
                var artCenter=new Point(artBounds.Left+artBounds.Width/2,card.ActualHeight/2);
                Check(card.InputHitTest(artCenter) is Visual target&&(target==card||card.IsAncestorOf(target))&&
                    target!=mosaic&&!mosaic.IsAncestorOf(target),
                    card.Name+": mouse on actual mosaic still belongs to the whole card");
                Check(card.Template.FindName("Mark",card)==null&&card.Template.FindName("SelectedMark",card)==null&&
                    ((SolidColorBrush)border.BorderBrush).Color.A==(card.IsChecked==true?0xA0:0x14),
                    card.Name+": only the selected ring is prominent");
            }
            CaptureIconPage("iconpacks-single");
            Check(scroll.ScrollableHeight<1 && basic.IsChecked==true,"all three compact rows fit without scrolling");
            Check(PackDescendants<Icon>(animated).All(x=>x.OriginalStill), "Animated mosaic stays decorative without additional hover loops");
            Settings.IconPackOrder="Animated,Dynamic,Puffy";
            var freshPage = (Grid)Method("Page").Invoke(new MainWindow(),[key])!;
            Check(((StackPanel)freshPage.FindName("IconPackChoices")).Children[0]==freshPage.FindName("AnimatedPack"),"fresh page restores saved order");
            Settings.IconPackOrder="";
            Check(((SolidColorBrush)sample.Fill).Color==Color.FromArgb(0xE6,0xEF,0xF4,0xFC)
                && ((SolidColorBrush)still.Fill).Color==Colors.White,"exact original Animated preview ink; Classic remains unchanged");
            Check(scroll.VerticalScrollBarVisibility==ScrollBarVisibility.Hidden && !PackDescendants<System.Windows.Controls.Primitives.ScrollBar>(scroll).Any(b=>b.IsVisible),"no visible scrollbar");
            void KeyOn(RadioButton row,Key k)
            {
                var e=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(row)!,Environment.TickCount,k){RoutedEvent=Keyboard.PreviewKeyDownEvent};
                row.RaiseEvent(e); Check(e.Handled,"keyboard "+k+" handled on pack row");
            }
            var puffySample=(Icon)page.FindName("PuffyPackSample");
            Check(IconPackTheme.GetPack(puffySample)==IslandIconPack.Puffy,"Puffy artwork is local before choosing it");
            KeyOn(basic,Key.End); RenderFor(405);
            Check(puffy.IsChecked==true && Settings.MiniIconPack==IslandIconPack.Puffy && IconPackTheme.GetPack(hud)==IslandIconPack.Puffy,"End selects Puffy and updates actual mounted HUD");
            var extent=puffy.TransformToAncestor(scroll).TransformBounds(new Rect(puffy.RenderSize));
            Check(scroll.VerticalOffset<1 && extent.Bottom<=scroll.ActualHeight+2 && extent.Top>=-1,"third row remains fully visible without scrolling");
            Check(IconPackTheme.GetPack((DependencyObject)new MainWindow().Content)==IslandIconPack.Puffy,"Puffy restored from isolated saved profile");
            var ring=(Border)puffy.Template.FindName("Ring",puffy);
            Check(((SolidColorBrush)ring.BorderBrush).Color.A>=0x86,"actual selection ring visible for Puffy");
            CaptureIconPage("puffy-chooser");
            Click(back); RenderFor(400); Click(open); RenderFor(480);
            Check(puffy.IsChecked==true && Settings.MiniIconPack==IslandIconPack.Puffy,"Puffy checked when chooser reopened");
            Method("ShowPanel").Invoke(window,[Enum.Parse(panels,"Menu")]); RenderFor(470);
            var menu=(FrameworkElement)views[Enum.Parse(key.GetType(),"Menu")]!;
            var obs=(Icon)menu.FindName("MenuRecordIcon");
            var discord=PackDescendants<Icon>(menu).Single(i=>i.Kind==Glyph.DiscordBrand);
            var classicBrand=PackDescendants<System.Windows.Shapes.Path>(menu).Single(p=>ReferenceEquals(p.Data,DiscordIconArt.Classic));
            Check(discord.IsVisible && !classicBrand.IsVisible && ((SolidColorBrush)obs.Fill).Color==Colors.White,"Puffy menu: one brand row and white idle OBS");
            Method("UpdateRecord").Invoke(window,null); // remove design-time elapsed label; no real OBS session
            CaptureIconPage("puffy-menu");
            Method("SyncMenuRecordInk").Invoke(window,[true]);
            Check(((SolidColorBrush)obs.Fill).Color==Color.FromRgb(255,69,58),"recording state uses red in Puffy");
            Method("SyncMenuRecordInk").Invoke(window,[false]);
            Method("ShowPanel").Invoke(window,[Enum.Parse(panels,"IconPacks")]); RenderFor(450);
            KeyOn(puffy,Key.Up); RenderFor(530);
            Check(animated.IsChecked==true && Settings.MiniIconPack==IslandIconPack.Animated,"Up from Puffy returns directly to Animated");
            KeyOn(animated,Key.Home); RenderFor(210);
            KeyOn(basic,Key.Down); RenderFor(540);
            Check(animated.IsChecked==true && basic.IsChecked!=true && Settings.MiniIconPack==IslandIconPack.Animated, $"Down selects Animated (basic={basic.IsChecked}, animated={animated.IsChecked}, persisted={Settings.MiniIconPack})");
            Check(IconPackTheme.GetPack(hud)==IslandIconPack.Animated && IconPackTheme.GetPack(still)==IslandIconPack.Dynamic,"real volume HUD inherits live pack; default artwork preview stays independent");
            var peer=new RadioButtonAutomationPeer(animated);
            var selection=(ISelectionItemProvider)peer.GetPattern(PatternInterface.SelectionItem)!;
            selection.Select(); selection.Select();
            Check(animated.IsChecked==true && In("IconPacks"),"UI Automation radio selection is idempotent");
            // The sample is the same native drawing control the volume/network HUD uses.
            Check(!still.PlayPackPreview(),"classic sample does not play additional pack cues");
            RenderFor(1650); CaptureGallery();
            Check(!sample.PlayPackPreview() && !sample.IsPackMotionActive,"gallery Wi-Fi remains still");
            // Exercise a real production button (not a catalog preview) on the active surface.
            var host=(FrameworkElement)surface.Content;
            var gear=new Icon{Kind=Glyph.Gear,Width=17,Height=17};
            var gearButton=new Button{Content=gear,Width=44,Height=44,HorizontalAlignment=HorizontalAlignment.Left};
            page.Children.Add(gearButton); page.UpdateLayout(); RenderFor(90);
            RenderFor(1700); gearButton.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
            Check(gear.IsPackMotionActive==SystemParameters.ClientAreaAnimation,"normal native button receiving mouse entry plays active pack");
            gearButton.Visibility=Visibility.Collapsed; RenderFor(16);
            Check(!gear.IsPackMotionActive,"hidden icon stops animation immediately");
            page.Children.Remove(gearButton);
            // Simulate a tighter available viewport without changing the user's screen.
            scroll.Height=170; scroll.VerticalAlignment=VerticalAlignment.Top; page.UpdateLayout();
            scroll.ScrollToHome(); RenderFor(60);
            var wheel=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,-480){RoutedEvent=Mouse.PreviewMouseWheelEvent};
            scroll.RaiseEvent(wheel); RenderFor(540);
            Check(wheel.Handled && scroll.VerticalOffset>0,"real mouse-wheel handler scrolls an overflowing card list");
            var endWheel=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,-1440){RoutedEvent=Mouse.PreviewMouseWheelEvent};
            scroll.RaiseEvent(endWheel); RenderFor(760);
            var last=puffy.TransformToAncestor(scroll).TransformBounds(new Rect(puffy.RenderSize));
            Check(endWheel.Handled && scroll.ScrollableHeight>0 && scroll.VerticalOffset>0 && last.Bottom<=scroll.ActualHeight+2 && last.Top>=-2,
                $"smaller viewport scrolls to final complete row without a visible rail (offset {scroll.VerticalOffset}, bottom {last.Bottom})");
            scroll.ClearValue(FrameworkElement.HeightProperty); scroll.ClearValue(FrameworkElement.VerticalAlignmentProperty); scroll.ScrollToHome(); RenderFor(80);
            KeyOn(animated,Key.Home); RenderFor(100);
            Check(basic.IsChecked==true && IconPackTheme.GetPack(hud)==IslandIconPack.Dynamic && Settings.MiniIconPack==IslandIconPack.Dynamic,"Home restores native pack and HUD");
            selection.Select(); RenderFor(120);
            Check(IconPackTheme.GetPack(hud)==IslandIconPack.Animated,"automation activation updates the real HUD");
            var fresh=new MainWindow();
            Check(IconPackTheme.GetPack((DependencyObject)fresh.Content)==IslandIconPack.Animated,"freshly constructed island restores the saved pack");
            void CaptureGallery()
            {
                if (!Environment.GetCommandLineArgs().Contains("--capture-icon-packs")) return;
                FocusManager.SetFocusedElement(surface,null);
                Keyboard.ClearFocus();
                RenderFor(100);
                CaptureIconPage("animated-original-icons", check=>Check(check,"saved cropped Island visual (no desktop)"));
            }
            Click(back); RenderFor(55); Click(open); RenderFor(50); Click(back); RenderFor(600);
            Check(In("Look") && open.IsVisible,"rapid back/reopen/back returns to Look");
            Click(open); RenderFor(500);
            Check(ReferenceEquals(page,views[key]) && animated.IsChecked==true,"reopen reuses same page and selection");
            Field("_hovered").SetValue(window,true); Method("QueueNavigateBack").Invoke(window,null); RenderFor(450);
            Check(In("Look"),"back target is Look");
            VerifyPackNavigation(Check);
            CheckPuffyMedia(Check);
            return 0;
        }
        finally { surface.Close(); }
    }
}
