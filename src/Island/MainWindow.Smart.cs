using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DynamicIsland;

public partial class MainWindow
{
    readonly Dictionary<string, (TimeSpan Until, int Step)> _pauses = [];
    readonly DispatcherTimer _pauseExpiry = new();
    readonly Dictionary<string, TimeSpan> _recentDownloads = new(StringComparer.OrdinalIgnoreCase);
    (string Source, int Step) _ducking = ("", 0);
    int _duckVersion;
    bool _smartClosed, _batteryWarned;
    Action? _readyShelf;
    string _noticeBody = "";
    string? _noticeCategory;

    void StartSmartFeatures()
    {
        _pauseExpiry.Tick += ExpirePauses;
        SyncPrivacyControls(false);
        SyncPrivacy();
        SyncDucking();
    }

    void StopSmartFeatures()
    {
        _smartClosed = true;
        _duckVersion++;
        _pauseExpiry.Stop();
    }

    void SyncSmart(bool animate)
    {
        if (!_views.TryGetValue(View.Smart, out var page)) return;
        var ready = (Toggle)page.FindName("ReadyShelfSwitch");
        bool enabled = Settings.ShelfEnabled && Settings.Alerts && !Settings.GameMode;
        ready.Set(Settings.ShelfNotices, animate);
        if (ready.Parent is Grid { Parent: Button row })
        {
            row.IsEnabled = enabled;
            row.Opacity = enabled ? 1 : .55;
            ToolTipService.SetShowOnDisabled(row, true);
            row.ToolTip = enabled ? IslandLocale.T("system.showAfter","Показать папку и полку после завершения загрузки") :
                IslandLocale.T("system.needShelf","Включите полку и уведомления, отключите игровой режим");
        }
        ((Toggle)page.FindName("OutputNoticeSwitch")).Set(Settings.OutputNotice, animate);
        ((Segments)page.FindName("LowPowerSegments")).Set(Settings.LowPower, animate);
        foreach (string key in new[] { "Messages", "Tracks", "Downloads", "Devices" })
            ((Segments)page.FindName(key + "Segments")).Set(_pauses.GetValueOrDefault(key).Step, animate);
    }

