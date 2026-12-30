using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Media.Control;
using DynamicIsland;

static class WinRtLifetimeProbe
{
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);

    static bool IsBelow(IntPtr window,IntPtr front)
    {
        for(var previous=GetWindow(window,3);previous!=IntPtr.Zero;previous=GetWindow(previous,3))
            if(previous==front) return true;
        return false;
    }

    static void Pump(int milliseconds)
    {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(milliseconds)};
        timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    static void DrainFinalizers()
    {
        GC.Collect();
        // Keep the owning STA responsive while WinRT's finalizer marshals back.
        Wait(Task.Run(GC.WaitForPendingFinalizers));
    }

    static void Wait(Task task)
    {
        var timeout=Environment.TickCount64+7000;
        while(!task.IsCompleted && Environment.TickCount64<timeout) Pump(12);
        if (!task.IsCompleted) throw new TimeoutException("Isolated WinRT lifetime operation stalled.");
        task.GetAwaiter().GetResult();
    }

    static T Get<T>(Task<T> task) { Wait(task); return task.GetAwaiter().GetResult(); }

    internal static int GlassLifetime()
    {
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        var front=new Window
        {
            ShowInTaskbar=false, ShowActivated=false, Topmost=true, WindowStyle=WindowStyle.None, AllowsTransparency=true,
            Left=-14000,Top=-14000,Width=640,Height=350,ResizeMode=ResizeMode.NoResize,Background=Brushes.Transparent
        };
        front.Show();
        var glass=new Glass(front);
        var frontHandle=new WindowInteropHelper(front).Handle;
        try
        {
            glass.Show();
            if(!glass.IsOn) throw new InvalidOperationException("Native backdrop could not open on this machine.");
            VerifyBehind();
            CheckCommit();
            front.Hide();
            glass.Place();
            if(IsWindowVisible(glass.Handle)) throw new InvalidOperationException("The glass cannot stay visible when the WPF owner is hidden.");
            front.Show();
            glass.Place();
            VerifyBehind();
            Native.Hide(glass.Handle);
            glass.Place();
            VerifyBehind();
            Native.KeepOnTop(glass.Handle);
            if(IsBelow(glass.Handle,frontHandle)) throw new InvalidOperationException("The isolated fault injection failed to raise the backdrop.");
            glass.Place();
            VerifyBehind();
            Console.WriteLine("OK backdrop is behind the real WPF surface at first show, hidden->show, and after promotion repair");
            for (int pass=0;pass<32;pass++)
            {
                for (int frame=0;frame<16;frame++)
                    glass.Cut((new Rect(80,0,320+frame,38+2*frame),18),(Rect.Empty,0),(Rect.Empty,0),(Rect.Empty,0),Matrix.Identity);
                DrainFinalizers();
                if (!glass.IsOn) throw new InvalidOperationException("Backdrop detached during an active shape.");
                if((pass&3)==3) {glass.Hide(); DrainFinalizers(); glass.Show(); VerifyBehind();}
            }
            Console.WriteLine("OK native backdrop survived 512 shape updates, 32 forced GC rounds, and eight close/reopen cycles");
            front.Topmost=false;
            glass.Place();
            VerifyBehind();
            Console.WriteLine("OK non-topmost WPF and its glass both stay below topmost windows");
            IntPtr finalGlass=glass.Handle;
            front.Close();
            if(IsWindowVisible(finalGlass) || glass.IsOn)
                throw new InvalidOperationException("Closing the owner must dispose and remove its glass window.");
            Console.WriteLine("OK closing the WPF owner disposes and removes its native glass");
            return 0;
            void CheckCommit()
            {
                glass.Cut((new Rect(80,0,320,38),18),(Rect.Empty,0),(Rect.Empty,0),(Rect.Empty,0),Matrix.Identity);
                if (!Get(glass.ConfirmCommitAsync(CancellationToken.None)))
                    throw new Exception("Native composition commit did not complete.");
                Console.WriteLine("OK submitted native glass shape committed on isolated HWND");
            }
            void VerifyBehind()
            {
                if (!IsWindowVisible(frontHandle)||!IsWindowVisible(glass.Handle)||!IsBelow(glass.Handle,frontHandle))
                    throw new InvalidOperationException("Native glass is not behind the actual visible WPF surface.");
            }
        }
        finally {glass.Hide();front.Close();}
    }

    internal static int ReadOnlyMedia()
    {
        var manager=Get(GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask());
        int propertyReads=0, coverReads=0;
        for(int pass=0;pass<32;pass++)
        {
            for(int i=0;i<32;i++)
            {
                foreach(var session in manager.GetSessions())
                {
                    _=session.GetPlaybackInfo().PlaybackStatus;
                    _=session.GetTimelineProperties().LastUpdatedTime;
                    if(i==0)
                    {
                        var properties=Get(session.TryGetMediaPropertiesAsync().AsTask());
                        propertyReads++;
                        if(properties?.Thumbnail is { } thumb)
                        {
                            using var source=Get(thumb.OpenReadAsync().AsTask());
                            using var stream=source.AsStreamForRead();
                            _=Get(stream.ReadAsync(new byte[4096],0,4096));
                            coverReads++;
                        }
                    }
                }
            }
            DrainFinalizers();
        }
        Console.WriteLine($"OK no commands issued: 1024 media enumeration passes, {propertyReads} property and {coverReads} thumbnail reads");
        return 0;
    }
}
