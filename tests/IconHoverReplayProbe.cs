using System.Collections;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DynamicIsland;

sealed partial class WindowProbe
{
    int PackHoverReplay()
    {
        surface=PlaylistSurface();
        surface.Title="DynamicIsland 1.36 • icon hover timing QA";
        surface.Show();
        try
        {
            const double duration=OriginalIconArt.Duration;
            double now=20;
            bool motion=true;
            UIElement? pointer=null;
            var panels=Field("_panel").FieldType;
            var views=(IDictionary)Field("_views").GetValue(window)!;
            object viewKey=Enum.Parse(Field("_view").FieldType,"Settings");
            IconPackTheme.SetPack((DependencyObject)surface.Content,IslandIconPack.Animated);
            void Check(bool ok,string name) { if(!ok) throw new InvalidOperationException(name); Console.WriteLine("OK "+name); }
            void Open(string name) => Method("ShowPanel").Invoke(window,[Enum.Parse(panels,name)]);
            void Time(double time) { now=time; RenderFor(48); }
            void Enter(Button button)
            {
                pointer=button;
                button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
            }
            void Leave(Button button)
            {
                pointer=null;
                button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent});
            }
            double ReadTiming(Icon icon,string name)=>(double)typeof(Icon).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(icon)!;
            Open("Settings"); RenderFor(560);
            var page=(Grid)views[viewKey]!;
            var holder=new Canvas{IsHitTestVisible=true};
            page.Children.Add(holder);
            (Button Button,Icon Icon) Make(Glyph kind,bool gallery=false)
            {
                var glyph=new Icon(()=>now,owner=>ReferenceEquals(pointer,owner),()=>motion)
                    {Kind=kind,Width=24,Height=24,IsPackGallerySample=gallery};
                var button=new Button{Width=44,Height=44,Content=glyph};
                Canvas.SetLeft(button,60); Canvas.SetTop(button,45);
                holder.Children.Add(button);
                page.UpdateLayout();
                // Quiesce any real entrance cue from adding a new visible icon.
                RenderFor(110);
                Time(now+3);
                return (button,glyph);
            }
            var (row,icon)=Make(Glyph.Gear);
            var idle=PackPixels(icon);
            Check(idle.Any(p=>p>0)&&!icon.IsPackMotionActive,"isolated real Settings row is at exact painted idle");
            double HoverStart()
            {
                Leave(row);
                Time(now+1);
                Enter(row);
                Check(icon.IsPackMotionActive,"idle MouseEnter plays immediately");
                return now;
            }

            double start=HoverStart();
            Time(start+.55); Enter(row);
            Check(ReadTiming(icon,"_packStart")==start,"early hover does not restart the first animation");
            Time(start+duration+.04);
            Check(!icon.IsPackMotionActive,"early hover does not queue another pass");

            start=HoverStart();
            Time(start+1.16);
            Enter(row); Enter(row);
            Check(ReadTiming(icon,"_packStart")==start,"late hover queues without rewinding existing phase");
            Time(start+duration+.02);
            Check(icon.IsPackMotionActive && ReadTiming(icon,"_packStart")==now && idle.SequenceEqual(PackPixels(icon)),
                "one deferred pass begins at the precise resting pose");
            double replay=now;
            Leave(row); Time(replay+.19);
            Check(icon.IsPackMotionActive && !PackPixels(icon).SequenceEqual(idle),"leaving the row after handoff does not cut replay");
            Time(replay+1.20); Enter(row); Enter(row);
            Time(replay+duration+.03);
            Check(!icon.IsPackMotionActive,"repeated hover or holding through replay cannot cause a third cycle");

            start=HoverStart(); Time(start+1.25); Enter(row); Leave(row);
            Time(start+1.38);
            Check(icon.IsPackMotionActive,"MouseLeave clears only queued repeat, not the first motion");
            Time(start+duration+.03);
            Check(!icon.IsPackMotionActive,"real routed MouseLeave cancels unconsumed replay");