    void SmartOption_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        if (key == "Ducking")
        {
            var options = (Segments)Page(View.DiscordVoice).FindName("DuckingSegments");
            Settings.Ducking = options.PickUnderPointer();
            options.Set(Settings.Ducking, true);
            SyncDucking();
            return;
        }
        int Pick() => ((Segments)Page(View.Smart).FindName(key + "Segments")).PickUnderPointer();
        switch (key)
        {
            case "ReadyShelf":
                Settings.ReadyShelf = !Settings.ReadyShelf;
                RefreshSmartShelf();
                break;
            case "OutputNotice":
                Settings.OutputNotice = !Settings.OutputNotice;
                break;
            case "LowPower":
                Settings.LowPower = Pick();
                _batteryWarned = false;
                break;
            default:
                int step = Pick();
                if (step == 0) _pauses.Remove(key);
                else
                {
                    _pauses[key] = (_clock.Elapsed + TimeSpan.FromMinutes(step switch { 1 => 15, 2 => 30, _ => 60 }), step);
                    _notifications.RemoveAll(n => n.Category == key);
                }
                SchedulePauseExpiry();
                break;
        }
        SyncSmart(true);
    }

    bool PausedNotice(string category) =>
        (_pauses.TryGetValue(category, out var value) && value.Until > _clock.Elapsed) ||
        (category == "Messages" && PrivateMessages) || (category == "Tracks" && PrivateMusic);

    void SchedulePauseExpiry()
    {
        _pauseExpiry.Stop();
        if (_pauses.Count == 0) return;
        var left = _pauses.Values.Min(p => p.Until) - _clock.Elapsed;
        _pauseExpiry.Interval = left.TotalMilliseconds > 1 ? left : TimeSpan.FromMilliseconds(1);
        _pauseExpiry.Start();
    }

    void ExpirePauses(object? sender, EventArgs e)
    {
        foreach (var (key, value) in _pauses.ToArray())
            if (value.Until <= _clock.Elapsed) _pauses.Remove(key);
        SchedulePauseExpiry();
        SyncSmart(_view == View.Smart);
    }

    async void SyncDucking(bool deviceChanged = false)
    {
        if (_smartClosed) return;
        string source = Settings.Ducking > 0 && _discord.InCall && _media.HasTrack ? _media.Source : "";
        if (source.Contains("discord", StringComparison.OrdinalIgnoreCase)) source = "";
        int step = source.Length == 0 ? 0 : Settings.Ducking;
        if ((!deviceChanged || step == 0) && _ducking == (source, step)) return;
        _ducking = (source, step);
        int version = ++_duckVersion;
        await _audio.FadeSourceAsync(source, step);
        if (step == 0) return;
        // The media session can become visible just before its audio channel opens.
        await Task.Delay(750);
        if (_duckVersion == version) await _audio.FadeSourceAsync(source, step);
    }

    static void ChooseAudioDevice()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { App.Log(ex); }
    }

    internal static bool LowBatteryDue(int percent, bool plugged, int step, ref bool warned)
    {
        int threshold = step * 10;
        if (plugged || step == 0 || percent >= threshold + 3) warned = false;
        if (plugged || step == 0 || percent > threshold || warned) return false;
        return warned = true;
    }

    void CheckLowBattery(int percent, bool plugged)
    {
        if (Settings.GameMode || !Settings.Alerts ||
            !LowBatteryDue(percent, plugged, Settings.LowPower, ref _batteryWarned)) return;
        bool saving = Settings.Economy;
        bool Relevant() => Settings.LowPower > 0 && !Settings.GameMode && Settings.Economy == saving &&
            Native.TryGetBattery(out int level, out bool ac) && !ac && level <= 10 * Settings.LowPower;
        Notify(Glyph.Battery, _orange, IslandLocale.F("system.battery","Заряд · {0}%",percent), saving ? IslandLocale.T("system.saving","Экономия включена") : IslandLocale.T("system.saveBattery","Экономить заряд?"), 8,
            open: () =>
            {
                if (!Relevant()) return;
                Settings.Mode = saving ? IslandMode.Normal : IslandMode.Economy;
                ApplyWorkMode();
            }, actionLabel: saving ? IslandLocale.T("system.disable","Отключить") : IslandLocale.T("system.enable","Включить"), isRelevant: Relevant, key: "battery-low");
    }

    void RefreshSmartShelf()
    {
        SyncActivities();
        if (!Settings.ShelfNotices) _notifications.RemoveAll(n => n.Category == "Downloads");
        _browserLikes?.RefreshDownloadPermissions();
    }

    void QueueDownload(string path)
    {
        if (_smartClosed || !Settings.ShelfNotices || !ObsService.IsLocalRecordingPath(path)) return;
        Dispatcher.InvokeAsync(() => DownloadReady(path));
    }

    void DownloadReady(string path)
    {
        if (_smartClosed || !Settings.ShelfNotices ||
            PausedNotice("Downloads") || !File.Exists(path)) return;
        path = Path.GetFullPath(path);
        foreach (var entry in _recentDownloads.ToArray())
            if (entry.Value < _clock.Elapsed) _recentDownloads.Remove(entry.Key);
        if (!_recentDownloads.TryAdd(path, _clock.Elapsed + TimeSpan.FromSeconds(6))) return;
        bool Relevant() => Settings.ShelfNotices && File.Exists(path);
        Notify(Glyph.Check, _green, IslandLocale.T("welcome.done","Готово"), Path.GetFileName(path), 7,
            open: () => { if (Relevant()) ShowInFolder(path); },
            shelf: () =>
            {
                if (!Relevant()) { EndTransient(); return; }
                _shelf.Add([path]);
                SelectPanel(Panel.Shelf);
                UpdateView();
                double left = 0;
                foreach (var item in _shelf.Items)
                {
                    if (StringComparer.OrdinalIgnoreCase.Equals(item.Path, path)) break;
                    left += ShelfTile.WidthFor(item) + TileGap;
                }
                _shelfScroll.Target = Math.Min(left, ShelfOverflow);
                StartShapeLoop();
            }, key: "ready:" + path, category: "Downloads", isRelevant: Relevant);
    }

    void ReadyShelf_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_view != View.Notice || _readyShelf is not { } add || _notificationLeaving) return;
        _readyShelf = null;
        add();
    }
}
