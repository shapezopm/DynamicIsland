using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using DynamicIsland;

internal static class BrightnessShellProbe
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
    [DllImport("user32", CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
    public static int Run()
    {
        var ui = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
        var w = new MainWindow(); // No HWND, OnLoaded, integrations, or writes to hardware.
        object? Call(string method, params object?[] args) => typeof(MainWindow).GetMethod(method,F)!.Invoke(w,args);
        object? Field(string field) => typeof(MainWindow).GetField(field,F)!.GetValue(w);
        int shell = RegisterWindowMessage("SHELLHOOK");
        int uiThread = Environment.CurrentManagedThreadId;
        bool offUi = true;
        void Expect(bool ok,string title) { if(!ok) throw new InvalidOperationException(title); Console.WriteLine("OK "+title); }
        void Signal(int id=55, int? msg=null) => Call("OnShellMessage", IntPtr.Zero, msg??shell, (IntPtr)id, IntPtr.Zero, false);
        bool Busy() => (bool)Field("_processingBrightnessShell")!;
        void PumpUntil(Func<bool> ready)
        {
            var limit=Stopwatch.StartNew();
            while(!ready() && limit.ElapsedMilliseconds < 4000)
            {
                var frame=new DispatcherFrame();
                ui.BeginInvoke(DispatcherPriority.Background, new Action(()=>frame.Continue=false));
                Dispatcher.PushFrame(frame); Thread.Sleep(1);
            }
            if(!ready()) throw new TimeoutException("isolated WPF brightness probe");
        }
        double Target() => ((Spring)Field("_brightnessOvershoot")!).Target;
        void Samples(params int?[] levels)
        {
            var q = new Queue<int?>(levels);
            w.BrightnessReader=()=>{ offUi &= Environment.CurrentManagedThreadId!=uiThread; return q.Dequeue(); };
        }
        Expect(shell != 0 && Native.IsBrightnessShellSignal(shell,55) && !Native.IsBrightnessShellSignal(shell+1,55)
            && !Native.IsBrightnessShellSignal(shell,12), "only registered shell message 55 qualifies");
        Expect(Native.MediaKeyOf(shell,12,(IntPtr)(10<<16))==Native.MediaKey.VolumeUp
            && Native.MediaKeyOf(shell,55,0)==null, "volume APPCOMMAND unchanged, not a brightness action");
        Signal(55,shell+1); Signal(7);
        Expect(!Busy() && Field("_brightness") is null,"wrong message and shell code do nothing");
        Samples(100); Signal(); PumpUntil(()=>!Busy());
        Expect(w.BrightText.Text=="100" && Equals(Field("_transientView")?.ToString(),"Brightness") && Target()==0,
            "first explicit shell input shows level but cannot infer limit hit");
        Samples(100,100); Signal(); PumpUntil(()=>!Busy());
        Expect(Target()==7, "repeated 100 with two fresh samples pushes right");
        Call("ReleaseBrightnessOvershoot");
        Samples(100,90); Signal(); PumpUntil(()=>!Busy());
        Expect(w.BrightText.Text=="90" && Target()==0,"late downward driver update never pushes right");
        Samples(80); Signal(); PumpUntil(()=>!Busy());
        Expect(w.BrightText.Text=="80" && Target()==0,"ordinary decrease updates HUD");
        Samples(100); Signal(); PumpUntil(()=>!Busy());
        Expect(w.BrightText.Text=="100" && Target()==7,"normal arrival uses existing cap spring");
        Call("ReleaseBrightnessOvershoot");
        Samples(100,100); Signal(); PumpUntil(()=>!Busy());
        Expect(Target()==7,"distinct next shell input not swallowed by fallback debounce");
        Call("ReleaseBrightnessOvershoot");
        Samples((int?)null); Signal(); PumpUntil(()=>!Busy());
        Expect(Target()==0,"failed sample does not invent a right push");
        Samples(101); Signal(); PumpUntil(()=>!Busy());
        Expect(Target()==0 && w.BrightText.Text=="100","invalid reading ignored rather than clamped");
        Samples((int?)null); Signal(); Call("OnBrightnessIncreaseInput"); PumpUntil(()=>!Busy());
        Expect(Target()==7, "explicit HID fallback survives failed shell read");
        Call("ReleaseBrightnessOvershoot");
        using var blocked=new ManualResetEventSlim();
        using var release=new ManualResetEventSlim();
        int index=0, beforeFinal=0;
        w.BrightnessReader=()=>{
            switch(Interlocked.Increment(ref index)) {
                case 1: return 100;
                case 2: blocked.Set(); if(!release.Wait(3000)) return null; return 100;
                default: Volatile.Write(ref beforeFinal,1); return 85;
            }};
        Signal(); PumpUntil(()=>blocked.IsSet); Signal(); release.Set();
        PumpUntil(()=>Volatile.Read(ref beforeFinal)!=0);
        Expect(Target()==0,"superseded blocked cap sample does not trigger right push");
        PumpUntil(()=>!Busy());
        Expect(w.BrightText.Text=="85" && Target()==0,"newer down resolves without stale UI");
        Samples(85); Signal(); PumpUntil(()=>!Busy());
        Expect(w.BrightText.Text=="85" && Target()==0,"unchanged noncap renews only the brightness HUD");
        var expiry = Stopwatch.StartNew();
        PumpUntil(()=>expiry.ElapsedMilliseconds >= 850);
        Samples(85); Signal(); PumpUntil(()=>!Busy());
        PumpUntil(()=>expiry.ElapsedMilliseconds >= 1800);
        Expect(Equals(Field("_transientView")?.ToString(),"Brightness"),
            "second shell input renews actual compact HUD beyond first deadline");
        PumpUntil(()=>Field("_transientView") is null);
        Expect(expiry.ElapsedMilliseconds >= 2400 && expiry.ElapsedMilliseconds < 3800,
            "compact HUD expires normally after last shell input, not indefinitely");
        Samples(100); Signal(); Call("StopBrightnessMonitoring"); Call("StopBrightnessMonitoring"); PumpUntil(()=>!Busy());
        Expect(w.BrightText.Text=="85" && Target()==0,"closed window drops late sample");
        Expect(offUi,"panel reader never runs on WPF thread");
        var g=new BrightnessCueGate();
        Expect(g.Accept(BrightnessCueSource.Hid,100,100,1000) && g.BeginShell(1015) && !g.BeginShell(1045),
            "HID-first duplicate is paired with one shell press only");
        g.FinishShell(1200);
        Expect(!g.Accept(BrightnessCueSource.Notification,100,100,1230) && g.Accept(BrightnessCueSource.Hid,100,100,1450),
            "shell-first duplicate ignored; fallback returns once shell is absent");
        return 0;
    }
}