namespace DynamicIsland;

// Press/release devices get one cue per press; auto-repeating devices (including
// firmware omitting a release) may refresh the HUD, but never at raw packet rate.
// No timer or synthetic input: every cue requires a real increment report.
sealed class BrightnessReportGate
{
    internal const int MinimumRepeatMs = 80;
    readonly Dictionary<nint, (byte ReportId, long CueAt)> _active = [];

    internal bool Accept(nint device, byte reportId, bool increment, long now)
    {
        if (_active.TryGetValue(device, out var last) && last.ReportId == reportId)
        {
            if (!increment) { _active.Remove(device); return false; }
            if (now - last.CueAt < MinimumRepeatMs) return false;
        }
        if (!increment) return false;
        _active[device] = (reportId, now);
        return true;
    }

    internal void Forget(nint device) => _active.Remove(device);
    internal void Clear() => _active.Clear();
}
