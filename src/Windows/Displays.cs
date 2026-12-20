using System.Runtime.InteropServices;
using System.Windows;

namespace DynamicIsland;

internal sealed record DisplayInfo(string Id, Rect Bounds, bool Primary)
{
    internal int Number { get; init; }
    internal int Anchor { get; init; } = 1;
    internal Point IslandCenter(double dpi)
    {
        double shift = Math.Max(0, Bounds.Width / 2 - 310 * dpi);
        return new Point(Center.X + (Anchor - 1) * shift, Center.Y);
    }
    internal IntPtr Handle { get; init; }
    internal Point Center => new(Bounds.Left + Bounds.Width / 2, Bounds.Top + Bounds.Height / 2);
    internal bool Accepts(Point p) => Math.Abs(p.X - Center.X) <= Bounds.Width * .24
        && Math.Abs(p.Y - Center.Y) <= Bounds.Height * .24;
}

static partial class Native
{
    public static IntPtr ActiveMonitor(IntPtr self)
    {
        var window = GetForegroundWindow();
        return window == self || window == IntPtr.Zero || window == GetShellWindow() || IsToolWindow(window)
            ? IntPtr.Zero : MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST);
    }


    delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")]
    static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
    internal static bool Down(int key) => GetAsyncKeyState(key) < 0;
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Description;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Registry;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string name,uint index,ref DisplayDevice device,uint flags);
    static string DeviceKey(string name)
    {
        var device=new DisplayDevice {Size=Marshal.SizeOf<DisplayDevice>()};
        if(!EnumDisplayDevices(name,0,ref device,1)||string.IsNullOrEmpty(device.Id))return name;
        string key="Monitor"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(device.Id)))[..20];
        if (Settings.Display == name) { Settings.Display = key; Settings.SaveDisplay(); }
        return key;
    }

    internal static DisplayInfo[] Displays()
    {
        var list = new List<DisplayInfo>();
        EnumDisplayMonitors(default, default, (monitor, _, _, _) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), Device = "" };
            if (GetMonitorInfoEx(monitor, ref info))
            {
                var r = info.rcMonitor;
                string id = DeviceKey(info.Device);
                int.TryParse(new string(info.Device.Where(char.IsDigit).ToArray()),out int number);
                list.Add(new(id, new Rect(r.Left, r.Top, r.Right-r.Left, r.Bottom-r.Top), (info.dwFlags & 1) != 0) { Handle = monitor, Number = number, Anchor = Settings.Anchor(id) });
            }
            return true;
        }, default);
        return list.OrderByDescending(x => x.Primary).ThenBy(x => x.Id).ToArray();
    }

    internal static void PlaceAt(IntPtr hwnd, Point center, double top, double width, double height, double scale)
    {
        int w = (int)Math.Round(width * scale);
        MoveAndSize(hwnd, (int)Math.Round(center.X - w / 2.0), (int)Math.Round(top), w, (int)Math.Round(height * scale));
    }
}
