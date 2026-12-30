using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;
using ZXing;
using ZXing.QrCode;

static class Smoke
{
    static void Check(bool ok,string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("OK " + name);
    }

    [STAThread]
    static int Main()
    {
        try
        {
            var probeArgs=Environment.GetCommandLineArgs();
            if(probeArgs.Contains("--holiday-render-opt"))return HolidayRenderOptimizationProbe.Run(probeArgs);
            if(probeArgs.Contains("--holiday-check"))return HolidayProbe.Run(probeArgs);
            if(probeArgs.Contains("--guide-check")||probeArgs.Contains("--guide-profile"))return HolidayProbe.Run(probeArgs);
            if (probeArgs.Contains("--arsound-like-probe")) return ArsoundLikeProbe.Run();
            if (probeArgs.Contains("--arsound-like-readonly")) return ArsoundLikeProbe.Live();
            if (probeArgs.Contains("--browser-buffer-probe"))
            {
                var sample = new BrowserLikes.BufferSignal("waiting", "Track", 24, 180, 4, 0,
                    "fixture-1", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), "gecko", "Artist");
                bool Matches(BrowserLikes.BufferSignal value, bool owner = false)
                    => MediaService.MatchesBrowserBuffer(value, "Track", "Artist", 180, 23, true, owner);
                Check(Matches(sample), "Browser buffer matches current media identity");
                Check(!Matches(sample with { Title = "Track (remix)" }), "Title substring cannot seize browser buffer");
                Check(!Matches(sample with { Artist = "Other" }, true), "Owner still must match artist after changing track");
                Check(!Matches(sample with { Duration = 240 }), "Different duration rejects same-name media");
                Check(!Matches(sample with { Position = 65 }), "Position disambiguates a same-title tab");
                Check(Matches(sample with { Position = 65 }, true), "Bound element can seek without losing buffer ownership");
                Check(!Matches(sample with { Position = double.NaN }) && !Matches(sample with { Position = 200 }),
                    "Invalid or out-of-range clock signals ignored");
                return 0;
            }
            if (probeArgs.Contains("--smart-check"))
            {
                Check(ActivityService.IsCompletedRename("music.mp3.crdownload","music.mp3") &&
                    ActivityService.IsCompletedRename("test.part","test.txt") &&
                    !ActivityService.IsCompletedRename("test.part","test.crdownload") &&
                    !ActivityService.IsCompletedRename("report.txt","file.txt"), "Finished browser downloads only");
                Check(AudioService.DuckLevel(.8f, 0) == .8f && AudioService.DuckLevel(.8f, 2) == .4f &&
                    AudioService.DuckLevel(.8f, 3) == .2f, "Relative session volume");
                bool warned = false;
                Check(MainWindow.LowBatteryDue(20,false,2,ref warned) &&
                    !MainWindow.LowBatteryDue(19,false,2,ref warned) && !MainWindow.LowBatteryDue(21,false,2,ref warned) &&
                    !MainWindow.LowBatteryDue(15,true,2,ref warned) && MainWindow.LowBatteryDue(14,false,2,ref warned)
                    && !MainWindow.LowBatteryDue(5,false,0,ref warned), "Battery threshold, hysteresis, charging and disabled state");
                Check(MediaService.SessionArtist("Singer","Group") == "Singer" && MediaService.SessionArtist(" ","Group") == "Group",
                    "Session artist fallback");
                return 0;
            }
            if(probeArgs[1..] is ["--rustify-roundtrip",var songName,var artistName])
            {
                var track=new TrackSnapshot(songName,artistName,"","Rustify.exe",1,1,default,default);
                var before=SourceApp.ReadDesktopLike(track,default);
                if(before?.RustifyUri==null || before.Liked==null) throw new Exception("No matching Rustify bridge");
                try
                {
                    var changed=SourceApp.ChangeDesktopLikeAsync(track,before,!before.Liked).GetAwaiter().GetResult();
                    Check(changed?.Liked==!before.Liked,"Rustify confirmed change");
                }
                finally
                {
                    var restored=SourceApp.ChangeDesktopLikeAsync(track,before,before.Liked).GetAwaiter().GetResult();
                    Check(restored?.Liked==before.Liked,"Rustify confirmed restore");
                }
                return 0;
            }
            if(probeArgs[1..] is ["--art-probe",var title,var artist])
            {
                var track=new TrackSnapshot(title,artist,"","Rustify.exe",1,1,default,default);
                var like=SourceApp.ReadDesktopLike(track,CancellationToken.None);
                Console.WriteLine("Rustify "+like);
                var song=LyricsNormalizer.Normalize("Song","Artist");
                Check(CoverFallback.Matches(song,"Song","Artist",100,101)
                    && !CoverFallback.Matches(song,"Song","Different",100,101)
                    && !CoverFallback.Matches(song,"Song (Remix)","Artist",100,101)
                    && !CoverFallback.Matches(song,"Song","Artist",180,101),"cover match filters");
                using var art=CoverFallback.FindAsync("я не в порядке","cardinparis",default,101).GetAwaiter().GetResult();
                Check(art?.Length>500,"Deezer cover");
                string path=Path.GetTempFileName();
                try {
                    File.WriteAllBytes(path,Convert.FromHexString("47494638396101000100800000000000FFFFFF21F904000A0000002C000000000100010000020244010021F904000F0000002C00000000010001000002024C01003B"));
                    var gif=CustomArtwork.Decode(path,default);
                    Check(gif.Frames.Length==2 && gif.Delays[1]==150 && gif.Frames.All(x=>x.IsFrozen),"GIF timing");
                    File.WriteAllBytes(path,art!.ToArray());
                    Check(CustomArtwork.Decode(path,default).Frames.Length==1,"JPEG decode");
                } finally {File.Delete(path);}
                Check(like!=null,"live Rustify button");
                return 0;
            }
            AppContext.SetSwitch("DynamicIsland.Comparison", true);
            Check(ReleaseNotes.Plain("### Версия\n- **Новое**\n![снимок](https://example.org/a.png)\n<img src='a.gif'>\n[Описание](https://example.org)") ==
                "Версия\n• Новое\n\nОписание", "release notes text only");
            var app = new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        
            if (probeArgs.Contains("--karaoke-timing-probe") || probeArgs.Contains("--mini-progress-probe") || probeArgs.Contains("--colors-check") || probeArgs.Contains("--glass-production-pixels-probe")) return WindowProbe.RunIconPacks();
            if (Environment.GetCommandLineArgs().Contains("--glass-visible-pixels-probe")) return GlassVisiblePixelsProbe.Run();
            if (Environment.GetCommandLineArgs().Contains("--backdrop-recovery-probe")) return BackdropRecoveryProbe.Run().GetAwaiter().GetResult();
            if (Environment.GetCommandLineArgs().Contains("--winrt-glass-lifetime-probe")) return WinRtLifetimeProbe.GlassLifetime();
            if (Environment.GetCommandLineArgs().Contains("--winrt-media-lifetime-probe")) return WinRtLifetimeProbe.ReadOnlyMedia();
            if (probeArgs.Contains("--rustify-cover-readonly")) return RustifyArtworkProbe.Live();
            if (probeArgs.Contains("--rustify-cover-fixture")) return RustifyArtworkProbe.Fixture();
            if (Environment.GetCommandLineArgs().Any(a=>a is "--monitor-stress-probe" or "--dock-opacity-probe" or "--dock-orientation-probe" or "--display-modes-divider-probe" or "--monitor-motion-probe" or "--display-diagram-probe" or "--display-diagram-adaptive-probe" or "--icon-pack-ordering-probe" or "--icon-pack-state-probe" or "--icon-packs-probe" or "--icon-hover-replay-probe" or "--menu-icon-polish-probe")) return WindowProbe.RunIconPacks();
            if (Environment.GetCommandLineArgs().Contains("--brightness-report-probe")) return BrightnessReportProbe.Run();
            if (Environment.GetCommandLineArgs().Contains("--brightness-shell-probe")) return BrightnessShellProbe.Run();
            if (Environment.GetCommandLineArgs().Contains("--brightness-layout-probe")) return BrightnessLayoutProbe.Run();
            if (Environment.GetCommandLineArgs().Contains("--brightness-player-probe")) return BrightnessPlayerProbe.Run();
            if (Environment.GetCommandLineArgs().Contains("--payload-probe")) return PayloadProbe.Verify() ? 0 : 1;
            if (Environment.GetCommandLineArgs().Contains("--like-confirmation-probe")) return TrackLikeFeedbackProbe.Run();
            if (Environment.GetCommandLineArgs().Contains("--lyrics-visibility-probe")) { Task.Run(LyricsVisibilityProbe.Run).GetAwaiter().GetResult(); return 0; }
            if (Environment.GetCommandLineArgs().Contains("--gadget-probe")) return ArtworkProbe.Verify() ? 0 : 1;
            if (Environment.GetCommandLineArgs().Contains("--prism-probe")) return PrismProbe.Run();
            if (Environment.GetCommandLineArgs().Contains("--cover-probe")) return CoverProbe.Verify() ? 0 : 1;
            if (Environment.GetCommandLineArgs().Contains("--font-probe")) return FontProbe.Run();
            if (Environment.GetCommandLineArgs().Contains("--memory-probe")) return MemoryProbe.Run();
            if (Environment.GetCommandLineArgs().Contains("--window-probe")) return WindowProbe.Run();
            if (Environment.GetCommandLineArgs().Contains("--lyric-alloc"))
            {
                foreach (var fx in new[] { LyricFx.Shimmer, LyricFx.Glow })
                {
                    var line = new Lyric("Вечерний город за окном") { TextEffect = fx, Unsung = .4 };
                    line.SetPlaybackState(true, true);
                    line.Measure(new Size(330, double.PositiveInfinity));
                    line.Arrange(new Rect(line.DesiredSize));
                    var lyricFlags = BindingFlags.Instance | BindingFlags.NonPublic;
                    typeof(Lyric).GetMethod("PrepareParting", lyricFlags)!.Invoke(line,
                        [new Typeface(SystemFonts.MessageFontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 330d, (int?)typeof(Lyric).GetField("_rowCount", lyricFlags)?.GetValue(line) ?? ((double[])typeof(Lyric).GetField("_rowWidths", lyricFlags)!.GetValue(line)!).Length]);
                    var draw = typeof(Lyric).GetMethod("OnRender", lyricFlags)!.CreateDelegate<Action<DrawingContext>>(line);
                    var visual = new DrawingVisual();
                    long start = 0;
                    for (int i = -10; i < 300; i++)
                    {
                        if (i == 0) start = GC.GetAllocatedBytesForCurrentThread();
                        line.Progress = Math.Max(0, i) / 300d;
                        using var dc = visual.RenderOpen();
                        draw(dc);
                    }
                    Console.WriteLine($"{fx}: {(GC.GetAllocatedBytesForCurrentThread()-start)/300} bytes/frame");
                    Check(visual.ContentBounds.Width > 80, "visible lyric");
                    if (Environment.GetCommandLineArgs().Contains("--frames"))
                    {
                        var pixels = new byte[360 * 60 * 4];
                        using var pixelsHash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                        var bitmap = new RenderTargetBitmap(360,60,96,96,PixelFormats.Pbgra32);
                        foreach (var progress in new[] {0, .23, .42, .51, .65, .76, .9, 1, .2})
                        {
                            line.Progress = progress;
                            using (var context = visual.RenderOpen()) draw(context);
                            bitmap.Clear();
                            bitmap.Render(visual);
                            bitmap.CopyPixels(pixels, 360 * 4, 0);
                            pixelsHash.AppendData(pixels);
                        }
                        Console.WriteLine($"{fx} pixels={Convert.ToHexString(pixelsHash.GetHashAndReset())}");
                    }
                }
                return 0;
            }
            return Run(app);
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    static int Run(Application app)
    {
        try
        {
            bool mainProfile = Environment.GetCommandLineArgs().Contains("--zen-local-probe");
            if ((mainProfile ? Settings.BrowserLikesCode : Environment.GetEnvironmentVariable("ISLAND_DOWNLOAD_TEST")) is string testCode)
            {
                using var bridge=new BrowserLikes(testCode,mainProfile ? 47616 : 47617);
                bridge.Start();
                // Pin to one test transfer even if other files are downloading.
                LiveTask? target = null;
                LiveTask? Find() => BrowserLikes.Downloads().SingleOrDefault(t =>
                    (!mainProfile || t.Name == "Island-Zen-Check.bin") &&
                    (target == null || target.Identity.Equals(t.Identity)));
                Check(SpinWait.SpinUntil(()=>Find()?.Percent>0,mainProfile ? 120000 : 25000),"real browser progress");
                target = Find();
                SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
                var page = new ActivitiesView();
                void ClickTransfer(bool pause)
                {
                    page.Refresh([Find()!]);
                    var presenter = (ContentPresenter)page.Tasks.Children[0];
                    var control = (TransferButton)presenter.ContentTemplate.FindName("Command", presenter);
                    var frame = new System.Windows.Threading.DispatcherFrame();
                    var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
                    timeout.Tick += (_, _) => frame.Continue = false;
                    int scans = 0;
                    void Scan() { if (++scans == 2) frame.Continue = false; }
                    page.Rescan += Scan;
                    timeout.Start();
                    control.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    System.Windows.Threading.Dispatcher.PushFrame(frame);
                    timeout.Stop();
                    page.Rescan -= Scan;
                    Check(Find()?.Waiting == pause, pause ? "browser button pause" : "browser button resume");
                }
                ClickTransfer(true);
                Thread.Sleep(32000);
                Check(Find()?.Waiting==true,"browser remains paused after 32 seconds");
                var paused=Find()!;
                ClickTransfer(false);
                Check(SpinWait.SpinUntil(()=>Find()?.Percent>paused.Percent,5000),"progress resumes");
                Check(SpinWait.SpinUntil(()=>Find()==null,mainProfile ? 60000 : 15000),"finished removed");
                return 0;
            }
            if(Environment.GetCommandLineArgs().Contains("--steam-probe"))
            {
                LiveTask Dota()=>new SteamDownloads().Read(DateTime.UtcNow).Single(t=>t.AppId==570);
                var game=Dota();
                Check(game.Waiting,"Dota initially paused");
                try {
                    Check(Task.Run(()=>OperationControl.Run(game)).Result,"Dota resume");
                    Thread.Sleep(2100);
                    Check(!Dota().Waiting,"Steam reports download");
                } finally {
                    Check(Task.Run(()=>OperationControl.Run(game with {Waiting=false})).Result,"Dota pause");
                }
                Thread.Sleep(1500);
                Check(Dota().Waiting,"Steam reports suspended");
                return 0;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_COPY_TEST_PID") is string pid)
            {
                using var service=new ActivityService();
                var task=service.Read().Single(t=>t.Owner==uint.Parse(pid) && t.Name=="Файлы");
                Console.WriteLine($"Before {task.Subtitle} paused={task.Paused}");
                Check(task.Paused==false && OperationControl.Run(task),"Explorer pause button");
                Thread.Sleep(650);
                bool? paused=OperationControl.State(task);
                Console.WriteLine($"After pause {paused}");
                if(paused==true) Check(OperationControl.Run(task with {Paused=true}),"Explorer resume button");
                Thread.Sleep(600);
                Check(paused==true && OperationControl.State(task)==false,"Explorer resumed");
                return 0;
            }
            var other = new DisplayInfo("left",new Rect(-1920,-480,1920,1080),false);
            Check(other.Accepts(new Point(-960,60)) && !other.Accepts(new Point(-3,50)), "monitor center and edges");
            var displays = Native.Displays();
            Check(displays.Length > 0 && displays[0].Primary, "Win32 display enumeration");
            DisplayInfo[] pair = [displays[0] with { Handle = 1 }, other with { Handle = 2 }];
            Check(MainWindow.ChooseScreen(pair)==0,"Windows primary");
            Check(MainWindow.ChooseScreen([pair[1],pair[0]])==1,"Windows primary not first");
            Check(MainWindow.ChooseScreen([pair[1]])==0,"fallback when primary removed");
            Check(ActivityService.FromCaption("explorer", "Выполнено 37%")?.Percent == 37, "Explorer progress");
            Check(ActivityService.FromCaption("7zG", "82 % Extract")?.Percent == 82, "archive progress");
            Check(ActivityService.FromCaption("unknown", "50%") == null, "ignore unrelated windows");
            string steamData = "\"name\" \"Test\" \"StateFlags\" \"1026\" \"BytesToDownload\" \"1000\" \"BytesDownloaded\" \"8\"";
            Check(SteamDownloads.Parse(steamData) is { Percent:1, Waiting:true }, "Steam pause");
            Check(SteamDownloads.Parse(steamData.Replace("1026","1282")) is { Waiting:false }, "Steam active");
            Check(SteamDownloads.Parse(steamData.Replace("1026","6"))==null, "Steam scheduled ignored");
            Check(SteamDownloads.Parse(steamData.Replace("1000","8"))==null, "Steam completed ignored");
            var liveSteam = new SteamDownloads().Read(DateTime.UtcNow);
            foreach (var task in liveSteam) Console.WriteLine($"Steam {task.Name} {task.Value} {task.Subtitle}");
            var code = new BarcodeWriterPixelData { Format=BarcodeFormat.QR_CODE,
                Options = new QrCodeEncodingOptions { Width=256, Height=256, CharacterSet="UTF-8", Margin=4 } }.Write("Тест · 135");
            Check(QrReader.DecodePixels(code.Pixels,256,256)=="Тест · 135","QR roundtrip");
            Check(QrReader.DecodePixels([0],1,1)==null,"bad buffer");
            try { QrReader.BufferSize(int.MaxValue,2); throw new Exception("size guard"); }
            catch (ArgumentOutOfRangeException) { Console.WriteLine("OK size guard"); }
            var carry = new ShelfCarryGesture();
            Check(carry.Query(0,false,0)==DragAction.Continue && carry.Query(0,false,100)==DragAction.Continue
                && carry.Query(DragDropKeyStates.LeftMouseButton,false,90)==DragAction.Continue
                && carry.Query(0,false,90)==DragAction.Drop, "sticky hold and release");
            Check(new ShelfCarryGesture().Query(DragDropKeyStates.LeftMouseButton,false,4)==DragAction.Cancel
                && new ShelfCarryGesture().Query(0,true,120)==DragAction.Cancel
                && new ShelfCarryGesture().Query(DragDropKeyStates.RightMouseButton,false,120)==DragAction.Cancel, "cancel, double click, right click");
            if (Environment.GetCommandLineArgs().Contains("--display-probe")) return DisplayProbe.Run();
            var window = new MainWindow();
            if(Environment.GetCommandLineArgs().Contains("--glass-probe")) return GlassProbe.Run(window);
            if (Environment.GetCommandLineArgs().Contains("--live-karaoke")) return LiveProbe.Run(window);
            if(Environment.GetCommandLineArgs().Contains("--carry-probe"))
            {
                bool sticky=Environment.GetCommandLineArgs().Contains("--sticky");
                string sample=Path.Combine(Path.GetTempPath(),"IslandSmoke135",sticky?"Island-Sticky.txt":"Island-Probe.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(sample)!);
                if(!File.Exists(sample))File.WriteAllText(sample,"Dynamic Island drag test");
                var tile=new ShelfTile(new Shelf.Item(sample));
                var source=new Window {Title="IslandProbe",Content=tile,Topmost=true,ShowActivated=true,ShowInTaskbar=true,
                    WindowStyle=WindowStyle.SingleBorderWindow,Width=280,Height=180,Left=760,Top=400,Background=Brushes.Black};
                source.Show();
                source.UpdateLayout();
                Console.WriteLine("Ready");
                int count=0;bool lifted=false;
                DragDropKeyStates last=(DragDropKeyStates)999;
                tile.PreviewQueryContinueDrag+=(_,e)=>{
                    if(sticky && !lifted && e.KeyStates==0){ lifted=true;source.Left=770;source.Top=260; }
                    else if(sticky && lifted && e.KeyStates.HasFlag(DragDropKeyStates.LeftMouseButton))source.Left=10;
                    if(last!=e.KeyStates || e.EscapePressed || count++%5000==0)Console.WriteLine($"Query {e.KeyStates} {e.EscapePressed} {Native.CursorPosition}");
                    last=e.KeyStates;
                };
                tile.PreviewGiveFeedback+=(_,e)=>{if(count<3)Console.WriteLine("Feedback "+e.Effects);};
                if(!sticky)Console.WriteLine("Normal drag");
                var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};

                timer.Start();
                source.Activate();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                bool began=false;
                tile.MouseLeftButtonDown+=(_,e)=>{e.Handled=true; began=true;source.Left=10;Invoke("DragOut",tile,sticky);};
                Console.WriteLine("Captured "+tile.IsMouseCaptured);
                var frame=new System.Windows.Threading.DispatcherFrame();
                timer.Tick+=(_,_)=>{ if(!source.IsVisible || began && !tile.IsMouseCaptured && !(bool)typeof(MainWindow).GetField("_draggingOut",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(window)!)frame.Continue=false;};
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                Console.WriteLine("Returned "+tile.Opacity);
                source.Close();
                return 0;
            }
            void Invoke(string name,params object[] args) =>
                typeof(MainWindow).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,args);
            typeof(MainWindow).GetField("_displays",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(window,displays);
            Invoke("RefreshFlex");
            Invoke("RefreshMixer");
            window.ActivitiesPage.Refresh([new LiveTask("Тестовая загрузка.zip","Браузер · 61 МБ из 100 МБ","61%",61,true,Paused:false),
                new LiveTask("Архив.zip","Пауза · 8 МБ из 100 МБ","8%",8,true,true,Paused:true),..liveSteam]);
            window.MixerPage.ShowChannels([new(null,"Master",50,false),new(90000,"Fixture",100,false)]);
            Check(window.MixerPage.Apps.Items.Count==1,"mixer source");
            Invoke("RefreshMixer");
            Check(window.MixerPage.Height >= 140, "audio channels");
            Check(window.FlexRows.Children.OfType<Button>().Count() == 5 &&
                window.FlexRows.Children.OfType<Border>().Count() == 1 &&
                window.FlexRows.Children.OfType<TextBlock>().Single().Text == "РЕЖИМ РАБОТЫ" &&
                window.FlexRows.Children.OfType<RadioButton>().Select(b => b.Tag.ToString()).SequenceEqual(new[]{"Normal","Game","Economy"}),
                "screen page and three work modes");
            Check(Settings.ResolveMode(-1,true,true)==IslandMode.Game &&
                Settings.ResolveMode(0,true,false)==IslandMode.Normal &&
                Settings.ResolveMode(-1,false,true)==IslandMode.Economy, "mode migration");
            var first=new ShelfCarryGesture(true);
            Check(first.Query(DragDropKeyStates.LeftMouseButton,false,0)==DragAction.Continue &&
                first.Query(0,false,0)==DragAction.Continue && first.Query(DragDropKeyStates.LeftMouseButton,false,90)==DragAction.Continue &&
                first.Query(0,false,90)==DragAction.Drop,"initial release does not drop");
            var hiddenField = typeof(MixerView).GetField("_hidden",BindingFlags.NonPublic|BindingFlags.Instance)!;
            var hidden = (HashSet<string>)hiddenField.GetValue(window.MixerPage)!;
            hidden.Add("Fixture");
            window.MixerPage.ShowChannels([new(null,"Master",50,false),new(90000,"Fixture",100,false)]);
            Check(window.MixerPage.Apps.Items.Count==0 && window.MixerPage.Master.Content!=null,"hide channel without removing master");
            hidden.Remove("Fixture");
            window.MixerPage.ShowChannels([new(null,"Master",50,false),new(90000,"Fixture",100,false)]);
            Check(window.MixerPage.Apps.Items.Count==1,"restore channel");
            Invoke("RefreshMixer");
            Invoke("RefreshLookPage");
            Invoke("SyncAccent",false);
            Invoke("UpdateClockPreferenceTime",DateTime.Now);
            Check(window.FlexDisplayRow.IsEnabled,"monitor controls");
            var displayField = typeof(MainWindow).GetField("_displays",BindingFlags.NonPublic|BindingFlags.Instance)!;
            displayField.SetValue(window,new[] { displays[0],other });
            Invoke("RefreshFlex");
            Settings.Everywhere=true; Invoke("BuildScreens");
            var mirrors = app.Windows.Cast<Window>().Where(w=>w.Title.StartsWith("Dynamic Island ·")).ToArray();
            Check(mirrors.Length==1 && mirrors[0].IsVisible,"secondary island window");
            Invoke("CloseScreens");
            Check(!mirrors[0].IsVisible,"release secondary island");
            var profiles = (System.Collections.IDictionary)typeof(MainWindow).GetField("_layouts",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(window)!;
            var roleType=typeof(MainWindow).GetNestedType("Role",BindingFlags.NonPublic)!;
            profiles[other.Id]=Enum.Parse(roleType,"Notices, Clock");
            Settings.Everywhere=false; Invoke("BuildScreens");
            Check(app.Windows.Cast<Window>().Any(w=>w.IsVisible && w.Title.EndsWith("· Часы")),"per-monitor clock");
            window.NoticeTitle.Text="Test";
            window.NoticeText.Text="Notification";
            var viewType=typeof(MainWindow).GetNestedType("View",BindingFlags.NonPublic)!;
            Invoke("RouteNotice",Enum.Parse(viewType,"Notice"),3d);
            Check(app.Windows.Cast<Window>().Any(w=>w.IsVisible && w.Title.EndsWith("· Уведомления")),"independent notice");
            Invoke("CloseScreens");
            profiles.Clear();
            Invoke("PickScreen");
            Check(window.DisplayMap.Children.Count==2 && window.ScreenOptions.Children.Count==6,"unified monitor picker");
            int preference=Settings.Layout(pair[1].Id);
            ((Button)window.DisplayMap.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Settings.Layout(pair[1].Id)==(preference^1) && window.ScreenPicker.Visibility==Visibility.Visible &&
                window.ScreenPickerBack.Content.ToString()!.Contains("ЭКРАН 2"),"select and change visibility without moving island");
            Check(window.ScreenOptions.Children.Count==6,"six cards and separate main island");
            Invoke("CloseScreenPicker");
            displayField.SetValue(window,displays);
            Invoke("RefreshFlex");
            string folder = Path.Combine(Path.GetTempPath(),"IslandSmoke135");
            Directory.CreateDirectory(folder);
            void Render(FrameworkElement view,string? filename=null)
            {
                view.Visibility = Visibility.Visible;
                view.Opacity=1;
                double width = double.IsNaN(view.Width) ? 320 : view.Width;
                view.Measure(new Size(width,600));
                view.Arrange(new Rect(0,0,width,view.DesiredSize.Height));
                view.UpdateLayout();
                Check(view.ActualHeight > 0,view.Name+" "+view.ActualWidth+"x"+view.ActualHeight);
                var target = new RenderTargetBitmap((int)width,(int)Math.Ceiling(view.ActualHeight),96,96,PixelFormats.Pbgra32);
                var bg = new DrawingVisual();
                using (var ctx = bg.RenderOpen()) ctx.DrawRectangle(Brushes.Black,null,new Rect(0,0,width,view.ActualHeight));
                target.Render(bg);
                target.Render(view);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(target));
                using var output = File.Create(Path.Combine(folder,(filename??view.Name)+".png"));
                png.Save(output);
            }
            foreach (var view in new FrameworkElement[] {window.MiniSettingsView,window.ActionsView,window.FlexView,window.MixerPage,window.ActivitiesPage,window.MenuView,window.QrView,window.RecordBigView,window.ClockSettingsView,window.ShelfView,window.SettingsView,window.BackdropStrip,window.LyricFxStrip})
                Render(view);
            Check(window.MixerPage.WheelTarget(new Point(230,62)) != null,"wheel on master slider");
            Check(window.MixerPage.WheelTarget(new Point(100,62)) == null && window.MixerPage.WheelTarget(new Point(320,62)) == null,"wheel outside slider scrolls");
            Check(MixerView.WheelLevel(50,1)==52 && MixerView.WheelLevel(99,1)==100 && MixerView.WheelLevel(1,-1)==0,"mixer wheel range");
            DisplayInfo[] example = [
                new("center",new Rect(0,0,1920,1200),true){Number=1},
                new("left",new Rect(-1920,120,1920,1080),false){Number=2},
                new("portrait",new Rect(1920,-360,1080,1920),false){Number=3}];
            var trackTest=new TrackSnapshot("Новый день","Автор","","test",1,1,new TrackDuration(TimeSpan.FromSeconds(200),DurationOrigin.MediaSession),PositionQuality.MediaSession);
            LyricsCandidate sampleLyrics=new("test",1,"Новый день","Автор","",207,180,
                [new(TimeSpan.FromSeconds(4),"Начало"),new(TimeSpan.FromSeconds(180),"Конец")],null,false){HasValidSync=true};
            LyricsMatch EvaluateLyrics(params LyricsCandidate[] candidates)=>LyricsMatcher.MatchWithAutoSync(trackTest,LyricsMatcher.PrepareTrack(trackTest),
                LyricsMatcher.Prepare(new(candidates,LyricsStatus.AwaitingVerification,true)),false);
            Check(EvaluateLyrics(sampleLyrics).Status==LyricsStatus.Synced,"exact recording with 7 seconds extra silence");
            Check(EvaluateLyrics(sampleLyrics with {Artist="Другой"}).Status!=LyricsStatus.Synced,"different artist blocked");
            Check(EvaluateLyrics(sampleLyrics with {Duration=218}).Status!=LyricsStatus.Synced,"different duration blocked");
            Check(EvaluateLyrics(sampleLyrics with {VersionTags=["live"]}).Status!=LyricsStatus.Synced,"different version blocked");
            var karaoke=window.KaraokePage;
            string[] phrases=["Свет в окне","Город просыпается","Слышишь этот ритм","Тихо над крышами","Первые лучи","Время идти","Утро совсем рядом"];
            var verse=phrases.Select((t,n)=>new LyricsService.Line(TimeSpan.FromSeconds(4*n),t)).ToArray();
            karaoke.Update("Ветер — Утро",true,false,TimeSpan.FromSeconds(28),TimeSpan.FromSeconds(10),2,verse);
            karaoke.Fill(TimeSpan.FromSeconds(10));
            karaoke.UpdateTime(TimeSpan.FromSeconds(10),TimeSpan.FromSeconds(28));
            Render(karaoke);
            var verseEnd = LyricTiming.EndFor(verse, 2, new TrackDuration(TimeSpan.FromSeconds(28),DurationOrigin.MediaSession),0);
            double verseFill = LyricTiming.Progress(TimeSpan.FromSeconds(10), verse[2].Time, verseEnd);
            Check(karaoke.Rows.Children.Count==7 && Math.Abs(((KaraokeLyric)((Button)karaoke.Rows.Children[2]).Content).Progress-verseFill)<.00001
                && verseFill>.5,"karaoke timed fill uses the shared phrase end");
            double initialX=karaoke.Played.Width;
            karaoke.AdvanceRail(TimeSpan.FromSeconds(10.016),TimeSpan.FromSeconds(28),.016,true);
            Check(karaoke.Played.Width>initialX && karaoke.Played.Width-initialX<1,"subpixel karaoke progress");
            karaoke.AdvanceRail(TimeSpan.FromSeconds(10),TimeSpan.FromSeconds(28),.016,false);
            var styleField=typeof(Settings).GetField("_karaokeRailStyle",BindingFlags.Static|BindingFlags.NonPublic)!;
            var savedStyle=styleField.GetValue(null);
            try {
                var many=Enumerable.Range(0,40).Select(n=>new LyricsService.Line(TimeSpan.FromSeconds(4*n),phrases[n%7]+" — долгая строка на всю ширину")).ToArray();
                karaoke.Update("Ветер — Утро",true,false,TimeSpan.FromSeconds(160),TimeSpan.FromSeconds(60),15,many);
                foreach(bool md in new[]{true,false}){
                    styleField.SetValue(null,md ? KaraokeRailStyle.Md3 : KaraokeRailStyle.Ordinary);
                    karaoke.UpdateTime(TimeSpan.FromSeconds(60),TimeSpan.FromSeconds(160));
                    karaoke.Gutter.Opacity=1;
                    Render(karaoke,md?"KaraokeMD3":"KaraokePlain");
                    Check((karaoke.Handle.Visibility==Visibility.Visible)==md && karaoke.Thumb.Height>=28 && karaoke.Thumb.Height<karaoke.Gutter.ActualHeight,"karaoke thumb and rail");
                }
            } finally {styleField.SetValue(null,savedStyle);}
            KaraokeProbe.Verify(karaoke);
            Check(CoverProbe.Verify(),"decoded cover releases input bytes");
            Check(ArtworkProbe.Verify(), "gadget frames released after notification");
            Check(PayloadProbe.Verify(), "UTF-8 body limit with missing or inaccurate content length");
            var mixerProbe = window.MixerPage;
            var input = new AudioService.Channel(90003, "SmokeAudio", 20, false);
            var appIcon = new BitmapImage();
            mixerProbe.ReleaseRows();
            typeof(MixerView).GetMethod("CompleteIcon", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(mixerProbe, [input, appIcon]);
            mixerProbe.ShowChannels([input]);
            var item = mixerProbe.Apps.Items[0];
            mixerProbe.ShowChannels([input with { Percent = 40 }]);
            Check(ReferenceEquals(item, mixerProbe.Apps.Items[0]) &&
                ReferenceEquals(item.GetType().GetProperty("Badge")!.GetValue(item), appIcon), "mixer reopens with cached icon and updates in place");
            mixerProbe.ReleaseRows();
            Check(mixerProbe.Apps.Items.Count == 0 && mixerProbe.Master.Content == null, "hidden mixer releases rows");
            var avatars = new ImageCache<string, BitmapImage>(2);
            var firstAvatar = new BitmapImage();
            var secondAvatar = new BitmapImage();
            avatars.Remember("a",firstAvatar);
            avatars.Remember("b",secondAvatar);
            avatars.Get("a");
            avatars.Remember("c",new BitmapImage());
            Check(avatars.Get("b")==null && avatars.Get("a")==firstAvatar, "bounded avatar cache honors recency");
            avatars.Remember("a",secondAvatar);
            avatars.Forget("a",firstAvatar);
            Check(avatars.Get("a")==secondAvatar, "late failure does not evict newer avatar");
            var probe=new KaraokeView();
            var probeHost=new Grid();
            probeHost.Children.Add(probe);
            probe.Resources["RowButton"]=window.FindResource("RowButton");
            TimeSpan? sought=null;
            probe.Seek+=t=>sought=t;
            probe.Update("Test",true,false,TimeSpan.FromSeconds(28),TimeSpan.Zero,0,verse);
            ((Button)probe.Rows.Children[3]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(sought==TimeSpan.FromSeconds(12),"karaoke row seek");
            double fraction=-1;
            probe.SeekFraction+=v=>fraction=v;
            probe.SeekAt(75,100);
            Check(fraction==.75,"karaoke rail 75%");
            probe.SeekAt(-1,100);
            Check(fraction==0,"karaoke start");
            probe.SeekAt(201,200);
            Check(fraction==1,"karaoke end");
            probe.Update("Test",false,false,TimeSpan.FromSeconds(28),TimeSpan.Zero,0,verse);
            probe.SeekAt(10,100);
            Check(fraction==1,"non-seekable track");
            var spaceGesture=new SpacePlaybackGesture();
            Check(spaceGesture.Process(true,false)==SpacePlaybackGesture.Result.Pass && spaceGesture.Process(true,true)==SpacePlaybackGesture.Result.Pass &&
                spaceGesture.Process(false,true)==SpacePlaybackGesture.Result.Pass,"browser keeps space when pointer enters karaoke");
            Check(spaceGesture.Process(true,true)==SpacePlaybackGesture.Result.Toggle && spaceGesture.Process(true,false)==SpacePlaybackGesture.Result.Consume &&
                spaceGesture.Process(false,false)==SpacePlaybackGesture.Result.Consume,"karaoke space once and no browser key-up");
            Check(new SpacePlaybackGesture(true).Process(true,true)==SpacePlaybackGesture.Result.Pass,"already held key");
            probe.ReleaseRows();
            karaoke.ReleaseRows();
            Check(karaoke.Rows.Children.Count==0,"karaoke releases lines");
            Check(AppProfile.Comparison && AppProfile.SettingsKey != @"Software\DynamicIsland" && !window.AutostartButton.IsEnabled,
                "isolated comparison settings and startup");
            string unique="Test-"+Guid.NewGuid().ToString("N");
            try
            {
                Settings.Slot(unique,32,2);
                Check(Settings.Slot(unique,32)==2 && Settings.Slot(unique,64)==-1,"individual timer slot persistence");
            }
            finally
            {
                using var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey,true);
                key?.DeleteValue($"IslandSlot.{unique}.32",false);
            }
            var boxes=MainWindow.MapBounds(example);
            Check(MainWindow.MapDrop(boxes,new Point(boxes[2].Left+3,boxes[2].Top+5))==2 &&
                MainWindow.MapDrop(boxes,new Point(boxes[1].Right-2,boxes[1].Top+6))==1 &&
                MainWindow.MapDrop(boxes,new Point(-9,-5))==-1,"map drop selects the monitor or cancels");
            Check(boxes[1].Right<boxes[0].Left && boxes[0].Right<boxes[2].Left && boxes[2].Height>boxes[2].Width && boxes[2].Top<boxes[0].Top,"physical monitor geometry");
            Check(example[2].ActivitySlotCenter(2,1).X>example[2].Center.X && example[2].ActivitySlotCenter(2,2).X==example[2].Center.X,"satellite activity slots respect portrait bounds");
            displayField.SetValue(window,example);
            profiles["portrait"]=Enum.Parse(roleType,"Clock");
            profiles["left"]=Enum.Parse(roleType,"Weather, Discord");
            var effective=typeof(MainWindow).GetMethod("EffectiveRoles",BindingFlags.NonPublic|BindingFlags.Instance)!;
            var flags=effective.Invoke(window,new object[]{example[0]})!.ToString()!;
            Check(flags.Contains("Record") && flags.Contains("Timer") && flags.Contains("Main"),"native roles represented");
            Invoke("PickScreen");
            window.ScreenPicker.BeginAnimation(UIElement.OpacityProperty,null);
            Render(window.FlexView,"MonitorMap");
            ((Button)window.DisplayMap.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.ScreenOptions.BeginAnimation(UIElement.OpacityProperty,null);
            Check(window.ScreenPickerBack.Content.ToString()!.Contains("ЭКРАН 3") && window.ScreenOptions.Children.Count==6,"portrait controls inline");
            Render(window.FlexView,"Portrait");
            Invoke("ScreenPickerBack_Click",window,new RoutedEventArgs());
            Check(window.FlexRows.Visibility==Visibility.Visible && window.DisplayMap.Children.Count==0,"single back to screens");
            Invoke("CloseScreenPicker");
            displayField.SetValue(window,displays);
            profiles.Clear();
            foreach (LyricChange change in Enum.GetValues<LyricChange>())
            foreach (LyricFx effect in new[] { LyricFx.Off,LyricFx.Glow,LyricFx.Shimmer })
            {
                var block = window.LyricA;
                block.TextEffect=effect;
                block.Sweeps=true;
                block.Show("Тише город",Brushes.White,92,change);
                block.Enter(true);
                for (int j=0;j<=60;j++) { block.Progress=j/60.0; block.Part(null,1.0/30); }
                block.Leave(true);
            }
            Console.WriteLine("OK 9 lyric combinations");
            var strip = window.LyricFxStrip;
            ((Border)strip.Parent).Child = null;
            var host = new Window { Width = 320, Height = 64, ShowActivated=false, ShowInTaskbar=false,
                Left = Native.VirtualScreen.X - 1000, Top = Native.VirtualScreen.Y - 1000, WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize, Background=Brushes.Black, Content=strip, Resources=window.Resources };
            host.Show();
            host.UpdateLayout();
            foreach (RadioButton tile in strip.Children)
            {
                var preview = (TextEffectPreview)tile.Content;
                preview.Present("Тише город",1,.5,.033,true);
                host.UpdateLayout();
                Check(preview.Children.OfType<CompactLyric>().Any(b=>b.Text=="Тише город" && b.IsEntered), "preview "+preview.Kind);
            }
            var image = new RenderTargetBitmap(320,64,96,96,PixelFormats.Pbgra32);
            var background = new DrawingVisual();
            using (var ctx = background.RenderOpen()) ctx.DrawRectangle(Brushes.Black,null,new Rect(0,0,320,64));
            image.Render(background);
            image.Render(strip);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create(Path.Combine(folder,"Lyrics.png"))) enc.Save(file);
            foreach (RadioButton tile in strip.Children)
            {
                var preview = (TextEffectPreview)tile.Content;
                preview.Present("Эта строка намного длиннее выделенного места",2,.2,.04,false);
                host.UpdateLayout();
                Check(preview.Children.OfType<CompactLyric>().Count(b=>b.IsEntered)==1,"single visible line without motion");
            }
            host.Close();
            var glassFields=new[]{"_glass","_liquidGlass"}.Select(n=>typeof(Settings).GetField(n,BindingFlags.NonPublic|BindingFlags.Static)!).ToArray();
            var originalGlass=glassFields.Select(f=>f.GetValue(null)).ToArray();
            try
            {
                foreach(var field in glassFields) field.SetValue(null,true);
                var body=new Goo();
                body.SetShape(new Rect(4,4,380,250),34,Rect.Empty,Rect.Empty,0,false,Rect.Empty,0);
                body.Refract(Colors.MediumPurple);
                body.Thin(true,TimeSpan.Zero,()=>{});
                body.Measure(new Size(388,258));
                body.Arrange(new Rect(0,0,388,258));
                var glassFrame=new RenderTargetBitmap(388,258,96,96,PixelFormats.Pbgra32);
                glassFrame.Render(body);
                var center=new int[300*150];
                glassFrame.CopyPixels(new Int32Rect(44,54,300,150),center,1200,0);
                Check(center[0]!=0 && center.All(c=>c==center[0]),"liquid glass has uniform interior");
            }
            finally { for(int k=0;k<2;k++) glassFields[k].SetValue(null,originalGlass[k]); }
            var shadow = new LiveShadow();
            shadow.Measure(new Size(560,560));
            shadow.Arrange(new Rect(0,0,560,560));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var surface = new RenderTargetBitmap(560,560,96,96,PixelFormats.Pbgra32);
            for (int n=0; n<90; n++)
            {
                var rect = new Rect(60,40,300+n,100+4*n);
                var outline = Squircle.Of(rect,32);
                shadow.Clip = new GeometryGroup { FillRule=FillRule.EvenOdd, Children={new RectangleGeometry(new Rect(0,0,560,560)),outline} };
                shadow.Fit(rect,32);
                shadow.UpdateLayout();
                surface.Clear();
                surface.Render(shadow);
            }
            Console.WriteLine($"Shadow 90 renders {watch.Elapsed.TotalMilliseconds:F0} ms");
            byte[] alpha = new byte[4];
            surface.CopyPixels(new Int32Rect(180,504,1,1),alpha,4,0);
            Check(alpha[3]>0,"shadow follows bottom");
            surface.CopyPixels(new Int32Rect(180,480,1,1),alpha,4,0);
            Check(alpha[3]==0,"no shadow under glass");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
