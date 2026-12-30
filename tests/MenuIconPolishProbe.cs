using System.Collections;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

sealed partial class WindowProbe
{
    static readonly Color TaggedMenuColor = Color.FromArgb(0xe6,0xef,0xf4,0xfc);
    static readonly Brush TaggedMenuInk = new SolidColorBrush(TaggedMenuColor);

    static RenderTargetBitmap MenuArtFrame(Glyph kind,int size,double seconds, Brush ink)
    {
        var visual=new DrawingVisual();
        using (var dc=visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size/24d,size/24d));
            if (!OriginalIconArt.Draw(dc,ink,kind,seconds)) throw new InvalidOperationException("No artwork for "+kind);
            dc.Pop();
        }
        var bmp=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
        bmp.Render(visual);
        return bmp;
    }

    static byte[] FramePixels(BitmapSource bitmap)
    {
        int stride=bitmap.PixelWidth*4;
        var data=new byte[stride*bitmap.PixelHeight];
        bitmap.CopyPixels(data,stride,0);
        return data;
    }

    static List<int> Areas(bool[] cells,int side,bool foreground, bool excludeBorder)
    {
        var seen=new bool[cells.Length];
        var queue=new Queue<int>();
        var results=new List<int>();
        for(int i=0;i<cells.Length;i++)
        {
            if(seen[i]||cells[i]!=foreground) continue;
            queue.Enqueue(i); seen[i]=true;
            int count=0; bool border=false;
            while(queue.TryDequeue(out int p))
            {
                int x=p%side,y=p/side;
                border|=x==0||x==side-1||y==0||y==side-1;
                count++;
                void Push(int xx,int yy)
                {
                    if (xx<0||yy<0||xx>=side||yy>=side) return;
                    int q=yy*side+xx;
                    if (seen[q]||cells[q]!=foreground) return;
                    seen[q]=true; queue.Enqueue(q);
                }
                Push(x-1,y); Push(x+1,y); Push(x,y-1); Push(x,y+1);
            }
            if (!excludeBorder || !border) results.Add(count);
        }
        return results;
    }

    static void CheckCogInk(Action<bool,string> check)
    {
        foreach (int size in new[]{17,18,22,23})
        {
            int kept=int.MaxValue;
            foreach (double t in Enumerable.Range(0,41).Select(i=>i*.04))
            {
                var bits=FramePixels(MenuArtFrame(Glyph.Gear,size,t,TaggedMenuInk));
                int alpha(int i)=>bits[i*4+3];
                var silhouette=Enumerable.Range(0,size*size).Select(i=>alpha(i)>=85).ToArray();
                var holes=Areas(silhouette,size,false,true);
                if(holes.Count==1) kept=Math.Min(kept,holes[0]);
                if(holes.Count!=1 || holes[0]<20 || Areas(silhouette,size,true,false).Count!=1 ||
                    alpha((size/2)*size+size/2)!=0 || Enumerable.Range(0,size*size).Any(i=>alpha(i)>TaggedMenuColor.A))
                    throw new InvalidOperationException($"cog fails single-fill/hole at {size}px phase {t:F2}");
            }
            check(kept>=20,$"one gear and one transparent center with at least {kept}px open at {size}px; 41 frames, no ink overlap");
        }
    }

    static void CheckDiscordEyes(Action<bool,string> check)
    {
        const int size=96;
        byte[] idle=FramePixels(MenuArtFrame(Glyph.DiscordBrand,size,0,TaggedMenuInk));
        byte[] left=FramePixels(MenuArtFrame(Glyph.DiscordBrand,size,.28,TaggedMenuInk));
        byte[] right=FramePixels(MenuArtFrame(Glyph.DiscordBrand,size,.73,TaggedMenuInk));
        byte[] blink=FramePixels(MenuArtFrame(Glyph.DiscordBrand,size,1.15,TaggedMenuInk));
        var tail=FramePixels(MenuArtFrame(Glyph.DiscordBrand,size,1.60,TaggedMenuInk));
        byte A(byte[] p,int x,int y)=>p[(y*size+x)*4+3];
        (double Center,int Area) Eye(byte[] p,int near)
        {
            int n=0; double sum=0;
            for(int x=near-16;x<near+16;x++) for(int y=41;y<62;y++) if(A(p,x,y)<25) { n++; sum+=x; }
            return (n>0?sum/n:near,n);
        }
        for(int eye=32;eye<=64;eye+=32)
        {
            var normal=Eye(idle,eye); var l=Eye(left,eye); var r=Eye(right,eye); var b=Eye(blink,eye);
            check(l.Center<normal.Center-3 && r.Center>normal.Center+3 && b.Area<normal.Area*.25,
                $"Discord eye at {eye} glances left/right and closes as a real aperture");
        }
        int exceptions=0;
        foreach(byte[] frame in new[]{left,right,blink})
            for(int y=0;y<size;y++) for(int x=0;x<size;x++)
                if((x<16||x>78||y<40||y>62)&&Math.Abs(A(idle,x,y)-A(frame,x,y))>5) exceptions++;
        check(exceptions==0,"all visible Discord changes stay inside the eye region; silhouette is stationary");
        check(idle.SequenceEqual(tail),"Discord settles to the exact shared resting brand mark");
        int MaxFrameDelta(double t)
        {
            var a=FramePixels(MenuArtFrame(Glyph.DiscordBrand,size,t-.01,TaggedMenuInk));
            var b=FramePixels(MenuArtFrame(Glyph.DiscordBrand,size,t+.01,TaggedMenuInk));
            return Enumerable.Range(0,size*size).Count(i=>Math.Abs(a[4*i+3]-b[4*i+3])>40);
        }
        double[] phases=[.035,.10,.28,.30,.52,.74,.81,.99,1.15,1.16,1.18,1.38];
        var deltas=phases.Select(t=>(t,pixels:MaxFrameDelta(t))).ToArray();
        string activity=string.Join(", ",deltas.Select(x=>$"{x.t:F3}:{x.pixels}"));
        check(deltas[0].pixels<12&&deltas[^1].pixels<12&&deltas.Max(x=>x.pixels)<145,
            "Discord 20ms frame changes stay continuous (time:changed pixels: "+activity+")");
    }

    static void CheckTimerAndLyricArt(Action<bool,string> check)
    {
        const int size=96;
        byte[] Frame(Glyph kind,double t)=>FramePixels(MenuArtFrame(kind,size,t,TaggedMenuInk));
        var timer=Frame(Glyph.Timer,0);
        var hand=Frame(Glyph.Timer,.58);
        var changed=Enumerable.Range(0,size*size).Where(i=>Math.Abs(timer[i*4+3]-hand[i*4+3])>15).ToArray();
        check(changed.Length>40 && changed.All(i=>i/size>=22&&i/size<=84&&i%size>=18&&i%size<=78) &&
            timer.SequenceEqual(Frame(Glyph.Timer,1.6)),"Timer changes only the cutout hand, then settles to the same fixed dial");
        var type=Frame(Glyph.LyricEffects,0);
        check(!type.SequenceEqual(Frame(Glyph.LyricEffects,.55))&&type.SequenceEqual(Frame(Glyph.LyricEffects,1.60))&&
            !type.SequenceEqual(Frame(Glyph.Lines,0))&&!type.SequenceEqual(Frame(Glyph.Sparkle,0)),
            "Text Effects has independent stroke/sparkle poses and is not the Line Change or generic sparkle icon");
    }

    void CheckClockAndAppearanceGlyphs(Action<bool,string> check)
    {
        var root=(DependencyObject)surface.Content;
        var panels=Field("_panel").FieldType;
        void Open(string name)=>Method("ShowPanel").Invoke(window,[Enum.Parse(panels,name)]);
        static void Hover(Button row)=>row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount)
            { RoutedEvent=Mouse.MouseEnterEvent });
        Button RowOf(Icon glyph)=>PackDescendants<Button>(root).First(row=>PackDescendants<Icon>(row).Contains(glyph));
        Icon Named(string name)=>PackDescendants<Icon>(root).Single(icon=>icon.Name==name);
        var motion=SystemParameters.ClientAreaAnimation;
        static byte[] Rendered(Icon glyph)
        {
            // Snapshot the drawable commands emitted by the real Icon.OnRender;
            // this avoids the off-screen host parent's clipping and opacity.
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()) dc.DrawDrawing(VisualTreeHelper.GetDrawing(glyph));
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(glyph.ActualWidth),(int)Math.Ceiling(glyph.ActualHeight),
                96,96,PixelFormats.Pbgra32);
            bitmap.Render(visual);
            return FramePixels(bitmap);
        }

        // Clock Settings shares the Timer tab index and does not persist
        // LastClockTab. Click the real Timer button after the strip opens.
        Open("ClockSettings"); RenderFor(530);
        var timer=Named("AnimatedTimerTabIcon");
        var timerRow=RowOf(timer);
        check(Equals(timerRow.Tag,"Timer")&&timer.IsVisible&&timer.IsPackMotionActive==motion,
            "actual Timer tab, not the Stopwatch or menu row, cues on Clock entry");
        var timerA=Rendered(timer);
        bool changing=false;
        for(int i=0;i<5;i++)
        {
            RenderFor(88);
            changing|=!timerA.SequenceEqual(Rendered(timer));
        }
        check(timerA.Any(value=>value!=0)&&changing==motion&&timer.RenderTransform.Value.IsIdentity,
            $"real Timer glyph animates its hand without scaling the control (paint {timerA.Count(value=>value!=0)}, changing {changing}, transform {timer.RenderTransform.Value})");
        timerRow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        RenderFor(670);
        check(Field("_view").GetValue(window)?.ToString() is "TimerBig" or "TimerSet","the Timer tab still opens its actual Clock screen");
        RenderFor(850);
        Hover(timerRow);
        check(timer.IsPackMotionActive==motion,"the real Timer tab responds to routed hover");
        Open("Menu"); RenderFor(90);
        check(!timer.IsPackMotionActive,"rapid navigation off the Clock strip cancels Timer motion");

        Open("Look"); RenderFor(552);
        var effects=Named("AnimatedLyricEffectsIcon");
        if (!PageIconEntrance.IsPresented(effects))
        {
            Method("ScrollLook").Invoke(window,[3]);
            RenderFor(450);
        }
        check(PageIconEntrance.IsPresented(effects),"Effects row is inside the real Appearance viewport");
        var effectsRow=RowOf(effects);
        check(effects.IsVisible && effects.OriginalKind==Glyph.LyricEffects &&
            PackDescendants<TextBlock>(effectsRow).Any(t=>t.Text=="Эффекты текста"),
            "Appearance shows the unique glyph on Effects, not Change Line");
        var change=PackDescendants<Button>(root).Single(r=>PackDescendants<TextBlock>(r).Any(t=>t.Text=="Смена строки"));
        check(PackDescendants<Icon>(change).Any(i=>i.Kind==Glyph.Lines&&i.OriginalKind==null),
            "the existing Line Change role remains native Lines");
        RenderFor(1640);
        var rest=Rendered(effects);
        Hover(effectsRow); RenderFor(590);
        check(rest.Any(value=>value!=0)&&effects.IsPackMotionActive==motion&&rest.SequenceEqual(Rendered(effects))!=motion,
            "routed hover animates the distinct Effects strokes and sparkle in its actual Appearance row");
        foreach(var pack in new[]{IslandIconPack.Dynamic,IslandIconPack.Puffy})
        {
            IconPackTheme.SetPack(root,pack); RenderFor(35);
            check(!effects.IsVisible&&!effects.IsPackMotionActive&&!timer.IsVisible,"Animated roles do not render in "+pack);
        }
        IconPackTheme.SetPack(root,IslandIconPack.Animated);
    }

    static void CaptureMenuFrames()
    {
        if (!Environment.GetCommandLineArgs().Contains("--capture-icon-packs") ||
            Environment.GetCommandLineArgs().Contains("--max-scale")) return;
        var canvas=new DrawingVisual();
        var textBrush=Brushes.White;
        var phases=new[]{0d,.28,.52,.73,1.15,1.60};
        using(var dc=canvas.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18,19,22)),null,new Rect(0,0,866,575));
            var font=new Typeface("Segoe UI");
            void Text(string text,double x,double y,double size=16) =>
                dc.DrawText(new FormattedText(text,System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,font,size,textBrush,1),new Point(x,y));
            Text("Animated Island: the actual glyphs at six points in time",24,15,23);
            for(int i=0;i<phases.Length;i++) Text(phases[i].ToString("0.00")+" s",143+i*116,61);
            for(int row=0;row<5;row++)
            {
                var kind=new[]{Glyph.Record,Glyph.Gear,Glyph.DiscordBrand,Glyph.Timer,Glyph.LyricEffects}[row];
                Text(new[]{"OBS","Settings","Discord","Timer","Text Effects"}[row],24,125+row*96);
                for (int i=0;i<phases.Length;i++)
                {
                    double x=134+i*116,y=94+row*96;
                    var bmp=MenuArtFrame(kind,72,phases[i],TaggedMenuInk);
                    dc.DrawImage(bmp,new Rect(x,y,72,72));
                }
            }
        }
        var result=new RenderTargetBitmap(866,575,96,96,PixelFormats.Pbgra32);
        result.Render(canvas);
        var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(result));
        Directory.CreateDirectory(@"out\IconPacksQA");
        using var output=File.Create(@"out\IconPacksQA\menuglyphs-polished-frames.png"); png.Save(output);
    }

    int MenuIconPolish()
    {
        surface=PlaylistSurface(); surface.Title="DynamicIsland 1.36 • menu glyph QA"; surface.Show();
        try
        {
            void Check(bool ok,string label) { if(!ok) throw new InvalidOperationException(label); Console.WriteLine("OK "+label); }
            CheckCogInk(Check);
            CheckDiscordEyes(Check);
            CheckTimerAndLyricArt(Check);
            CaptureMenuFrames();
            var panels=Field("_panel").FieldType;
            var viewType=Field("_view").FieldType;
            var views=(IDictionary)Field("_views").GetValue(window)!;
            var root=(DependencyObject)surface.Content;
            void Open(string name)=>Method("ShowPanel").Invoke(window,[Enum.Parse(panels,name)]);
            void RecordInk(bool active)=>Method("SyncMenuRecordInk").Invoke(window,[active]);
            FrameworkElement V(string name)=>(FrameworkElement)views[Enum.Parse(viewType,name)]!;
            IconPackTheme.SetPack(root,IslandIconPack.Animated);
            Open("Menu"); RenderFor(490);
            var view=(Grid)V("Menu");
            var record=(Icon)view.FindName("MenuRecordIcon");
            var gear=(Icon)view.FindName("SettingsUpdateIcon");
            var discord=PackDescendants<Icon>(view).Single(i=>i.Kind==Glyph.DiscordBrand);
            var classicMark=PackDescendants<System.Windows.Shapes.Path>(view).Single(p=>ReferenceEquals(p.Data,DiscordIconArt.Classic));
            var expectedMotion=SystemParameters.ClientAreaAnimation;
            Check(record.IsPackMotionActive==expectedMotion&&gear.IsPackMotionActive==expectedMotion&&discord.IsPackMotionActive==expectedMotion,
                "all three actual menu roles use native visible page entrance, no explicit test Play");
            Check(discord.IsVisible&&!classicMark.IsVisible&&ReferenceEquals(classicMark.Data,DiscordIconArt.Classic),"one visible Discord shell, shared native Classic asset underneath");
            Check(PackDescendants<Icon>(view).Count(i=>i.Name=="SettingsUpdateIcon"&&i.IsVisible)==1,"Settings has one visible actual control");
            Check(((SolidColorBrush)record.Fill).Color==TaggedMenuColor && ((SolidColorBrush)gear.Fill).Color==TaggedMenuColor,
                "OBS idle returns to exactly its neighbor's Animated row ink");
            Method("UpdateRecord").Invoke(window,null); // clear the design-time elapsed text without an OBS connection
            CaptureIconPage("menuglyphs-polished");
            var updateChevron=(Icon)view.FindName("SettingsUpdateChevron");
            Method("SetUpdateRowInk").Invoke(window,[gear,updateChevron,true]);
            Check(((SolidColorBrush)gear.Fill).Color==Color.FromRgb(0xff,0x9f,0x0a),"synthetic available update preserves orange signaling");
            Method("SetUpdateRowInk").Invoke(window,[gear,updateChevron,false]);
            Check(((SolidColorBrush)gear.Fill).Color==TaggedMenuColor&&
                ((SolidColorBrush)updateChevron.Fill).Color==Color.FromArgb(0x99,0xff,0xff,0xff),
                "no update restores original gear ink and dim directional marker");
            RecordInk(true);
            Check(((SolidColorBrush)record.Fill).Color==Color.FromRgb(0xff,0x45,0x3a),"actual OBS active-state update uses preserved recording red");
            CaptureIconPage("menuglyphs-obs-active");
            RecordInk(false);
            Check(((SolidColorBrush)record.Fill).Color==TaggedMenuColor&&record.ReadLocalValue(Icon.FillProperty)==DependencyProperty.UnsetValue,
                "returning to idle restores style inheritance, no forced Dim override");
            IconPackTheme.SetPack(root,IslandIconPack.Dynamic);
            Check(((SolidColorBrush)record.Fill).Color==Color.FromArgb(0x99,0xff,0xff,0xff)&&classicMark.IsVisible&&!discord.IsVisible,
                "Classic keeps the original gray OBS and static Discord silhouette");
            IconPackTheme.SetPack(root,IslandIconPack.Animated);
            Open("Discord"); RenderFor(490);
            var discordPanel=V("Discord");
            var toggleLogo=PackDescendants<Icon>(discordPanel).Single(i=>i.Kind==Glyph.DiscordBrand);
            Check(toggleLogo.IsVisible&&toggleLogo.IsPackMotionActive==expectedMotion,"Discord toggle row animates natively with no account operation");
            Check(!discord.IsPackMotionActive,"old main-menu Discord animation is canceled when the destination changes");
            Open("Menu"); RenderFor(490);
            Check(ReferenceEquals(view,V("Menu"))&&discord.IsPackMotionActive==expectedMotion,"cached main menu replays brand eyes after reveal");
            RenderFor(1640);
            var button=PackDescendants<Button>(view).Single(x=>PackDescendants<Icon>(x).Contains(discord));
            button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
            Check(discord.IsPackMotionActive==expectedMotion,"actual Discord row reacts to native routed hover using the pack mechanism");
            CheckClockAndAppearanceGlyphs(Check);
            return 0;
        }
        finally { surface.Close(); }
    }
}