            start=HoverStart(); Time(start+1.26); Enter(row); pointer=null;
            Time(start+duration+.03);
            Check(!icon.IsPackMotionActive,"handoff checks the same row is still actually under the pointer");

            start=HoverStart(); now=start+duration+.008; Enter(row); RenderFor(49);
            Check(icon.IsPackMotionActive&&ReadTiming(icon,"_packStart")==now,"hover in the terminal render gap is not lost");
            Time(now+duration+.04);

            start=HoverStart(); Time(start+1.27); Enter(row);
            row.Visibility=Visibility.Collapsed; RenderFor(54);
            Check(!icon.IsPackMotionActive,"hiding the row aborts all pending replay state");
            Time(start+2); row.Visibility=Visibility.Visible; RenderFor(114);
            double visibleAgain=now; Time(visibleAgain+duration+.04);
            Check(!icon.IsPackMotionActive,"revealed row does not carry an old queued replay");

            start=HoverStart(); Time(start+1.23); Enter(row);
            IconPackTheme.SetPack(icon,IslandIconPack.Dynamic);
            Check(!icon.IsPackMotionActive,"switching to classic clears animation and pending replay");
            Enter(row); Time(start+duration+.05);
            Check(!icon.IsPackMotionActive,"classic row never participates in the hover queue");
            // The common RowIcon artwork never gets a decorative lift.
            // Animated's independent geometry timing/replay is exercised above.
            foreach (var pack in new[] { IslandIconPack.Dynamic, IslandIconPack.Puffy })
            {
                Leave(row);
                IconPackTheme.SetPack(icon,pack);
                RenderFor(34);
                var idleGlyph=PackPixels(icon);
                Check(idleGlyph.Any(p=>p>0),pack+" row baseline is visibly painted");
                Enter(row);
                foreach (int lapse in new[] { 45, 70, 120 })
                {
                    RenderFor(lapse);
                    Check(idleGlyph.SequenceEqual(PackPixels(icon)) && !icon.IsPackMotionActive,
                        pack+" remains identical during real routed row hover ("+lapse+")");
                }
                Leave(row);
                RenderFor(45);
                Check(idleGlyph.SequenceEqual(PackPixels(icon)),pack+" stays identical after MouseLeave");
            }
            IconPackTheme.SetPack(icon,IslandIconPack.Animated);

            start=HoverStart(); Time(start+1.24); Enter(row);
            motion=false; Time(start+1.39);
            Check(!icon.IsPackMotionActive,"turning off motion clears the deferred state");
            motion=true; Time(start+duration+.05);
            Check(!icon.IsPackMotionActive,"when motion returns there is no old replay");

            start=HoverStart(); Time(start+1.27); Enter(row);
            icon.Kind=Glyph.Battery; Time(start+duration+.08);
            Check(!icon.IsPackMotionActive,"new glyph kind cannot inherit previous artwork's pending replay");
            icon.Kind=Glyph.Gear;
            start=HoverStart(); Time(start+1.27); Enter(row);
            icon.OriginalKind=Glyph.Quote; Time(start+duration+.08);
            Check(!icon.IsPackMotionActive,"changing original artwork role clears stale replay");
            icon.OriginalKind=null;

            start=HoverStart(); Time(start+1.30); Enter(row);
            Open("MiniSettings"); RenderFor(48);
            Check(!icon.IsPackMotionActive,"native page switch cancels even while outgoing content is still fading");
            Time(start+2);
            Open("Settings"); RenderFor(615);
            Check(ReferenceEquals(page,views[viewKey])&&icon.IsPackMotionActive,"cached page returns with a new independent entrance");
            Time(now+duration+.05);
            Check(!icon.IsPackMotionActive,"returning does not revive the previous page visit's queued replay");

