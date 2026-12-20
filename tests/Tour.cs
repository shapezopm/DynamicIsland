using DynamicIsland;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Reflection;
sealed partial class WindowProbe
{
    void Tour(Action<string> report)
    {
        var views=(System.Collections.IDictionary)Field("_views").GetValue(window)!;
        void Go(string page)
        {
            Method("MorphTo").Invoke(window,[Enum.Parse(Field("_view").FieldType,page)]);
            RenderFor(280);
            report(page);
        }
        if (Environment.GetCommandLineArgs().Contains("--menu-check"))
        {
            var enabled = typeof(Settings).GetField("_activities", BindingFlags.Static | BindingFlags.NonPublic)!;
            var saved = enabled.GetValue(null);
            Go("Menu");
            try
            {
                foreach (bool on in new[]{false,true,false})
                {
                    enabled.SetValue(null,on);
                    Method("UpdateSwitches").Invoke(window,[false]);
                    RenderFor(100);
                    if (((Button)window.MenuView.FindName("OperationsRow")).IsVisible != on) throw new Exception("Operations visibility");
                }
            }
            finally { enabled.SetValue(null,saved); Method("UpdateSwitches").Invoke(window,[false]); }
            Go("Actions");
            Go("Look");
            Method("GlassRow_Click").Invoke(window,[window,new RoutedEventArgs()]);
            RenderFor(550);
            if (!window.GlassStrip.IsVisible) throw new Exception("Glass previews");
            bool frames=Environment.GetCommandLineArgs().Contains("--frames");
            void Shot(string name)
            {
                var root=(FrameworkElement)window.Content;
                var img=new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
                img.Render(root);
                var crop=new System.Windows.Media.Imaging.CroppedBitmap(img,new Int32Rect(img.PixelWidth/2-195,0,390,Math.Min(460,img.PixelHeight)));
                var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(crop));
                using var output=System.IO.File.Create(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"IslandFrame-"+name+".png"));
                encoder.Save(output);
            }
            void Observe(string name)
            {
                if(!frames)
                {
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    var gaps=new List<double>();
                    double last=0;
                    void Tick(object? sender,EventArgs args)
                    {
                        double now=clock.Elapsed.TotalMilliseconds;
                        gaps.Add(now-last);
                        last=now;
                    }
                    CompositionTarget.Rendering+=Tick;
                    try { RenderFor(480); }
                    finally { CompositionTarget.Rendering-=Tick; }
                    gaps.Sort();
                    if(gaps.Count>0) Console.WriteLine($"{name} intervals={gaps.Count} median={gaps[gaps.Count/2]:F1}ms p95={gaps[(int)(.95*gaps.Count)]:F1}ms max={gaps.Last():F1}ms");
                    return;
                }
                RenderFor(85); Shot(name+"1");
                RenderFor(65); Shot(name+"2");
                RenderFor(360); Shot(name+"3");
            }
            if(frames)Shot("glass");
            if (window.GlassStrip.Children.Count != 3) throw new Exception("Glass count");
            if (Environment.GetCommandLineArgs().Contains("--glass-clicks") && !Settings.Glass && !Settings.LiquidGlass && !Settings.TransparentGlass)
            {
                try
                {
                    foreach (RadioButton tile in window.GlassStrip.Children)
                    {
                        tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        RenderFor(300);
                        if (!Settings.Glass || tile.IsChecked!=true || window.GlassText.Text!=(string)tile.Tag || GlassSession.Active)
                            throw new Exception("Glass on: "+tile.Tag);
                        tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        RenderFor(300);
                        if (Settings.Glass || tile.IsChecked==true || window.GlassText.Text!="Выкл")
                            throw new Exception("Glass off: "+tile.Tag);
                        Console.WriteLine("OK toggle "+tile.Tag);
                    }
                }
                finally
                {
                    Settings.Glass=false;
                    Settings.LiquidGlass=false;
                    Settings.TransparentGlass=false;
                }
            }
            if (Environment.GetCommandLineArgs().Contains("--transparent-check"))
            {
                const BindingFlags flags=BindingFlags.NonPublic | BindingFlags.Static;
                typeof(Settings).GetField("_glass",flags)!.SetValue(null,true);
                typeof(Settings).GetField("_liquidGlass",flags)!.SetValue(null,false);
                typeof(Settings).GetField("_transparentGlass",flags)!.SetValue(null,true);
                Method("SyncGlass").Invoke(window,[false]);
                Method("RefreshLookPage").Invoke(window,null);
                RenderFor(320);
                if (!GlassSession.NativeGlass || GlassSession.Active || window.GlassText.Text!="Прозрачное")
                    throw new Exception("Standalone transparent glass");
                if(frames)
                {
                    var dots=typeof(Settings).GetField("_dots",flags)!;
                    var prism=typeof(Settings).GetField("_prism",flags)!;
                    var before=(dots.GetValue(null),prism.GetValue(null));
                    for(int i=0;i<3;i++)
                    {
                        dots.SetValue(null,i==1);
                        prism.SetValue(null,i==2);
                        Method("RefreshLookPage").Invoke(window,null);
                        foreach(RadioButton tile in window.GlassStrip.Children) ((GlassPreview)tile.Content).InvalidateVisual();
                        RenderFor(60); Shot("transparent"+i);
                    }
                    dots.SetValue(null,before.Item1); prism.SetValue(null,before.Item2);
                }
            }
            Go("Mixer");
            var mixer=window.MixerPage;
            if (mixer.Master.Content == null && mixer.Apps.ItemsSource == null) throw new Exception("Mixer not initialized");
            void OpenSources() => mixer.EditSources.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RenderFor(350); OpenSources(); Observe("sources"); mixer.BackFromSources(); Observe("mixer");
            OpenSources(); RenderFor(90);
            if (!mixer.BackFromSources()) throw new Exception("Mixer back");
            RenderFor(80); OpenSources(); RenderFor(540);
            if (!mixer.Management.IsVisible || mixer.ChannelPage.IsVisible) throw new Exception("Mixer interrupted");
            mixer.BackFromSources(); RenderFor(540);
            if (mixer.Management.IsVisible || !mixer.ChannelPage.IsVisible) throw new Exception("Mixer close");
            Field("_displays").SetValue(window,Native.Displays());
            Method("ShowPanel").Invoke(window,[Enum.Parse(Field("_panel").FieldType,"Flex")]);
            RenderFor(700);
            if(frames) Shot("modes");
            if (Environment.GetCommandLineArgs().Contains("--mode-check"))
            {
                var field=typeof(Settings).GetField("_mode",BindingFlags.Static|BindingFlags.NonPublic)!;
                var savedMode=field.GetValue(null);
                var glass=(Glass)Field("_glass").GetValue(window)!;
                var buttons=window.FlexRows.Children.OfType<RadioButton>().ToArray();
                if (buttons.Length!=3) throw new Exception("Mode controls");
                try
                {
                    foreach(var mode in new[]{IslandMode.Game,IslandMode.Economy,IslandMode.Normal})
                    {
                        field.SetValue(null,mode);
                        Method("ApplyWorkMode").Invoke(window,null);
                        RenderFor(580);
                        if (buttons.Single(b=>b.IsChecked==true).Tag.ToString()!=mode.ToString() ||
                            glass.IsOn != Settings.GlassEnabled || (Settings.GameMode && window.Eq.Visibility==Visibility.Visible))
                            throw new Exception("Mode "+mode);
                        Console.WriteLine("OK mode "+mode);
                    }
                }
                finally { field.SetValue(null,savedMode); Method("ApplyWorkMode").Invoke(window,null); }
                if (!MainWindow.CanInterrupt(true,true,true,true) || MainWindow.CanInterrupt(false,true,false,false))
                    throw new Exception("Game interruptions");
            }
            foreach(int delay in new[]{90,540})
            {
                Method("PickScreen").Invoke(window,null); if(delay==540)Observe("monitor"); else RenderFor(delay);
                if (!window.ScreenPicker.IsVisible) throw new Exception("Monitor open");
                Method("CloseScreenPicker").Invoke(window,null); if(delay==540)Observe("flex"); else RenderFor(540);
                if (window.ScreenPicker.IsVisible || !window.FlexRows.IsVisible) throw new Exception("Monitor close");
            }
            Method("ShowPanel").Invoke(window,[Enum.Parse(Field("_panel").FieldType,"Menu")]);
            RenderFor(450);
            Method("Island_MouseLeave").Invoke(window,[window,null]);
            RenderFor(100);
            Method("Island_MouseEnter").Invoke(window,[window,null]);
            RenderFor(610);
            if(Field("_panel").GetValue(window)?.ToString()!="Menu") throw new Exception("Reentry failed");
            Method("Island_MouseLeave").Invoke(window,[window,null]);
            RenderFor(800);
            if(Field("_panel").GetValue(window)?.ToString()!="None") throw new Exception("Collapse failed");
            Console.WriteLine("OK pointer leave, reentry and collapse");
            Console.WriteLine("OK menu and nested transitions");
            return;
        }
        Console.WriteLine($"Initial pages={views.Count}");
        bool heavy = Environment.GetCommandLineArgs().Contains("--heavy");
        if (heavy)
        {
            Method("UpdateSwitches").Invoke(window,[false]);
            Method("SyncAccent").Invoke(window,[false]);
            foreach (var m in new[]{"RefreshLookPage","RefreshUpdatePage","SyncShelf","SyncRecord","SyncWeather","RefreshBrowserLikesStatus","SyncDiscordTexts"})
                Method(m).Invoke(window,null);
            report("Startup");
            Console.WriteLine($"Ready pages={views.Count}");
        }
        CheckPlayer(report);
        using var pointer = new PointerLyric((FontFamily)window.FindResource("Display"),()=>false);
        static IEnumerable<DependencyObject> Tree(DependencyObject root)
        {
            yield return root;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var c in Tree(VisualTreeHelper.GetChild(root,i))) yield return c;
        }
        void Click(string parent, string caption, string expected)
        {
            Go(parent);
            var view=(FrameworkElement)views[Enum.Parse(Field("_view").FieldType,parent)]!;
            var button=Tree(view).OfType<Button>().FirstOrDefault(b=>Tree(b).OfType<TextBlock>().Any(t=>t.Text==caption));
            if(button==null || !button.IsEnabled) throw new Exception("Unavailable: "+caption);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RenderFor(370);
            if(Field("_view").GetValue(window)?.ToString()!=expected) throw new Exception("Didn't reach "+expected);
            report("Click-"+expected);
        }
        if(heavy)
        {
            Click("Settings","Активности","Actions");
            Click("Actions","Ваши лайки","Integrations");
            if (Settings.Activities) Click("Menu","Текущие операции","Activities");
            Click("Settings","Экран и режимы","Flex");
            Click("Settings","Текст песен","LyricsSettings");
            Click("Settings","Мини-островок","MiniSettings");
            Click("Menu","Оформление","Look");
            Click("Menu","Микшер звука","Mixer");
            Click("Menu","Discord","Discord");
            Click("Discord","Сообщения","DiscordMessages");
            Click("Discord","Звонок","DiscordVoice");
            var media = (MediaService)Field("_media").GetValue(window)!;
            var clock = (PlaybackClock)typeof(MediaService).GetField("_clock", Flags)!.GetValue(media)!;
            var playing = typeof(MediaService).GetProperty("IsPlaying")!;
            playing.SetValue(media,true);
            clock.SetPlayback(true,1);
            typeof(Settings).GetField("_textEffect", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, LyricFx.Glow);
            for(int i=0;i<12;i++)
            {
                clock.AnchorPosition(TimeSpan.FromSeconds(i%8*2+.1));
                Go("MediaBig");
                Method("StartSeekLoop").Invoke(window,null);
                typeof(Settings).GetField("_pointerLyricShape",BindingFlags.NonPublic|BindingFlags.Static)!.SetValue(null,(PointerLyricShape)(i%2));
                pointer.ShowLine("Строка "+i+"  •  Слышишь музыку за окном",.1,2.4);
                RenderFor(150);
                Go("Karaoke");
                var page=window.KaraokePage;
                var lines=Enumerable.Range(0,i%3==0 ? 420 : 100).Select(n=>new LyricsService.Line(TimeSpan.FromSeconds(2*n),$"Снова за окном искрится свет {i} / {n}")).ToArray();
                var duration=TimeSpan.FromSeconds(2*lines.Length);
                foreach(int n in new[]{0,2,34,lines.Length-2,5,20,1})
                {
                    var at=lines[n].Time+TimeSpan.FromSeconds(.8);
                    page.Update($"Тест {i}",true,false,duration,at,n,lines);
                    page.UpdateTime(at,duration);
                    page.Fill(at);
                    page.ScrollBy(200);
                    page.FollowCurrent();
                    RenderFor(55);
                }
                report("Mix-"+i);
            }
            playing.SetValue(media,false);
            clock.SetPlayback(false,1);
            pointer.ShowLine("",0,0);
            Go("Idle");
            RenderFor(3000);
            report("IdleMix");
        }
        for(int pass=0; pass<2; pass++)
        {
            foreach(var name in "MediaBig Karaoke MediaBig Karaoke Menu Settings Actions Mixer Activities Flex LyricsSettings Integrations BrowserMusic BrowserMusicGuide MiniSettings Look Menu Weather Shelf TimerSet RecordSet ClockSettings ClockStopwatch Discord DiscordMessages DiscordVoice DiscordPlugin Lyrics LyricsSources LyricsManual LyricsDiagnostics Qr Update Idle".Split(' '))
            {
                if(name=="MediaBig") pointer.ShowLine("Тест строки",.3,3);
                if(name=="Menu") pointer.ShowLine("",0,0);
                Go(name);
                if(name=="Karaoke") Sing(pass);
                if(name=="Look")
                {
                    Method("RefreshLookPage").Invoke(window,null);
                    foreach(var tile in "Equalizer SeekStyle SeekHover Backdrop LyricChange LyricFx Hover Accent SeekAccent CompactTrackAccent".Split(' '))
                    {
                        DependencyObject? item = (DependencyObject)(((FrameworkElement)views[Enum.Parse(Field("_view").FieldType,name)]!).FindName(tile+"Chevron") ?? window.FindName(tile+"Chevron"));
                        while (item != null && item is not Button) item = VisualTreeHelper.GetParent(item);
                        if (item is not Button row) throw new Exception("Button missing " + tile);
                        row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        RenderFor(130);
                        if(heavy) report("Tile-"+tile);
                    }
                    report("Tiles");
                }
            }
            RenderFor(2800);
            report("Rest"+pass);
            foreach (var prop in typeof(MainWindow).GetProperties(Flags))
            {
                if (typeof(MainWindow).GetField("_lazy"+prop.Name,Flags) == null) continue;
                if (prop.GetValue(window) is not object value || value is Freezable { IsFrozen:true })
                    throw new Exception($"Missing or frozen {prop.Name}");
            }
        }
    }
}
