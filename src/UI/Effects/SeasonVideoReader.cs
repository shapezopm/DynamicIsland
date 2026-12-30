using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace DynamicIsland;

internal sealed record VideoFrame(int Width, int Height, int Stride, byte[] Pixels, TimeSpan Position, TimeSpan? Duration, Action<byte[]>? Recycle=null):IDisposable
{
    int disposed;
    public void Dispose(){if(Interlocked.Exchange(ref disposed,1)==0)Recycle?.Invoke(Pixels);}
}

// Scoped pool: one outstanding UI frame, one pending frame, one producer.
// No global pool intentionally retaining movie-sized buffers after teardown.
internal sealed class SeasonFrameBuffers
{
    readonly Stack<byte[]> free=new();
    public byte[] Rent(int size)
    {
        lock(free){while(free.Count>0){var b=free.Pop();if(b.Length==size)return b;}}
        return GC.AllocateUninitializedArray<byte>(size);
    }
    public void Return(byte[] bytes){lock(free){if(free.Count<3)free.Push(bytes);}}
}

internal sealed record AudioFrame(int SampleRate, int Channels, byte[] Pcm, TimeSpan Position, TimeSpan Duration);

/// <summary>Local MP4 playback for Windows installations without the legacy WMP renderer.</summary>
internal static class SeasonVideoReader
{
    const uint Video = 0xfffffffc, All = 0xfffffffe, Source = 0xffffffff;
    static readonly Guid Advanced = new("0f81da2c-b537-4672-a8b2-a681b17307a3"), Basic = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"),
        Major = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
        VideoType = new("73646976-0000-0010-8000-00aa00389b71"), Rgb32 = new("00000016-0000-0010-8000-00aa00389b71"),
        Size = new("1652c33d-d6b2-4012-b834-72030849a37d"), Stride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),
        Duration = new("6c990d33-bb8e-477a-8598-0d5d96fcd88a"), Buffer2D = new("7dc9d5f9-9ed9-44ec-9bbf-0600bb589fbb");

    // The returned array belongs to the recipient. No dispatcher, queue, audio endpoint or timer survives playback.
    public static Task PlayAsync(string path, Action<VideoFrame> frame, CancellationToken token, bool audio = true, Action<AudioFrame>? pcmProbe = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Expected a local MP4 path.", nameof(path));
        var local = Path.GetFullPath(path);
        if (!File.Exists(local)) throw new FileNotFoundException("Greeting video not found.", local);
        return Task.Factory.StartNew(() => Run(local, frame, token, audio, pcmProbe), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    static void Run(string path, Action<VideoFrame> frame, CancellationToken token, bool audio = true, Action<AudioFrame>? pcmProbe = null)
    {
        token.ThrowIfCancellationRequested();
        Check(CoInitializeEx(0, 0));
        try
        {
            Check(MFStartup(0x00020070, 0));
            try
            {
                nint reader = 0;
                try
                {
                    try { reader = Open(path, true); } // ask the video processor to resize for the small Island surface
                    catch (COMException) { token.ThrowIfCancellationRequested(); reader = Open(path, false); }
                    var format = Format(reader);
                    var duration = PresentationDuration(reader);
                    var clock = new Stopwatch();
                    var buffers=new SeasonFrameBuffers();
                    long first = -1, lastEnd = 0;
                    AudioTrack? track = null;
                    if (audio || pcmProbe != null)
                    {
                        try { track = new AudioTrack(path, audio, pcmProbe); }
                        catch (Exception ex) when (pcmProbe == null && (ex is COMException or InvalidOperationException or InvalidDataException))
                        { Trace.WriteLine("Greeting audio unavailable: " + ex.Message); }
                    }
                    try {
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        nint sample = 0;
                        try
                        {
                            Check(Method<Read>(reader, 9)(reader, Video, 0, out _, out uint flags, out long stamp, out sample));
                            if ((flags & 1) != 0) throw new InvalidDataException("Media Foundation source reader signalled an error.");
                            if ((flags & 0x20) != 0) format = Format(reader);
                            if (sample != 0)
                            {
                                if (!clock.IsRunning)
                                {
                                    first = stamp;
                                    track?.Pump(first, 0, token);
                                    track?.Start();
                                    clock.Start();
                                }
                                long elapsed = Math.Max(0, checked(stamp - first));
                                track?.Pump(first, clock.Elapsed.Ticks, token);
                                Wait(clock, elapsed, token);
                                lastEnd = elapsed;
                                if (Method<SampleDuration>(sample, 37)(sample, out long length) >= 0 && length > 0)
                                    lastEnd = checked(elapsed + length);
                                // The UI can coalesce callbacks; also skip frames already obsolete after a long UI stall.
                                if (elapsed == 0 || clock.Elapsed.Ticks - elapsed < TimeSpan.TicksPerSecond / 6)
                                    {
                                        var decoded=new VideoFrame(format.W, format.H, format.W * 4, Pixels(sample, format, buffers), TimeSpan.FromTicks(elapsed), duration,buffers.Return);
                                        try{frame(decoded);}catch{decoded.Dispose();throw;}
                                    }
                            }
                            if ((flags & 2) != 0) break;
                        }
                        finally { Release(sample); }
                    }
                    if (!clock.IsRunning) throw new InvalidDataException("The selected video contains no decodable pictures.");
                    long end = Math.Max(lastEnd, duration?.Ticks ?? 0);
                    if (track != null) track.Finish(clock, first, end, token);
                    else Wait(clock, end, token);
                    }
                    finally { track?.Dispose(); }
                }
                finally { Release(reader); }
            }
            finally { MFShutdown(); }
        }
        finally { CoUninitialize(); }
    }

    static void Wait(Stopwatch clock, long ticks, CancellationToken token)
    {
        if (ticks > TimeSpan.TicksPerHour * 2) throw new InvalidDataException("Greeting exceeds the supported duration.");
        var left = TimeSpan.FromTicks(ticks) - clock.Elapsed;
        if (left > TimeSpan.Zero) token.WaitHandle.WaitOne(left);
        token.ThrowIfCancellationRequested();
    }

    static nint Open(string path, bool resize)
    {
        nint attrs = 0, reader = 0, media = 0, native = 0;
        try
        {
            Check(MFCreateAttributes(out attrs, 1));
            Check(Method<SetU32>(attrs, 21)(attrs, resize ? Advanced : Basic, 1));
            Check(MFCreateSourceReaderFromURL(path, attrs, out reader));
            Check(Method<Select>(reader, 4)(reader, All, 0));
            Check(Method<Select>(reader, 4)(reader, Video, 1));
            Check(Method<GetNative>(reader, 5)(reader, Video, 0, out native));
            var (width, height) = Dimensions(native);
            if ((long)width * height > 3840 * 2160 || width > 4096 || height > 4096)
                throw new InvalidDataException("Greeting resolution exceeds the decoder limit.");
            Check(MFCreateMediaType(out media));
            var set = Method<SetGuid>(media, 24);
            Check(set(media, Major, VideoType)); Check(set(media, Subtype, Rgb32));
            if (resize)
            {
                double scale = Math.Min(1d, Math.Min(960d / width, 540d / height));
                uint w = (uint)Math.Max(2, 2 * (int)Math.Round(width * scale / 2));
                uint h = (uint)Math.Max(2, 2 * (int)Math.Round(height * scale / 2));
                Check(Method<SetU64>(media, 22)(media, Size, ((ulong)w << 32) | h));
            }
            Check(Method<SetType>(reader, 7)(reader, Video, 0, media));
            _ = Format(reader);
            var result = reader; reader = 0; return result;
        }
        finally { Release(native); Release(media); Release(reader); Release(attrs); }
    }

    static (int W, int H) Dimensions(nint type)
    {
        Check(Method<GetU64>(type, 8)(type, Size, out ulong packed));
        int w = checked((int)(packed >> 32)), h = checked((int)(uint)(packed & uint.MaxValue));
        if (w <= 0 || h <= 0) throw new InvalidDataException("Invalid video dimensions.");
        return (w, h);
    }

    static (int W, int H, int Pitch) Format(nint reader)
    {
        nint type = 0;
        try
        {
            Check(Method<GetTypeFn>(reader, 6)(reader, Video, out type));
            Check(Method<GetGuid>(type, 10)(type, Subtype, out Guid sub));
            if (sub != Rgb32) throw new InvalidDataException("Decoder did not negotiate RGB32.");
            var (w, h) = Dimensions(type);
            if ((long)w * h > 1280 * 720 || w > 1920 || h > 1920) throw new InvalidDataException("Output frame is too large.");
            int stride = Method<GetU32>(type, 7)(type, Stride, out uint raw) >= 0 ? unchecked((int)raw) : -w * 4;
            return (w, h, stride);
        }
        finally { Release(type); }
    }

    static TimeSpan? PresentationDuration(nint reader)
    {
        Variant pv = default;
        try
        {
            if (Method<Presentation>(reader, 12)(reader, Source, Duration, ref pv) < 0 || pv.Type != 21 || pv.Value <= 0)
                return null;
            if (pv.Value > TimeSpan.TicksPerHour * 2) throw new InvalidDataException("Greeting exceeds the supported duration.");
            return TimeSpan.FromTicks(pv.Value);
        }
        finally { PropVariantClear(ref pv); }
    }

    static byte[] Pixels(nint sample, (int W, int H, int Pitch) f, SeasonFrameBuffers buffers)
    {
        nint buffer = 0, two = 0;
        try
        {
            Check(Method<BufferFn>(sample, 41)(sample, out buffer));
            var iid = Buffer2D;
            if (Marshal.QueryInterface(buffer, ref iid, out two) >= 0)
            {
                Check(Method<Lock2D>(two, 3)(two, out nint top, out int pitch));
                try { return CopyRows(top, pitch, f.W, f.H,buffers); }
                finally { Method<Unlock>(two, 4)(two); }
            }
            Check(Method<Lock>(buffer, 3)(buffer, out nint data, out _, out uint length));
            try
            {
                long abs = Math.Abs((long)f.Pitch);
                if (abs * (f.H - 1) + f.W * 4 > length) throw new InvalidDataException("Truncated video buffer.");
                return CopyRows(f.Pitch < 0 ? data + checked((int)(abs * (f.H - 1))) : data, f.Pitch, f.W, f.H,buffers);
            }
            finally { Method<Unlock>(buffer, 4)(buffer); }
        }
        finally { Release(two); Release(buffer); }
    }

    static byte[] CopyRows(nint top, int pitch, int width, int height, SeasonFrameBuffers buffers)
    {
        int row = width * 4;
        if (top == 0 || Math.Abs((long)pitch) < row || Math.Abs((long)pitch) > 1024 * 1024)
            throw new InvalidDataException("Invalid video row pitch.");
        byte[] pixels = buffers.Rent(checked(row * height));
        if (pitch == row) Marshal.Copy(top, pixels, 0, pixels.Length);
        else for (int y = 0; y < height; y++) Marshal.Copy(top + checked(y * pitch), pixels, y * row, row);
        return pixels;
    }

    sealed class AudioTrack : IDisposable
    {
        const uint Stream = 0xfffffffd;
        static readonly Guid AudioType = new("73647561-0000-0010-8000-00aa00389b71"),
            Pcm = new("00000001-0000-0010-8000-00aa00389b71"),
            Rate = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"),
            Channels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"),
            Bits = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        nint reader;
        WaveSink? sink;
        readonly Action<AudioFrame>? probe;
        readonly int rate, channels, align;
        long queued;
        bool eos;
        public AudioTrack(string path, bool audible, Action<AudioFrame>? probe)
        {
            this.probe = probe;
            nint media = 0, current = 0;
            try
            {
                Check(MFCreateSourceReaderFromURL(path, 0, out reader));
                Check(Method<Select>(reader, 4)(reader, All, 0));
                Check(Method<Select>(reader, 4)(reader, Stream, 1));
                Check(MFCreateMediaType(out media));
                var set = Method<SetGuid>(media, 24);
                Check(set(media, Major, AudioType)); Check(set(media, Subtype, Pcm));
                Check(Method<SetU32>(media, 21)(media, Bits, 16));
                Check(Method<SetType>(reader, 7)(reader, Stream, 0, media));
                Check(Method<GetTypeFn>(reader, 6)(reader, Stream, out current));
                var get = Method<GetU32>(current, 7);
                Check(get(current, Rate, out uint sr)); Check(get(current, Channels, out uint ch)); Check(get(current, Bits, out uint depth));
                if (sr < 8000 || sr > 192000 || ch < 1 || ch > 2 || depth != 16)
                    throw new InvalidDataException("Greeting audio must decode to mono or stereo 16-bit PCM.");
                rate = (int)sr; channels = (int)ch; align = channels * 2;
                if (audible) sink = new WaveSink(rate, channels);
            }
            catch { Dispose(); throw; }
            finally { Release(current); Release(media); }
        }
        public void Start() => sink?.Start();

        // Keep only a short queue ahead of the same PTS clock used for video.
        public void Pump(long videoStart, long position, CancellationToken token)
        {
            long target = ToFrames(position + TimeSpan.TicksPerMillisecond * 180);
            sink?.Reap();
            while (!eos && queued < target)
            {
                token.ThrowIfCancellationRequested();
                nint sample = 0, buffer = 0;
                try
                {
                    Check(Method<Read>(reader, 9)(reader, Stream, 0, out _, out uint flags, out long stamp, out sample));
                    if ((flags & (1 | 0x20)) != 0) throw new InvalidDataException("Greeting audio decoder changed format or failed.");
                    eos = (flags & 2) != 0;
                    if (sample == 0) continue;
                    Check(Method<BufferFn>(sample, 41)(sample, out buffer));
                    Check(Method<Lock>(buffer, 3)(buffer, out nint data, out _, out uint length));
                    try
                    {
                        if (length % align != 0 || length > rate * align) throw new InvalidDataException("Invalid audio sample length.");
                        long start = ToFrames(stamp - videoStart), count = length / align;
                        long gap = start - queued;
                        if (gap > rate / 4) throw new InvalidDataException("Unexpected long gap in greeting audio.");
                        if (gap > 1)
                        {
                            var silence = new byte[checked((int)gap * align)];
                            sink?.Write(silence); queued += gap;
                        }
                        long skip = Math.Max(0, queued - start);
                        if (skip <= 1 && start >= 0) skip = 0; // round-off at sample boundaries
                        if (skip >= count) continue;
                        var bytes = GC.AllocateUninitializedArray<byte>(checked((int)(count - skip) * align));
                        Marshal.Copy(data + checked((int)skip * align), bytes, 0, bytes.Length);
                        probe?.Invoke(new(rate, channels, bytes, TimeSpan.FromTicks(ToTicks(queued)), TimeSpan.FromTicks(ToTicks(count - skip))));
                        sink?.Write(bytes);
                        queued += count - skip;
                    }
                    finally { Method<Unlock>(buffer, 4)(buffer); }
                }
                finally { Release(buffer); Release(sample); }
            }
        }
        long ToFrames(long ticks) => (long)Math.Round(ticks * (double)rate / TimeSpan.TicksPerSecond);
        long ToTicks(long samples) => (long)Math.Round(samples * (double)TimeSpan.TicksPerSecond / rate);
        public void Finish(Stopwatch clock, long first, long end, CancellationToken token)
        {
            // Continue pumping a short audio tail after the last decoded picture.
            while (!eos && clock.Elapsed.Ticks < end)
            {
                Pump(first, clock.Elapsed.Ticks, token);
                Wait(clock, Math.Min(end, clock.Elapsed.Ticks + TimeSpan.TicksPerMillisecond * 35), token);
            }
            Wait(clock, Math.Max(end, ToTicks(queued)), token);
            sink?.Drain(token);
        }
        public void Dispose()
        {
            sink?.Dispose(); sink = null;
            Release(reader); reader = 0;
        }
    }

    // Shared default endpoint; never touch mixer/session volume or mute settings.
    sealed class WaveSink : IDisposable
    {
        nint handle;
        readonly System.Collections.Generic.List<nint> headers = new();
        static readonly uint HeaderSize = (uint)Marshal.SizeOf<WaveHeader>();
        static readonly int FlagOffset = (int)Marshal.OffsetOf<WaveHeader>(nameof(WaveHeader.Flags));
        public WaveSink(int rate, int channels)
        {
            var format = new WaveFormat { Tag = 1, Channels = (ushort)channels, Rate = (uint)rate,
                BytesPerSecond = (uint)(rate * channels * 2), Align = (ushort)(channels * 2), Bits = 16 };
            Mm(waveOutOpen(out handle, unchecked((nuint)(uint.MaxValue)), ref format, 0, 0, 0));
            try { Mm(waveOutPause(handle)); }
            catch { Dispose(); throw; }
        }
        public void Start() => Mm(waveOutRestart(handle));
        public void Write(byte[] data)
        {
            if (data.Length == 0) return;
            Reap();
            if (headers.Count >= 48) throw new InvalidOperationException("Audio output queue stopped draining.");
            nint header = Marshal.AllocHGlobal(checked((int)HeaderSize + data.Length));
            bool prepared = false;
            try
            {
                nint payload = header + (int)HeaderSize;
                Marshal.Copy(data, 0, payload, data.Length);
                Marshal.StructureToPtr(new WaveHeader { Data = payload, Length = (uint)data.Length }, header, false);
                Mm(waveOutPrepareHeader(handle, header, HeaderSize)); prepared = true;
                Mm(waveOutWrite(handle, header, HeaderSize));
                headers.Add(header);
            }
            catch
            {
                if (!prepared || waveOutUnprepareHeader(handle, header, HeaderSize) == 0) Marshal.FreeHGlobal(header);
                else headers.Add(header); // reset before freeing if the driver still owns the header
                throw;
            }
        }
        public void Reap()
        {
            for (int i = headers.Count - 1; i >= 0; i--)
            {
                nint p = headers[i];
                if ((Marshal.ReadInt32(p, FlagOffset) & 1) != 0 && waveOutUnprepareHeader(handle, p, HeaderSize) == 0)
                { Marshal.FreeHGlobal(p); headers.RemoveAt(i); }
            }
        }
        public void Drain(CancellationToken token)
        {
            var timeout = Stopwatch.StartNew();
            while (headers.Count != 0 && timeout.ElapsedMilliseconds < 500)
            {
                token.ThrowIfCancellationRequested(); Reap();
                if (headers.Count > 0) token.WaitHandle.WaitOne(10);
            }
        }
        public void Dispose()
        {
            if (handle == 0) return;
            waveOutReset(handle); // immediately stop queued sound and return all prepared buffers
            foreach (nint p in headers)
                if (waveOutUnprepareHeader(handle, p, HeaderSize) == 0) Marshal.FreeHGlobal(p);
            headers.Clear();
            waveOutClose(handle);
            handle = 0;
        }
        static void Mm(uint result) { if (result != 0) throw new InvalidOperationException($"Audio output failed (WinMM {result})."); }
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct WaveFormat { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort Align, Bits, Extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct WaveHeader { public nint Data; public uint Length, Recorded; public nuint User; public uint Flags, Loops; public nint Next; public nuint Reserved; }
        [DllImport("winmm.dll")] static extern uint waveOutOpen(out nint handle, nuint device, ref WaveFormat format, nint callback, nint instance, uint flags);
        [DllImport("winmm.dll")] static extern uint waveOutPrepareHeader(nint handle, nint header, uint size);
        [DllImport("winmm.dll")] static extern uint waveOutUnprepareHeader(nint handle, nint header, uint size);
        [DllImport("winmm.dll")] static extern uint waveOutWrite(nint handle, nint header, uint size);
        [DllImport("winmm.dll")] static extern uint waveOutReset(nint handle);
        [DllImport("winmm.dll")] static extern uint waveOutClose(nint handle);
        [DllImport("winmm.dll")] static extern uint waveOutPause(nint handle);
        [DllImport("winmm.dll")] static extern uint waveOutRestart(nint handle);
    }

    // ABI slots follow IMFAttributes, IMFSourceReader, IMFSample and IMFMediaBuffer in the Windows SDK.
    static T Method<T>(nint self, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(self), slot * IntPtr.Size));
    static void Check(int hr) { if (hr < 0) throw new COMException($"Media Foundation HRESULT 0x{hr:X8}.", hr); }
    static void Release(nint ptr) { if (ptr != 0) Marshal.Release(ptr); }
    [StructLayout(LayoutKind.Explicit, Size=24)] struct Variant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public long Value; }
    delegate int SetU32(nint s, in Guid k, uint v); delegate int SetU64(nint s, in Guid k, ulong v);
    delegate int GetU32(nint s, in Guid k, out uint v); delegate int GetU64(nint s, in Guid k, out ulong v);
    delegate int SetGuid(nint s, in Guid k, in Guid v); delegate int GetGuid(nint s, in Guid k, out Guid v);
    delegate int Select(nint s, uint stream, int on); delegate int GetNative(nint s, uint stream, uint index, out nint type);
    delegate int SetType(nint s, uint stream, nint reserved, nint type); delegate int GetTypeFn(nint s, uint stream, out nint type);
    delegate int Read(nint s, uint stream, uint control, out uint actual, out uint flags, out long timestamp, out nint sample);
    delegate int Presentation(nint s, uint stream, in Guid k, ref Variant value);
    delegate int SampleDuration(nint s, out long value); delegate int BufferFn(nint s, out nint buffer);
    delegate int Lock2D(nint s, out nint top, out int pitch); delegate int Lock(nint s, out nint data, out uint max, out uint current);
    delegate int Unlock(nint s);
    [DllImport("ole32.dll")] static extern int CoInitializeEx(nint reserved, uint flags);
    [DllImport("ole32.dll")] static extern void CoUninitialize();
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);
    [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] static extern int MFShutdown();
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out nint attrs, uint capacity);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out nint type);
    [DllImport("mfreadwrite.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern int MFCreateSourceReaderFromURL(string path, nint attrs, out nint reader);
}