            holder.Children.Remove(row);
            var (gal,wifi)=Make(Glyph.Wifi,gallery:true);
            Enter(gal);
            double end=ReadTiming(wifi,"_rowCueEnd");
            Time(end-.06); Enter(gal);
            Time(end+.01);
            var full=PackPixels(wifi);
            Check(wifi.IsPackMotionActive&&full.Any(x=>x>0),"gallery Wi-Fi's posted replay begins with arcs still fully drawn");
            double handoff=now;
            Time(handoff+.13);
            Check(wifi.IsPackMotionActive&&!full.SequenceEqual(PackPixels(wifi)),"gallery arcs fade toward the anchor instead of snapping away");
            Time(handoff+.37); Time(handoff+.75);
            Check(!wifi.IsPackMotionActive && full.SequenceEqual(PackPixels(wifi)),"gallery composite completes one replay and restores the same silhouette");

            // The same composite under a normal status holder can keep doing
            // its native state changes. It never becomes a hover repeat.
            holder.Children.Remove(gal);
            var (hud,audio)=Make(Glyph.Loud);
            audio.Play(Glyph.Quiet,0);
            Time(now+.15); Enter(hud); Time(now+.43);
            Check(!audio.IsPackMotionActive,"functional sound transitions are not replayed by hovering");
            holder.Children.Remove(hud);

            foreach (var (from,to) in new[] { (Glyph.Quiet,Glyph.Loud), (Glyph.Offline,Glyph.Wifi), (Glyph.VpnOff,Glyph.Vpn) })
            {
                var (statusButton,status)=Make(to);
                IconPackTheme.SetPack(status,IslandIconPack.Dynamic);
                RenderFor(36);
                var settled=PackPixels(status);
                Enter(statusButton);
                RenderFor(92);
                Check(settled.SequenceEqual(PackPixels(status)), "classic status icon ignores row hover: "+to);
                double notice=now;
                status.Play(from,0);
                Time(notice+.07);
                Check(!settled.SequenceEqual(PackPixels(status)), "classic status icon still animates its real notice: "+to);
                Time(notice+.52);
                Check(settled.SequenceEqual(PackPixels(status)), "classic status notice settles on the original art: "+to);
                Leave(statusButton);
                holder.Children.Remove(statusButton);
            }

            Open("IconPacks"); RenderFor(565);
            var packPage=(Grid)views[Enum.Parse(Field("_view").FieldType,"IconPacks")]!;
            var animCard=(RadioButton)packPage.FindName("AnimatedPack");
            var stillCard=(RadioButton)packPage.FindName("DynamicPack");
            animCard.IsChecked=true;
            // Use the actual generated gallery glyph; the template's name
            // scope continues to address that instance even if children change.
            var volume=(Icon)packPage.FindName("AnimatedPackBeat");
            const BindingFlags privateInstance=BindingFlags.Instance|BindingFlags.NonPublic;
            var flags=typeof(Icon);
            flags.GetField("_readClock",privateInstance)!.SetValue(volume,(Func<double>)(()=>now));
            flags.GetField("_isRowUnderMouse",privateInstance)!.SetValue(volume,(Func<UIElement,bool>)(r=>ReferenceEquals(pointer,r)));
            Time(now+duration+.20);
            void EnterCard()
            {
                pointer=animCard;
                animCard.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
            }
            bool Pending()=>(bool)flags.GetField("_replayPending",privateInstance)!.GetValue(volume)!;
            EnterCard();
            double galleryStart=now; Time(galleryStart+1.25); EnterCard();
            Check(!volume.IsPackMotionActive&&!Pending(),"Animated preview stays still on repeated hover");
            stillCard.IsChecked=true;
            Check(!volume.IsPackMotionActive&&!Pending(),"switching packs leaves preview idle");
            Time(galleryStart+duration+.08);
            Check(!volume.IsPackMotionActive,"global pack change prevents replay for the locally Animated preview");
            return 0;
        }
        finally { surface.Close(); }
    }
}
