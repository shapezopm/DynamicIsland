using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DynamicIsland;

// Installed on the WPF thread. Only Space and the two Shift keys are tracked.
internal sealed class SpacePlaybackHook : IDisposable
{
    const int KeyboardLowLevel = 13, Space = 0x20;
    const int LeftShift = 0xA0, RightShift = 0xA1;
    const int KeyDown = 0x100, KeyUp = 0x101, SysKeyDown = 0x104, SysKeyUp = 0x105;
    readonly Func<bool> _eligible;
    readonly Action _pressed;
    readonly Action _shiftPressed;
    readonly HashSet<int> _shiftKeysDown = [];
    readonly HookProc _callback;
    readonly SpacePlaybackGesture _gesture = new(Native.IsSpaceDown);
    IntPtr _hook;

    public SpacePlaybackHook(Func<bool> eligible, Action pressed, Action shiftPressed)
    {
        _eligible = eligible;
        _pressed = pressed;
        _shiftPressed = shiftPressed;
        _callback = Handle;
        _hook = SetWindowsHookEx(KeyboardLowLevel, _callback, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot register island Space handler.");
    }

    IntPtr Handle(int code, IntPtr message, IntPtr data)
    {
        int kind = unchecked((int)message.ToInt64());
        if (code >= 0 && kind is KeyDown or KeyUp or SysKeyDown or SysKeyUp)
        {
            try
            {
                int key = Marshal.ReadInt32(data);
                bool down = kind is KeyDown or SysKeyDown;
                if (key is LeftShift or RightShift)
                {
                    if (!down) _shiftKeysDown.Remove(key);
                    else if (_shiftKeysDown.Add(key) && _shiftKeysDown.Count == 1) _shiftPressed();
                }
                else if (key == Space)
                {
                    var result = _gesture.Process(down, down && _eligible());
                    if (result != SpacePlaybackGesture.Result.Pass)
                    {
                        // The callback only posts work; playback must not block the hook.
                        if (result == SpacePlaybackGesture.Result.Toggle) _pressed();
                        return new IntPtr(1);
                    }
                }
            }
            catch (Exception ex) { App.Log(ex); }
        }
        return CallNextHookEx(_hook, code, message, data);
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        GC.KeepAlive(_callback);
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int type, HookProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? moduleName);
}
