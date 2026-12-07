using System.Windows;

namespace DynamicIsland;

public partial class MainWindow
{
    // The island normally does not activate; use the existing hook only while
    // the user is interacting with it. Key pairs/repeats are owned by the hook.
    bool CanNavigateBack() => !_pickingArea && (_hovered || IsActive) && _panel != Panel.None;

    void QueueNavigateBack() => Dispatcher.BeginInvoke(() =>
    {
        if (!CanNavigateBack()) return;
        var e = new RoutedEventArgs();
        if (_lyricsEditorOpen) { ReturnToLyricsSources(); return; }
        if (_panel == Panel.Weather && WeatherSubpageOpen) { CloseWeatherSubpages(); return; }
        if (_panel is Panel.LyricsManual or Panel.LyricsDiagnostics) { ReturnToLyricsSources(); return; }
        if (_textEntryOpen) { SetTextEntry(false); SyncAlarmKeyboard(); return; }
        if (_panel == Panel.ClockAlarm && _clockAlarmEditing) { ClockAlarmBack_Click(this, e); return; }
        if (_panel == Panel.ClockSettings) { ClockSettingsBack_Click(this, e); return; }
        if (_panel == Panel.Discord) { DiscordBack_Click(this, e); return; }
        if (_panel == Panel.DiscordPlugin) { DiscordPluginBack_Click(this, e); return; }
        if (_panel == Panel.BrowserMusic) { BrowserMusicBack_Click(this, e); return; }
        if (_panel == Panel.Look && _openLookTiles is { } tiles) { ToggleLookTiles(tiles); return; }
        if (_panel == Panel.Qr && _qrResultOpen) { SetQrResult(false); return; }
        ShowPanel(_panel switch
        {
            Panel.Menu => Panel.Player,
            Panel.Player => Panel.None,
            Panel.Update or Panel.LyricsSettings or Panel.Sources or Panel.MiniSettings => Panel.Settings,
            Panel.Integrations => Panel.LyricsSettings,
            Panel.BrowserMusicGuide => Panel.BrowserMusic,
            Panel.DiscordVoice or Panel.DiscordMessages => Panel.Discord,
            Panel.Lyrics or Panel.LyricsSources or Panel.Voice => Panel.Player,
            _ => Panel.Menu,
        });
    });
}
