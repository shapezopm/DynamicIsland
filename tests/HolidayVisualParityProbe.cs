using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

internal static partial class HolidayProbe
{
    static void RunVisualParity(MainWindow window,string outDir)
    {
        var args=Environment.GetCommandLineArgs();
        bool baseline=args.Contains("--baseline");
        int side=args.Contains("--parity-left")?2:args.Contains("--parity-right")?3:args.Contains("--parity-bottom")?1:0;
        outDir=Path.Combine(outDir,baseline?"visual-before":side switch{1=>"visual-bottom",2=>"visual-left",3=>"visual-right",_=>"visual-after"});
        Directory.CreateDirectory(outDir);
        var type=typeof(MainWindow);
        FieldInfo F(string key)=>type.GetField(key,Private)!;
        object? Call(string key,params object?[] values)=>type.GetMethod(key,Private)!.Invoke(window,values);
        FrameworkElement Page(string key)=>(FrameworkElement)((IDictionary)F("_views").GetValue(window)!)[Enum.Parse(F("_view").FieldType,key)]!;
        T Part<T>(string page,string key) where T:FrameworkElement => (T)Page(page).FindName(key);
        void Panel(string key)=>Call("ShowPanel",Enum.Parse(F("_panel").FieldType,key));
        void Settle(int ms=570){Pump(ms);window.UpdateLayout();}
        string View()=>F("_view").GetValue(window)!.ToString()!;
        Button Row(string page,string tag)=>Children<Button>(Page(page)).Single(b=>b.Tag as string==tag);
        Rect Box(FrameworkElement element,Visual root)=>element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
        void Shot(string name)
        {
            var root=(FrameworkElement)window.Content;
            Rect bounds=Box(window.Pill,root);
            var clip=window.Pill.TransformToAncestor(root).TransformBounds(window.Pill.Clip.Bounds);
            if(clip.IsEmpty)clip=bounds;
            clip.Inflate(8,7);
            int w=(int)Math.Ceiling(clip.Width), h=(int)Math.Ceiling(clip.Height);
            var brush=new VisualBrush(root){ ViewboxUnits=BrushMappingMode.Absolute, Viewbox=clip,
                ViewportUnits=BrushMappingMode.Absolute, Viewport=new Rect(0,0,w,h), Stretch=Stretch.Fill,
                TileMode=TileMode.None, AlignmentX=AlignmentX.Left, AlignmentY=AlignmentY.Top };
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen())dc.DrawRectangle(brush,null,new Rect(0,0,w,h));
            var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);image.Render(v);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using var dst=File.Create(Path.Combine(outDir,name+".png"));png.Save(dst);
        }
        static T Ancestor<T>(DependencyObject item) where T:DependencyObject
        {
            for(DependencyObject? point=item;point!=null;point=VisualTreeHelper.GetParent(point))
                if(point is T target)return target;
            throw new InvalidOperationException("Missing ancestor: "+typeof(T).Name);
        }
        void Reveal(string page,FrameworkElement row)=>RevealRow(window,Page(page),row,page=="Look"?"ScrollLook":"ScrollHoliday");
        double Angle(Icon icon)=>((RotateTransform)icon.RenderTransform).Angle;
        if(side!=0){
            Settings.Scale=130;
            ((Spring)F("_userScale").GetValue(window)!).Snap(1.3);
            F("_dockSide").SetValue(window,side);Call("UpdateTargets");Settle();
            Check(Math.Abs(window.DockTurn.Angle-DockOrientation.Angle(side,false))<.01,"dock rotation at 130% "+side);
        }
        Shot("01-compact");Panel("Menu");Settle();Click(Row("Menu","Settings"));Settle();
        Check(View()=="Settings","settings via real menu route");Shot("02-settings");
        Click(Row("Settings","MiniSettings"));Settle();
        Check(View()=="MiniSettings","mini settings via native row");Shot("03-mini-settings");
        Panel("Menu");Settle();Click(Row("Menu","Look"));Settle();Shot("04-look");
        var look=Page("Look");
        var size=Part<Scrubber>("Look","SizeSlider");
        var sizeRow=Part<Button>("Look","SizeRow");
        var sizeLabel=((Grid)sizeRow.Content).Children.OfType<TextBlock>().Single();
        var glass=Part<Border>("Look","GlassTiles");
        var glassArrow=Part<Icon>("Look","GlassChevron");
        var glassRow=Ancestor<Button>(glassArrow);
        Reveal("Look",glassRow);Click(glassRow);Settle(105);Shot("05-look-glass-mid");Settle(440);Shot("06-look-glass");
        double referenceHeight=glass.Height;
        var referenceStrip=(UniformGrid)glass.Child;
        var referenceCard=(RadioButton)referenceStrip.Children[0];
        Check(Math.Abs(Angle(glassArrow)-90)<.5 && referenceHeight>0,"native glass opens with restoring chevron");
        Click(glassRow);Settle();
        var entry=Part<Button>("Look","HolidayRow");Reveal("Look",entry);Click(entry);Settle(100);Shot("07-look-to-holiday-mid");Settle(470);Shot("08-holiday");
        Check(View()=="Holiday" && Math.Abs(Page("Holiday").Height-look.Height)<.01 && Math.Abs(Page("Holiday").Width-look.Width)<.01,"holiday shares appearance viewport");
        var trim=Part<Button>("Holiday","HolidayTrim");Reveal("Holiday",trim);Click(trim);Settle(105);Shot("09-holiday-tinsel-mid");Settle(440);Shot("10-holiday-tinsel");
        var trimTiles=Part<Border>("Holiday","HolidayTrimTiles");
        var trimArrow=Part<Icon>("Holiday","HolidayTrimArrow");
        var trimStrip=(UniformGrid)trimTiles.Child;
        var trimCard=(RadioButton)trimStrip.Children[0];
        Check(Math.Abs(trimTiles.Height-referenceHeight)<.01 && Math.Abs(Angle(trimArrow)-90)<.5 &&
            trimStrip.Height==referenceStrip.Height && trimStrip.Margin==referenceStrip.Margin && trimCard.Style==referenceCard.Style,
            "tinsel reuses native glass strip, tile template, dimensions and arrow");
        double maxShellDrift=0;
        var shell=window.Pill.Clip.Bounds;
        void Observe(object? _,EventArgs __)=>maxShellDrift=Math.Max(maxShellDrift,Math.Abs(window.Pill.Clip.Bounds.Height-shell.Height));
        CompositionTarget.Rendering+=Observe;
        try{Click(trim);Pump(85);Click(trim);Settle();}
        finally{CompositionTarget.Rendering-=Observe;}
        Check(trimTiles.IsVisible && Math.Abs(Angle(trimArrow)-90)<.5 && maxShellDrift<.7,"rapid direction reversal preserves page shell and tiles");
        Click(trim);Settle();
        Check(!trimTiles.IsVisible && Math.Abs(Angle(trimArrow))<.5,"collapsed strip and arrow reset");
        var scope=Part<Button>("Holiday","HolidayScope");Reveal("Holiday",scope);Click(scope);Settle();Shot("11-holiday-destinations");
        var rows=Part<RowList>("Holiday","HolidayScopeRows");
        Check(rows.Children.Count==5 && rows.Children.OfType<Button>().All(b=>b.Height==sizeRow.Height),"five scope rows use native row height");
        Call("ScrollHoliday",2);Settle();Shot("12-holiday-edges");
        Check(rows.Children.OfType<Button>().Any(b=>b.RenderTransform is ScaleTransform s && s.ScaleX<.999 && s.ScaleX>=.799),"scope rows use native viewport edge scale");
        Call("ScrollHoliday",-100);Settle();Click(scope);Settle();
        var intensity=Part<Scrubber>("Holiday","HolidayIntensity");
        var intensityRow=Part<Button>("Holiday","HolidayIntensityRow");
        Reveal("Holiday",intensityRow);Settle();Shot("13-holiday-sliders");
        Check(size.Style==intensity.Style && size.Width==intensity.Width && size.Height==intensity.Height && size.Margin==intensity.Margin &&
            Math.Abs(Box(size,sizeRow).Right-Box(intensity,intensityRow).Right)<.01,"slider width, margin and right anchor match Appearance");
        var intensityDigits=Part<Digits>("Holiday","HolidayIntensityText");
        var moveTo=typeof(Scrubber).GetMethod("MoveTo",Private)!;
        moveTo.Invoke(intensity,new object[]{0d});Settle(400);
        Check(intensity.Value==0 && intensityDigits.Text=="0%" && Settings.Holiday.Weather==4,"slider at 0% with native digits");
        moveTo.Invoke(intensity,new object[]{1d});Settle(400);
        Check(intensity.Value==100 && intensityDigits.Text=="100%" && Settings.Holiday.Weather==4,"slider at 100% with native digits");Shot("14-holiday-sliders-max");
        var name=Part<TextBlock>("Holiday","HolidayIntensityLabel");
        double leftGap=Box(name,intensityRow).Left-Box(sizeLabel,sizeRow).Left;
        Console.WriteLine($"RULER slider_native={Box(size,sizeRow)} holiday={Box(intensity,intensityRow)} label_anchor_delta={leftGap:F3}");
        Check(Math.Abs(leftGap)<.01,"slider label uses same left inset as Appearance");
        var sync=type.GetMethod("SyncHoliday",Private,null,new[]{typeof(bool)},null)!;
        double smallest=1;string localeOfSmallest="";
        string[] labels=["Enabled","Scope","Main","WeatherIsland","Discord","Clock","Obs","Tinsel","Lights","Snow","Weather","Intensity","Speed","Wind","Fireworks"];
        string[] values=["Trim","Glow","Flake","Weather"];
        foreach(var locale in WelcomeLanguages.All){
            Settings.UiLanguage=locale.Tag;sync.Invoke(window,new object[]{false});window.UpdateLayout();
            foreach(string part in labels.Select(k=>k+"Label").Concat(values.Select(k=>k+"Value"))){
                var text=Part<TextBlock>("Holiday","Holiday"+part);
                var row=Ancestor<Button>(text);
                double scale=Box(text,row).Height/Math.Max(text.ActualHeight,1);
                if(scale<smallest && text.ActualHeight>1){smallest=scale;localeOfSmallest=locale.Tag+"/"+part;}
                if(!baseline){
                    if(text.FlowDirection!=(locale.Rtl?FlowDirection.RightToLeft:FlowDirection.LeftToRight))
                        throw new InvalidOperationException("incorrect bidi direction "+locale.Tag+"/"+part);
                    bool outer=Ancestor<FrameworkElement>(text)!=null;
                    if(part.EndsWith("Label",StringComparison.Ordinal) && text.TextAlignment!=(locale.Rtl?TextAlignment.Right:TextAlignment.Left))
                        throw new InvalidOperationException("misaligned label "+locale.Tag+"/"+part);
                    if(Math.Abs(scale-1)>.001 && text.ActualHeight>1)
                        throw new InvalidOperationException("local text scaling "+locale.Tag+"/"+part+" "+scale);
                }
            }
            if(!baseline)foreach(var (label,value,rowKey) in new[]{("Tinsel","Trim","Trim"),("Lights","Glow","Glow"),("Snow","Flake","Flake"),("Weather","Weather","Weather")}){
                var row=Part<Button>("Holiday","Holiday"+rowKey);
                var title=Box(Part<TextBlock>("Holiday","Holiday"+label+"Label"),row);
                var suffix=Box(Part<TextBlock>("Holiday","Holiday"+value+"Value"),row);
                if(title.Right>suffix.Left+1)throw new InvalidOperationException("overlap "+locale.Tag+"/"+label);
            }
        }
        Console.WriteLine($"LOCALE minimum_glyph_scale={smallest:F3} at {localeOfSmallest}");
        if(!baseline)Check(smallest>=.999,"44 locales keep native text scale and readable flow direction");
        Settings.UiLanguage="ar";sync.Invoke(window,new object[]{false});Call("ScrollHoliday",-100);Settle();Shot("15-holiday-arabic");
        Settings.UiLanguage="ru";sync.Invoke(window,new object[]{false});Settle();
        var main=Part<Button>("Holiday","HolidayMain");
        Click(scope);Settle(470);
        var discord=Part<Button>("Holiday","HolidayDiscord");
        foreach(var pack in Enum.GetValues<IslandIconPack>()){
            IconPackTheme.SetPack(window.Root,pack);Settle(175);
            Check(Children<Icon>(main).All(icon=>IconPackTheme.GetPack(icon)==pack),"scope inherits icon pack "+pack);
            if(!baseline){
                var classic=Children<System.Windows.Shapes.Path>(discord).Single();
                var packIcon=Children<Icon>(discord).Single();
                Check(classic.IsVisible==(pack==IslandIconPack.Dynamic) && packIcon.IsVisible==(pack!=IslandIconPack.Dynamic),"discord follows native pack-specific logo "+pack);
            }
        }
        IconPackTheme.SetPack(window.Root,IslandIconPack.Dynamic);Settle(180);
        Click(scope);Settle(420);
        var enabled=Part<Button>("Holiday","HolidayEnabled");
        Click(enabled);Settle(530);Shot("16-holiday-enabled");
        Click(enabled);Settle(220);
        Click(Part<Button>("Holiday","HolidayBack"));Settle();Check(View()=="Look","header returns to Appearance");
        Reveal("Look",entry);Click(entry);Settle();Check(Math.Abs(((TranslateTransform)Page("Holiday").FindName("HolidayMove")).Y)<.5,"page reopening resets offset");
        Panel("None");Settle(850);Check(Math.Abs(window.Pill.Clip.Bounds.Height-34)<1,"native collapse returns to compact shell");
    }
}