using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

// Системные переключатели и яркость: ночной свет, режим «в самолёте», яркость основного экрана.
public partial class MainWindow
{
    // Переключатель показываем, только если новое состояние держится дольше этого времени
    // (ночной свет по расписанию и быстрые переключения не должны спамить уведомлениями).
    static readonly TimeSpan SystemSettleTime = TimeSpan.FromSeconds(0.5);
    static readonly TimeSpan BrightnessRetryDelay = TimeSpan.FromSeconds(5);

    struct SystemSlot
    {
        public bool? Shown;
        public bool? Candidate;
        public DateTime Since;
    }

    SystemSlot _nightLightSlot, _airplaneSlot;
    readonly Spring _brightnessOvershoot = new(0, 420, 18);
    readonly DelayedAction _brightnessOvershootTimeout;
    readonly BrightnessCueGate _brightnessCues = new();
    BrightnessKeyInput? _brightnessKeyInput;
    BrightnessLimitEvents? _brightnessLimitEvents;
    bool _brightnessMonitoringClosed;
    int? _brightness;
    bool _readingBrightness;
    // Both consumers use the same serialized WMI reader. At most one poll and
    // one shell batch can be outstanding, even when a laptop key is held.
    readonly SemaphoreSlim _brightnessReaderLock = new(1, 1);
    internal Func<int?> BrightnessReader { private get; set; } = Native.GetBrightness;
    long _brightnessShellRevision;
    bool _processingBrightnessShell;
    (int? Before, bool AlreadyPushed)? _pendingBrightnessShell;
    (BrightnessCueSource Source, int Level, long At)? _fallbackDuringShell;
    TimeSpan _nextBrightnessRead;
    string _systemDiag = "";

    // Возвращает true только для подтверждённого изменения; самое первое значение запоминается молча.
    bool ConfirmedChange(ref SystemSlot slot, bool value)
    {
        if (!slot.Shown.HasValue)
        {
            slot.Shown = value;
            return false;
        }
        bool shown = slot.Shown.Value;
        if (value == shown)
        {
            slot.Candidate = null;
            return false;
        }
        if (slot.Candidate != value)
        {
            slot.Candidate = value;
            slot.Since = DateTime.UtcNow;
            return false;
        }
        if (DateTime.UtcNow - slot.Since < SystemSettleTime) return false;
        slot.Shown = value;
        slot.Candidate = null;
        return true;
    }

    // Переключатели опрашиваются раз в ~0.5 с: состояние меняется редко.
    void PollSystemState()
    {
        bool? nightLight = Native.IsNightLightOn();
        bool? airplane = Native.IsAirplaneModeOn();

        string diag = $"nightlight={nightLight} airplane={airplane}";
        if (diag != _systemDiag)
        {
            _systemDiag = diag;
            App.Log("system: " + diag);
        }

        if (nightLight is bool night && ConfirmedChange(ref _nightLightSlot, night))
            ShowSystemToggle(Glyph.Moon, IslandLocale.T("system.nightLight","Ночной свет"), night);

        if (airplane is bool plane && ConfirmedChange(ref _airplaneSlot, plane))
            ShowSystemToggle(Glyph.Offline, IslandLocale.T("system.airplane","Режим «в самолёте»"), plane);
    }

    // A slow WMI reply must not block animation or accumulate pending reads.
    async Task PollBrightness()
    {
        if (_brightnessMonitoringClosed || _processingBrightnessShell || _readingBrightness || _clock.Elapsed < _nextBrightnessRead) return;
        long revision = _brightnessShellRevision;
        _readingBrightness = true;
        int? reading;
        try { reading = await ReadPanelBrightness(); }
        finally { _readingBrightness = false; }
        if (_brightnessMonitoringClosed || revision != _brightnessShellRevision) return;
        if (reading is not int level || level is < 0 or > 100)
        {
            _nextBrightnessRead = _clock.Elapsed + BrightnessRetryDelay;
            return;
        }
        AcceptPanelBrightness(level);
    }

