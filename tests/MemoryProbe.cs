using DynamicIsland;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

static class MemoryProbe
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Process Self = Process.GetCurrentProcess();
    static readonly Stopwatch Watch = Stopwatch.StartNew();

    // Compare the same set of controls without starting external integrations.
    public static int Run()
    {
        var window = new MainWindow();
        void Invoke(string name, params object[] args) =>
            typeof(MainWindow).GetMethod(name, Flags)!.Invoke(window, args);
        T Page<T>(string name) where T : FrameworkElement => (T)
            (typeof(MainWindow).GetProperty(name, Flags)?.GetValue(window)
            ?? typeof(MainWindow).GetField(name, Flags)!.GetValue(window)!);
        typeof(MainWindow).GetField("_displays", Flags)!.SetValue(window, new DisplayInfo[]
        {
            new("main", new Rect(0,0,1920,1080), true) { Number = 1 },
            new("portrait", new Rect(-1080,0,1080,1920), false) { Number = 2 }
        });
        var surface = new RenderTargetBitmap(420, 440, 96, 96, PixelFormats.Pbgra32);
        void Draw(FrameworkElement view)
        {
            view.Visibility = Visibility.Visible;
            view.Opacity = 1;
            view.Measure(new Size(view.Width, 500));
            view.Arrange(new Rect(0, 0, view.Width, view.DesiredSize.Height));
            view.UpdateLayout();
            surface.Clear();
            surface.Render(view);
        }
        void Mark(string stage)
        {
            Self.Refresh();
            Console.WriteLine($"{stage} ms={Watch.ElapsedMilliseconds} cpu={Self.TotalProcessorTime.TotalMilliseconds:F0} " +
                $"private={Self.PrivateMemorySize64} ws={Self.WorkingSet64} heap={GC.GetTotalMemory(false)} " +
                $"commit={GC.GetGCMemoryInfo().TotalCommittedBytes} alloc={GC.GetTotalAllocatedBytes()} gc2={GC.CollectionCount(2)}");
        }
        Mark("start");
        var karaoke = Page<KaraokeView>("KaraokePage");
        var mixer = Page<MixerView>("MixerPage");
        var activity = Page<ActivitiesView>("ActivitiesPage");
        var verse = Enumerable.Range(0, 160).Select(i => new LyricsService.Line(
            TimeSpan.FromSeconds(2 * i), i % 3 == 0 ? $"Город за окном, по крышам снова льётся дождь {i}" : $"Первый луч {i}")).ToArray();
        for (int pass = 0; pass < 8; pass++)
        {
            int index = 15 * pass + 1;
            var at = TimeSpan.FromSeconds(2 * index + 1);
            karaoke.Update("Город — Утро", true, false, TimeSpan.FromSeconds(320), at, index, verse);
            karaoke.UpdateTime(at, TimeSpan.FromSeconds(320));
            Draw(karaoke);
            karaoke.FollowCurrent();
            for (int frame=0; frame<16; frame++)
            {
                karaoke.Fill(at + TimeSpan.FromMilliseconds(frame * 16));
                karaoke.Step(.016);
            }
            Draw(karaoke);
            Mark($"karaoke-{pass}");
            Invoke("CollapseView", karaoke);
            mixer.ShowChannels([new(null, "Master", 50, false), new(0, "System", 100, false),
                new(90001, "Test", 70, true), new(90002, "Audio", 80, false)]);
            Draw(mixer);
            Invoke("CollapseView", mixer);
            activity.Refresh([new LiveTask("Music.zip", "Browser", "52%", 52, true, Paused:false)]);
            Draw(activity);
            Invoke("CollapseView", activity);
            Invoke("RefreshFlex");
            Invoke("PickScreen");
            Draw(window.FlexView);
            Invoke("CloseScreenPicker");
            Invoke("CollapseView",window.FlexView);
            Dispatcher.CurrentDispatcher.Invoke(() => {}, DispatcherPriority.ApplicationIdle);
            Mark($"closed-{pass}");
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Mark("retained");
        GC.KeepAlive(window);
        return 0;
    }
}
