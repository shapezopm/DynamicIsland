using System.Runtime.InteropServices;

namespace DynamicIsland;

sealed partial class AudioService
{
    // Keep the original COM sessions, even when Windows has switched the default endpoint.
    sealed class FadeSession(object session, float initial)
    {
        internal readonly object Session = session;
        internal readonly float Original = initial;
        internal float Last = initial, From = initial, Target = initial;

        internal bool Apply(float fraction)
        {
            var volume = (ISimpleAudioVolume)Session;
            try
            {
                // A manual mixer change wins over our fade, including when leaving the call.
                if (volume.GetMasterVolume(out float now) != 0 || Math.Abs(now - Last) > .001f) return false;
                float value = From + (Target - From) * fraction;
                Guid context = Guid.Empty;
                if (volume.SetMasterVolume(value, ref context) != 0) return false;
                Last = value;
                return true;
            }
            catch (COMException) { return false; }
        }
    }

    readonly Dictionary<string, FadeSession> _fades = [];
    readonly HashSet<string> _manual = [];
    int _fadeVersion;
    internal static float DuckLevel(float original, int step) => original * (1 - Math.Clamp(step, 0, 3) * .25f);

    internal async Task FadeSourceAsync(string source, int step)
    {
        int version = ++_fadeVersion;
        if (source.Length == 0) _manual.Clear();
        foreach (var fade in _fades.Values)
        {
            fade.From = fade.Last;
            fade.Target = fade.Original;
        }
        if (source.Length != 0 && step > 0)
        {
            var retained = new HashSet<object>(ReferenceEqualityComparer.Instance);
            try
            {
                foreach (var session in Sessions(retained))
                {
                    if (session is not IAudioSessionControl2 control || session is not ISimpleAudioVolume volume ||
                        control.GetState(out int state) != 0 || state == SessionExpired ||
                        control.GetProcessId(out uint pid) < 0 || pid == 0 || !SourceApp.OwnsProcess(source, pid) ||
                        control.GetSessionInstanceIdentifier(out IntPtr ptr) != 0 || ptr == IntPtr.Zero) continue;
                    string? id;
                    try { id = Marshal.PtrToStringUni(ptr); }
                    finally { Marshal.FreeCoTaskMem(ptr); }
                    if (string.IsNullOrEmpty(id) || _manual.Contains(id)) continue;
                    if (!_fades.TryGetValue(id, out var fade))
                    {
                        if (volume.GetMasterVolume(out float level) != 0 || level <= 0) continue;
                        _fades[id] = fade = new(session, level);
                        retained.Add(session);
                    }
                    fade.Target = DuckLevel(fade.Original, step);
                }
            }
            catch (Exception ex) { App.Log(ex); }
        }
        if (_fades.Count == 0) return;
        const int frames = 18;
        for (int i = 1; i <= frames; i++)
        {
            await Task.Delay(18);
            if (version != _fadeVersion) return;
            float t = i / (float)frames;
            foreach (var (id, fade) in _fades.ToArray())
            {
                bool applied = fade.Apply(t * t * (3 - 2 * t));
                if (applied && (i < frames || fade.Target != fade.Original)) continue;
                if (!applied && source.Length != 0) _manual.Add(id);
                Marshal.ReleaseComObject(fade.Session);
                _fades.Remove(id);
            }
            if (_fades.Count == 0) break;
        }
    }

    void RestoreSessions()
    {
        _fadeVersion++;
        foreach (var fade in _fades.Values)
        {
            fade.Target = fade.Original;
            fade.Apply(1);
            Marshal.ReleaseComObject(fade.Session);
        }
        _fades.Clear();
    }
}