    async Task<int?> ReadPanelBrightness()
    {
        await _brightnessReaderLock.WaitAsync();
        try { return _brightnessMonitoringClosed ? null : await Task.Run(BrightnessReader); }
        finally { _brightnessReaderLock.Release(); }
    }

    void AcceptPanelBrightness(int level)
    {
        bool firstReading = _brightness is null;
        ApplyBrightnessReading(level);
        if (firstReading && !AppProfile.Comparison && HwndSource.FromHwnd(_hwnd) is { } source)
        {
            _brightnessKeyInput = BrightnessKeyInput.TryAttach(source, OnBrightnessIncreaseInput);
            _brightnessLimitEvents = new BrightnessLimitEvents(Dispatcher, OnBrightnessLimitNotification);
        }
    }

    void ApplyBrightnessReading(int level)
    {
        level = Math.Clamp(level, 0, 100);
        int? previous = _brightness;
        if (level == previous) return;
        bool first = previous is null;
        _brightness = level;

        BrightText.Text = level.ToString(); // Compact HUD matches volume; artwork keeps the percent sign.
        BrightFill.BeginAnimation(WidthProperty, new DoubleAnimation(VolumeTrackWidth * level / 100.0, Ms(first ? 0 : 140))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        if (first) return;
        ShowBrightnessFeedback(level);

        if (level == 100)
        {
            if (_brightnessCues.Accept(BrightnessCueSource.Reading, previous, level, Environment.TickCount64))
                PushBrightnessBar();
        }
        else
        {
            _brightnessOvershootTimeout.Cancel();
            ReleaseBrightnessOvershoot();
        }
    }

    void OnBrightnessShellInput()
    {
        if (_brightnessMonitoringClosed) return;
        ++_brightnessShellRevision;
        _fallbackDuringShell = null;
        _pendingBrightnessShell = (_brightness, _brightnessCues.BeginShell(Environment.TickCount64));
        // Keep an already-visible bar open immediately, even with a slow driver.
        if (_transientView == View.Brightness) ShowTransient(View.Brightness, VolumeHudSeconds);
        if (!_processingBrightnessShell) _ = ProcessBrightnessShell();
    }

    async Task ProcessBrightnessShell()
    {
        _processingBrightnessShell = true;
        try
        {
            while (!_brightnessMonitoringClosed && _pendingBrightnessShell is { } request)
            {
                _pendingBrightnessShell = null;
                long requestRevision = _brightnessShellRevision;
                // The notification describes an action, not an increase. Give the panel
                // time to report a decrease from 100 before deciding to stretch right.
                await Task.Delay(45);
                if (_brightnessMonitoringClosed) return;
                long sampleRevision = _brightnessShellRevision;
                int? sample = await ReadPanelBrightness();
                if (_brightnessMonitoringClosed) return;
                if (sample is null or < 0 or > 100) { UseFallbackAfterShellMiss(requestRevision); continue; }
                if (sample == 100 && request.Before == 100)
                {
                    await Task.Delay(65);
                    if (_brightnessMonitoringClosed) return;
                    sampleRevision = _brightnessShellRevision;
                    sample = await ReadPanelBrightness();
                    if (_brightnessMonitoringClosed) return;
                    if (sample is null or < 0 or > 100) { UseFallbackAfterShellMiss(requestRevision); continue; }
                }
                // Do not commit an answer captured during a newer shell input.
                // That input is already waiting and will obtain its own sample.
                if (sampleRevision != _brightnessShellRevision) continue;
                bool notify = _brightness == sample || _brightness is null;
                AcceptPanelBrightness(sample.Value);
                if (notify)
                {
                    ShowBrightnessFeedback(sample.Value);
                    if (sample == 100 && request.Before == 100 && !request.AlreadyPushed)
                        PushBrightnessBar();
                }
                if (requestRevision == _brightnessShellRevision) _fallbackDuringShell = null;
                _brightnessCues.FinishShell(Environment.TickCount64);
            }
        }
        catch (Exception ex) { App.Log(ex); }
        finally { _processingBrightnessShell = false; }
    }

    void UseFallbackAfterShellMiss(long revision)
    {
        if (revision != _brightnessShellRevision || _fallbackDuringShell is not { } evidence) return;
        _fallbackDuringShell = null;
        long now = Environment.TickCount64;
        if (now - evidence.At > 300 || !_brightnessCues.AcceptAfterShellMiss(evidence.Source, _brightness, evidence.Level, now)) return;
        ShowBrightnessFeedback(evidence.Level);
        PushBrightnessBar();
    }

    void OnBrightnessIncreaseInput() => ShowBrightnessLimitCue(BrightnessCueSource.Hid, 100);

    // Some drivers notify at the cap without exposing a consumer HID key. A WMI
    // notification reports a level, never the originating key or direction.
    void OnBrightnessLimitNotification(int level) => ShowBrightnessLimitCue(BrightnessCueSource.Notification, level);

    void ShowBrightnessLimitCue(BrightnessCueSource source, int level)
    {
        if (_brightnessMonitoringClosed) return;
        long now = Environment.TickCount64;
        if (_processingBrightnessShell)
        {
            if (level == 100) _fallbackDuringShell = (source, level, now);
            return;
        }
        if (!_brightnessCues.Accept(source, _brightness, level, now)) return;
        ShowBrightnessFeedback(level);
        PushBrightnessBar();
    }

    void ShowBrightnessFeedback(int level)
    {
        ShowTransient(View.Brightness, VolumeHudSeconds);
        ShowPlayerControlFeedback(Glyph.Sun, level + "%");
    }

    void StopBrightnessMonitoring()
    {
        _brightnessMonitoringClosed = true;
        _pendingBrightnessShell = null;
        _brightnessLimitEvents?.Dispose();
        _brightnessKeyInput?.Dispose();
    }

    void PushBrightnessBar()
    {
        _brightnessOvershoot.Target = VolumeOvershoot;
        _brightnessOvershootTimeout.Start(OvershootHold);
        StartShapeLoop();
    }

    void ReleaseBrightnessOvershoot()
    {
        if (_brightnessOvershoot.Target == 0) return;
        _brightnessOvershoot.Target = 0;
        StartShapeLoop();
    }

    void StretchBrightnessBar()
    {
        double push = Math.Max(_brightnessOvershoot.Value, -VolumeOvershoot);
        BrightStretch.ScaleX = 1 + push / VolumeTrackWidth;
        BrightStretch.ScaleY = 1 - push / VolumeOvershoot * VolumeOvershootSquash;
    }

    void ShowSystemToggle(Glyph icon, string title, bool on)
    {
        SysIcon.Kind = icon;
        SysIcon.Fill = SysState.Foreground = on ? _indigo : _dim;
        SysTitle.Text = title;
        SysState.Text = on ? IslandLocale.T("shell.on","Вкл.") : IslandLocale.T("shell.off","Выкл.");
        ShowTransient(View.SystemToggle, FocusSeconds);

        IEasingFunction ease = on ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } : new CubicEase { EasingMode = EasingMode.EaseOut };
        var swing = new DoubleAnimation(on ? -80 : 0, on ? 0 : 24, Ms(on ? 620 : 420)) { BeginTime = FadeInDelay, EasingFunction = ease };
        var grow = new DoubleAnimation(on ? 0.4 : 1, on ? 1 : 0.84, Ms(on ? 520 : 420)) { BeginTime = FadeInDelay, EasingFunction = ease };
        SysTurn.BeginAnimation(RotateTransform.AngleProperty, swing);
        SysSize.AnimateScale(grow);
    }
}
