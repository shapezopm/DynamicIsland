using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DynamicIsland;

sealed class AlarmWakeTimer : IDisposable
{
    const int WakeNotSupported = 50;
    SafeWaitHandle? _timer;
    DateTimeOffset? _due;

    public void Schedule(DateTimeOffset? due)
    {
        if (due == _due) return;
        _due = due;
        if (due is null || due <= DateTimeOffset.Now)
        {
            if (_timer is { IsInvalid: false }) CancelWaitableTimer(_timer);
            return;
        }

        _timer ??= CreateWaitableTimer(IntPtr.Zero, false, null);
        if (_timer.IsInvalid)
        {
            App.Log(new Win32Exception(Marshal.GetLastWin32Error(), "Cannot create alarm wake timer."));
            _timer.Dispose();
            _timer = null;
            return;
        }

        long dueFileTime = due.Value.ToFileTime();
        Marshal.SetLastPInvokeError(0);
        bool armed = SetWaitableTimer(_timer, in dueFileTime, 0, IntPtr.Zero, IntPtr.Zero, true);
        int error = Marshal.GetLastPInvokeError();
        if (!armed || error == WakeNotSupported)
        {
            CancelWaitableTimer(_timer);
            App.Log(new Win32Exception(error, "Windows could not schedule wake for the alarm."));
        }
    }

    public void Dispose()
    {
        Schedule(null);
        _timer?.Dispose();
        _timer = null;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateWaitableTimerW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeWaitHandle CreateWaitableTimer(IntPtr attributes, [MarshalAs(UnmanagedType.Bool)] bool manualReset, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetWaitableTimer(SafeWaitHandle timer, in long dueTime, int period, IntPtr completion,
        IntPtr argument, [MarshalAs(UnmanagedType.Bool)] bool resume);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CancelWaitableTimer(SafeWaitHandle timer);
}
