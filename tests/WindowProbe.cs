using DynamicIsland;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

// Exercise the real layered window off screen without starting the services in OnLoaded.
sealed partial class WindowProbe
{
    readonly MainWindow window;
    Window surface = null!;
    // Mount the island's content in a plain layered window during playlist tests.
    // This leaves shell registration, keyboard/clipboard and the user's log alone,
    // including when the referenced application is an old build.
    Window PlaylistSurface()
    {
        var content = window.Content;
        window.Content = null;
        var host = new Window
        {
            Width = window.Width, Background = window.Background,
            Left = window.Left, Top = window.Top, WindowStyle = WindowStyle.None,
            WindowStartupLocation = WindowStartupLocation.Manual,
            AllowsTransparency = true, ResizeMode = ResizeMode.NoResize,
            FontFamily = window.FontFamily, Foreground = window.Foreground,
            UseLayoutRounding = window.UseLayoutRounding, ShowInTaskbar = false, ShowActivated = false,
            Resources = window.Resources, Content = content
        };
        host.Height = window.Height;
        var descriptor = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Window.HeightProperty, typeof(MainWindow));
        void SizeHost(object? sender, EventArgs e) => host.Height = window.Height;
        descriptor.AddValueChanged(window, SizeHost);
        host.Closed += (_,_) => descriptor.RemoveValueChanged(window, SizeHost);
        var behind = new Glass(host);
        Field("_glass").SetValue(window, behind);
        host.SizeChanged += (_, e) => { if (behind.IsOn) behind.Place(); };
        host.SourceInitialized += (_, _) =>
        {
            nint handle = new WindowInteropHelper(host).Handle;
            Field("_hwnd").SetValue(window, handle);
            var target = HwndSource.FromHwnd(handle)?.CompositionTarget;
            if (target != null) target.RenderMode = RenderMode.SoftwareOnly;
        };
        return host;
    }
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Bounds bounds);
    static FieldInfo Field(string name) => typeof(MainWindow).GetField(name, Flags)!;
    static MethodInfo Method(string name) => typeof(MainWindow).GetMethod(name, Flags)!;
    IntPtr Handle => new WindowInteropHelper(surface).Handle;

    WindowProbe(Func<DisplayInfo[]>? readDisplays=null)
    {
        window=readDisplays is null ? new MainWindow() : new MainWindow { ReadDisplays=readDisplays };
        window.Loaded -= Method("OnLoaded").CreateDelegate<RoutedEventHandler>(window);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Topmost = false;
        window.Left = SystemParameters.VirtualScreenLeft - 4096;
        window.Top = SystemParameters.VirtualScreenTop - 4096;
        window.Root.Opacity = 1;
        if (Environment.GetCommandLineArgs().Contains("--max-scale"))
        {
            ((Spring)Field("_userScale").GetValue(window)!).Snap(1.30);
            ((Spring)Field("_topGap").GetValue(window)!).Snap(24);
        }
    }

    static void RenderFor(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    void Probe()
    {
        surface = Environment.GetCommandLineArgs().Contains("--local-content") ? PlaylistSurface() : window;
        new WindowInteropHelper(surface).EnsureHandle();
        foreach (var name in new[] { "_spacePlaybackHook", "_clipboardShelfCapture" })
        {
            (Field(name).GetValue(window) as IDisposable)?.Dispose();
            Field(name).SetValue(window, null);
        }
        surface.Show();
        var glass = (Glass)Field("_glass").GetValue(window)!;
        bool useGlass = surface == window && !Environment.GetCommandLineArgs().Contains("--no-glass");
        if (useGlass) glass.Show();
        try
        {
            Method("UpdateTargets").Invoke(window, null);
            RenderFor(400);
            if (!GetWindowRect(Handle, out var first)) throw new Exception("No test window");
            var watch = Stopwatch.StartNew();
            Console.WriteLine($"pid={Environment.ProcessId} gcMode={GC.GetConfigurationVariables()["GCConserveMem"]} " +
                $"zxingLoaded={AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name?.Contains("zxing", StringComparison.OrdinalIgnoreCase)==true)}");
            void Report(string name)
            {
                if (!GetWindowRect(Handle, out var front)) throw new Exception("No test window");
                if (front.Left != first.Left || front.Top != first.Top || front.Right != first.Right)
                    throw new Exception("Anchor moved");
                if (useGlass && (!glass.IsOn || !GetWindowRect(glass.Handle, out var back) || !front.Equals(back)))
                    throw new Exception("Glass bounds diverged");
                var bottom = window.Pill.TranslatePoint(new Point(310, window.Pill.Clip.Bounds.Bottom), surface).Y;
                if (bottom > surface.ActualHeight + 1) throw new Exception($"Content clipped {bottom} / {surface.ActualHeight} target {window.Height}");
                using var process = Process.GetCurrentProcess();
                Console.WriteLine($"{name} window={front.Right-front.Left}x{front.Bottom-front.Top} bottom={bottom:F1} private={process.PrivateMemorySize64} ws={process.WorkingSet64} heap={GC.GetTotalMemory(false)} " +
                    $"ms={watch.ElapsedMilliseconds} cpu={process.TotalProcessorTime.TotalMilliseconds:F0} alloc={GC.GetTotalAllocatedBytes()} " +
                    $"commit={GC.GetGCMemoryInfo().TotalCommittedBytes} gen2={GC.CollectionCount(2)} handles={process.HandleCount}");
            }
            Report("Idle");
            if (Environment.GetCommandLineArgs().Contains("--all-panels"))
            {
                Field("_displays").SetValue(window,Native.Displays());
                const BindingFlags stat = BindingFlags.Static | BindingFlags.NonPublic;
                typeof(Settings).GetField("_glass",stat)!.SetValue(null,true);
                typeof(Settings).GetField("_transparentGlass",stat)!.SetValue(null,true);
                typeof(Settings).GetField("_liquidGlass",stat)!.SetValue(null,false);
                Method("SyncGlass").Invoke(window,[false]);
                var kinds=Field("_view").FieldType;
                var panelNames="Menu Settings Actions Mixer Activities Flex LyricsSettings Integrations BrowserMusic BrowserMusicGuide MiniSettings Look Weather Shelf TimerSet RecordSet ClockSettings ClockStopwatch ClockAlarm Discord DiscordMessages DiscordVoice DiscordPlugin Lyrics LyricsSources LyricsManual LyricsDiagnostics Qr Update MediaBig Karaoke IdleBig".Split(' ');
                var gaps=new List<double>();
                long lastPanelTick=0;
                void Observe(object? sender,EventArgs args)
                {
                    long now=Stopwatch.GetTimestamp();
                    if(lastPanelTick!=0)gaps.Add(Stopwatch.GetElapsedTime(lastPanelTick,now).TotalMilliseconds);
                    lastPanelTick=now;
                }
                CompositionTarget.Rendering+=Observe;
                try
                {
                    foreach(var page in panelNames)
                    {
                        foreach(var name in new[]{page,"Idle"})
                        {
                            Method("MorphTo").Invoke(window,[Enum.Parse(kinds,name)]);
                            RenderFor(490);
                            Report(name);
                        }
                    }
                }
                finally { CompositionTarget.Rendering-=Observe; }
                gaps.Sort();
                Console.WriteLine($"Views {panelNames.Length} WPF intervals {gaps.Count} median={gaps[gaps.Count/2]:F1}ms p95={gaps[(int)(gaps.Count*.95)]:F1}ms max={gaps.Last():F1}ms");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--smart-probe"))
            {
                SmartProbe(Report);
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--tour"))
            {
                Tour(Report);
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--player-probe"))
            {
                CheckPlayer(Report);
                return;
            }
            string? listing = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--playlist="));
            if (listing != null)
            {
                PlayList(int.Parse(listing.Split('=')[1]), Report);
                return;
            }
            var view = Field("_view").FieldType;
            if (Environment.GetCommandLineArgs().Contains("--rapid"))
            {
                double clearance = double.MaxValue;
                int measured = 0;
                void CheckHeight(object? sender, EventArgs e)
                {
                    if (window.Pill.Clip.Bounds.IsEmpty) return;
                    double bottom = window.Pill.TranslatePoint(new Point(310, window.Pill.Clip.Bounds.Bottom), surface).Y;
                    clearance = Math.Min(clearance, surface.ActualHeight - bottom);
                    measured++;
                }

                CompositionTarget.Rendering += CheckHeight;
                try
                {
                    for (int pass = 0; pass < 3; pass++)
                    foreach (var name in new[] { "Look", "Actions", "Smart", "RecordSet", "RecordBig", "Activities", "Menu", "Karaoke", "Mixer", "Idle", "Flex", "Headset", "Idle" })
                    {
                        Method("MorphTo").Invoke(window, [Enum.Parse(view,name)]);
                        RenderFor(85 + pass * 45);
                    }
                    RenderFor(2200);
                    Report("Settled");
                    Console.WriteLine($"Rapid frames={measured} clearance={clearance:F1}");
                    if (measured == 0 || clearance < -1) throw new Exception("Clipped while switching");
                }
                finally { CompositionTarget.Rendering -= CheckHeight; }
            }
            var cyclesArg = Environment.GetCommandLineArgs().FirstOrDefault(arg => arg.StartsWith("--cycles="));
            int cycles = cyclesArg == null ? 1 : int.Parse(cyclesArg.Split('=')[1]);
            string[] route = cyclesArg == null
                ? ["Menu", "Karaoke", "Activities", "Flex", "Idle", "Menu", "Look", "Idle"]
                : ["Menu", "Mixer", "Karaoke", "Activities", "Flex", "Look", "Idle"];
            bool measureFrames = Environment.GetCommandLineArgs().Contains("--timings");
            var intervals = new List<double>(4096);
            long previous = 0;
            void Present(object? sender, EventArgs args)
            {
                var now = Stopwatch.GetTimestamp();
                if (previous != 0) intervals.Add(Stopwatch.GetElapsedTime(previous, now).TotalMilliseconds);
                previous = now;
            }
            for (int pass = 0; pass < cycles; pass++)
            {
                foreach (var name in route)
                {
                    previous = 0;
                    if (measureFrames) CompositionTarget.Rendering += Present;
                    try
                    {
                        Method("MorphTo").Invoke(window, [Enum.Parse(view,name)]);
                        if (name == "Karaoke" && cyclesArg != null) Sing(pass);
                        else RenderFor(760);
                    }
                    finally { if (measureFrames) CompositionTarget.Rendering -= Present; }
                    if (name == "Idle") RenderFor(1440);
                    Report(name);
                    if (name == "Karaoke" && Environment.GetCommandLineArgs().Contains("--long-song"))
                        TestLongSong();
                }
            }
            if (intervals.Count > 0)
            {
                intervals.Sort();
                double P(double p) => intervals[(int)(p * (intervals.Count - 1))];
                Console.WriteLine($"Frames={intervals.Count} p50={P(.5):F2} p95={P(.95):F2} p99={P(.99):F2} over50={intervals.Count(dt => dt > 50)}");
            }
            if (cyclesArg != null)
            {
                RenderFor(4000);
                Report("Rest");
            }
            if (window.Height > 160 && typeof(MainWindow).GetMethod("ShrinkBuffer", Flags) != null)
                throw new Exception("Idle buffer not released");
        }
        finally { glass.Hide(); surface.Close(); if (surface != window) window.Close(); }
    }

    void Sing(int pass)
    {
        var karaoke = (KaraokeView)(typeof(MainWindow).GetProperty("KaraokePage", Flags)?.GetValue(window)
            ?? Field("KaraokePage").GetValue(window)!);
        var lines = Enumerable.Range(0, 160).Select(i => new LyricsService.Line(
            TimeSpan.FromSeconds(2 * i), i % 3 == 0 ? $"Город за окном, по крышам снова льётся дождь {i}" : $"Первый луч {i}")).ToArray();
        int start = (pass * 15 + 1) % 147;
        var duration = TimeSpan.FromSeconds(320);
        for (int i = 0; i < 40; i++)
        {
            int index = start + i / 10;
            var at = lines[index].Time + TimeSpan.FromSeconds(i % 10 / 5d);
            if (i % 10 == 0) karaoke.Update("Город — Утро", true, false, duration, at, index, lines);
            karaoke.UpdateTime(at, duration);
            karaoke.Fill(at);
            RenderFor(20);
        }
    }

    void TestLongSong() => KaraokeProbe.Verify(window.KaraokePage);

    public static int Run()
    {
        new WindowProbe().Probe();
        return 0;
    }
}
