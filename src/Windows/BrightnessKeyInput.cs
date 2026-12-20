using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DynamicIsland;

// Observe only HID Consumer Control; do not consume or synthesize any input.
sealed class BrightnessKeyInput : IDisposable
{
    const ushort ConsumerPage = 0x0C, ConsumerControl = 0x01, BrightnessIncrement = 0x006F;
    const uint InputSink = 0x100, DeviceNotify = 0x2000, Remove = 0x01;
    const int InputMessage = 0x00FF, DeviceChangeMessage = 0x00FE, DeviceRemoval = 2;
    const uint ReadInput = 0x10000003, PreparsedData = 0x20000005, Hid = 2;
    const int HidSuccess = 0x00110000, InputReport = 0;
    static readonly int HeaderBytes = 8 + IntPtr.Size * 2;
    static readonly uint RegistrationBytes = (uint)Marshal.SizeOf<Registration>();

    readonly HwndSource _source;
    readonly Action _onIncrement;
    readonly BrightnessReportGate _reports = new();
    bool _disposed;

    BrightnessKeyInput(HwndSource source, Action onIncrement)
    {
        _source = source;
        _onIncrement = onIncrement;
    }

    internal static BrightnessKeyInput? TryAttach(HwndSource source, Action onIncrement)
    {
        if (source.IsDisposed || source.Handle == 0) return null;
        if (!Register(InputSink | DeviceNotify, source.Handle)) return null;
        var input = new BrightnessKeyInput(source, onIncrement);
        try
        {
            source.AddHook(input.Handle);
            source.Disposed += input.SourceDisposed;
            return input;
        }
        catch (InvalidOperationException)
        {
            Register(Remove, 0);
            return null;
        }
    }

    nint Handle(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == InputMessage) Read(lParam);
        else if (message == DeviceChangeMessage && wParam == DeviceRemoval) _reports.Forget(lParam);
        return 0; // Leave handled untouched, including foreground WM_INPUT cleanup.
    }

    void Read(nint input)
    {
        uint size = 0;
        uint headerBytes = (uint)HeaderBytes;
        if (GetRawInputData(input, ReadInput, null, ref size, headerBytes) != 0
            || size < headerBytes + 8 || size > 64 * 1024) return;
        var bytes = new byte[(int)size];
        uint received = GetRawInputData(input, ReadInput, bytes, ref size, headerBytes);
        int offset = HeaderBytes + 8;
        if (received < (uint)offset || received > (uint)bytes.Length
            || BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Hid) return;

        nint device = IntPtr.Size == 8
            ? (nint)BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(8))
            : (nint)BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8));
        uint reportLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(HeaderBytes));
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(HeaderBytes + 4));
        if (device == 0 || reportLength == 0 || count == 0
            || count > (received - (uint)offset) / reportLength) return;

        uint preparsedBytes = 0;
        if (GetRawInputDeviceInfoW(device, PreparsedData, 0, ref preparsedBytes) != 0
            || preparsedBytes == 0 || preparsedBytes > 64 * 1024) return;
        nint preparsed = Marshal.AllocHGlobal((int)preparsedBytes);
        try
        {
            if (GetRawInputDeviceInfoW(device, PreparsedData, preparsed, ref preparsedBytes) == uint.MaxValue)
                return;
            uint capacity = HidP_MaxUsageListLength(InputReport, ConsumerPage, preparsed);
            if (capacity == 0 || capacity > 512) return;
            var usages = new ushort[(int)capacity];
            var report = new byte[(int)reportLength];
            for (uint i = 0; i < count; i++, offset += report.Length)
            {
                bytes.AsSpan(offset, report.Length).CopyTo(report);
                uint usageCount = capacity;
                if (HidP_GetUsages(InputReport, ConsumerPage, 0, usages, ref usageCount,
                        preparsed, report, reportLength) != HidSuccess || usageCount > capacity) continue;
                bool pressed = Array.IndexOf(usages, BrightnessIncrement, 0, (int)usageCount) >= 0;
                if (_reports.Accept(device, report[0], pressed, Environment.TickCount64)) _onIncrement();
            }
        }
        finally { Marshal.FreeHGlobal(preparsed); }
    }

    void SourceDisposed(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _source.Disposed -= SourceDisposed;
        if (!_source.IsDisposed) _source.RemoveHook(Handle);
        Register(Remove, 0);
        _reports.Clear();
    }

    static bool Register(uint flags, nint handle) =>
        RegisterRawInputDevices([new Registration
        {
            UsagePage = ConsumerPage, Usage = ConsumerControl, Flags = flags, Target = handle
        }], 1, RegistrationBytes);

    [StructLayout(LayoutKind.Sequential)]
    struct Registration
    {
        internal ushort UsagePage, Usage;
        internal uint Flags;
        internal nint Target;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool RegisterRawInputDevices([In] Registration[] devices, uint count, uint size);

    [DllImport("user32.dll")]
    static extern uint GetRawInputData(nint input, uint command, [Out] byte[]? bytes, ref uint size, uint headerSize);

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern uint GetRawInputDeviceInfoW(nint device, uint command, nint data, ref uint size);

    [DllImport("hid.dll")]
    static extern uint HidP_MaxUsageListLength(int reportType, ushort usagePage, nint preparsedData);

    [DllImport("hid.dll")]
    static extern int HidP_GetUsages(int reportType, ushort usagePage, ushort linkCollection,
        [Out] ushort[] usages, ref uint usageCount, nint preparsedData, [In] byte[] report, uint reportLength);
}
