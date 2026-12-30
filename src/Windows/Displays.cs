using System.Runtime.InteropServices;
using System.Windows;

namespace DynamicIsland;

internal sealed record DisplayInfo(string Id, Rect Bounds, bool Primary)
{
    internal double Inches { get; init; }
    internal int Number { get; init; }
    internal DisplayRotation? Rotation { get; init; }
    internal Point ActivitySlotCenter(int slot,double dpi)
    {
        double shift = Math.Max(0, Bounds.Width / 2 - 310 * dpi);
        return new Point(Center.X + (slot - 1) * shift, Center.Y);
    }
    internal IntPtr Handle { get; init; }
    internal Point Center => new(Bounds.Left + Bounds.Width / 2, Bounds.Top + Bounds.Height / 2);
    internal bool Accepts(Point p) => Math.Abs(p.X - Center.X) <= Bounds.Width * .24
        && Math.Abs(p.Y - Center.Y) <= Bounds.Height * .24;
}

static partial class Native
{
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
    static string DeviceKey(string name, out double inches)
    {
        inches=0;
        var device=new DisplayDevice {Size=Marshal.SizeOf<DisplayDevice>()};
        if(!EnumDisplayDevices(name,0,ref device,1)||string.IsNullOrEmpty(device.Id))return name;
        var parts=device.Id.Split('#');
        if (parts.Length>=3)
        {
            try
            {
                using var monitor=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    $@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{parts[1]}\{parts[2]}\Device Parameters");
                if (monitor?.GetValue("EDID") is byte[] {Length:>=128} edid && edid[21]>0 && edid[22]>0)
                    inches=Math.Sqrt(edid[21]*edid[21]+edid[22]*edid[22])/2.54;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { }
        }
        string key="Monitor"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(device.Id)))[..20];
        Settings.MigrateLegacyPinnedDisplay(name,key);
        return key;
    }

    internal static DisplayRotation? DisplayModeRotation(uint fields, uint value)
    {
        const uint dmDisplayOrientation = 0x80;
        return (fields & dmDisplayOrientation) != 0 && value <= 3 ? (DisplayRotation)value : null;
    }

    static DisplayRotation? ReadDisplayRotation(string device)
    {
        const int enumCurrentSettings = -1;
        var mode = new DISPLAYMODE { Size = (ushort)Marshal.SizeOf<DISPLAYMODE>() };
        return EnumDisplaySettings(device, enumCurrentSettings, ref mode)
            ? DisplayModeRotation(mode.Fields, mode.DisplayOrientation)
            : null;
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
                string id = DeviceKey(info.Device,out double inches);
                int.TryParse(new string(info.Device.Where(char.IsDigit).ToArray()),out int number);
                list.Add(new(id, new Rect(r.Left, r.Top, r.Right-r.Left, r.Bottom-r.Top), (info.dwFlags & 1) != 0) { Inches = inches, Handle = monitor, Number = number, Rotation = ReadDisplayRotation(info.Device) });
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
