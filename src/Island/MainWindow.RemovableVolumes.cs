using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace DynamicIsland;

public partial class MainWindow
{
    const int DeviceChangeMessage = 0x0219, DeviceArrival = 0x8000, DeviceRemoval = 0x8004;
    const int VolumeDeviceType = 2, VolumeNotificationSize = 20;
    const int VolumeUnitMaskOffset = 12, VolumeFlagsOffset = 16, NetworkVolumeFlag = 2;
    readonly Dictionary<string, object> _arrivingVolumes = new(StringComparer.OrdinalIgnoreCase);

    IntPtr OnRemovableVolumeMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != DeviceChangeMessage || wParam.ToInt64() is not (DeviceArrival or DeviceRemoval) || lParam == IntPtr.Zero
            || Marshal.ReadInt32(lParam) < VolumeNotificationSize || Marshal.ReadInt32(lParam, 4) != VolumeDeviceType
            || (Marshal.ReadInt16(lParam, VolumeFlagsOffset) & NetworkVolumeFlag) != 0)
            return IntPtr.Zero;

        int mask = Marshal.ReadInt32(lParam, VolumeUnitMaskOffset);
        for (int i = 0; i < 26; i++)
        {
            if ((mask & (1 << i)) == 0) continue;
            string root = $"{(char)('A' + i)}:\\";
            if (wParam.ToInt64() == DeviceRemoval) _arrivingVolumes.Remove(root);
            else if (!_arrivingVolumes.ContainsKey(root))
            {
                var arrival = new object();
                _arrivingVolumes.Add(root, arrival);
                _ = ShowRemovableVolumeAsync(root, arrival);
            }
        }
        return IntPtr.Zero;
    }

    async Task ShowRemovableVolumeAsync(string root, object arrival)
    {
        string? label = null;
        for (int attempt = 0; attempt < 4 && label is null; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(350));
            if (!IsCurrentArrival()) return;
            label = await Task.Run(() => ReadRemovableVolumeLabel(root));
        }
        if (!IsCurrentArrival()) return;
        if (label is null)
        {
            _arrivingVolumes.Remove(root);
            return;
        }

        Notify(Glyph.Folder, _orange, label.Length == 0 ? IslandLocale.T("system.usb","USB-накопитель") : label,
            IslandLocale.F("system.driveConnected","Накопитель {0} подключён",root[..2]), seconds: 6, open: () => OpenRemovableVolume(root, arrival),
            key: "removable-volume:" + root, isRelevant: IsCurrentArrival, actionLabel: IslandLocale.T("system.open","Открыть"));

        bool IsCurrentArrival() => IsLoaded && _arrivingVolumes.TryGetValue(root, out object? current)
            && ReferenceEquals(current, arrival);
    }

    static string? ReadRemovableVolumeLabel(string root)
    {
        try
        {
            var drive = new DriveInfo(root);
            return drive.DriveType == DriveType.Removable && drive.IsReady ? drive.VolumeLabel : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    void OpenRemovableVolume(string root, object arrival)
    {
        if (!_arrivingVolumes.TryGetValue(root, out object? current) || !ReferenceEquals(current, arrival)
            || ReadRemovableVolumeLabel(root) is null) return;
        try
        {
            Process.Start(new ProcessStartInfo(root) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException) { App.Log(ex); }
    }
}
