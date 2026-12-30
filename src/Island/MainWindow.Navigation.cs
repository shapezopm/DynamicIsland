using System.Windows;

namespace DynamicIsland;

public partial class MainWindow
{
    // The island normally does not activate; use the existing hook only while
    // the user is interacting with it. Key pairs/repeats are owned by the hook.
    bool CanNavigateBack() => !_draggingOut && !_pickingArea && (_hovered || IsActive) && _panel != Panel.None;

    void QueueNavigateBack() => Dispatcher.BeginInvoke(() =>
    {
        if (_cancelMapMove!=null) { _cancelMapMove(); return; }
        if (!CanNavigateBack()) return;
        if(_panel==Panel.Season)return;
        if(_panel==Panel.Welcome){BackOrSkipWelcome();return;}
        var e = new RoutedEventArgs();
        if (_panel == Panel.Mixer && MixerPage.BackFromSources()) return;
        if (_panel == Panel.Flex && _layoutIndex >= 0) { ScreenPickerBack_Click(this,e); return; }
        if (_lyricsEditorOpen) { ReturnToLyricsSources(); return; }
        if (_panel == Panel.Weather && WeatherSubpageOpen) { CloseWeatherSubpages(); return; }
        if (_panel is Panel.LyricsManual or Panel.LyricsDiagnostics) { ReturnToLyricsSources(); return; }
        if (_textEntryOpen) { SetTextEntry(false); SyncAlarmKeyboard(); return; }
        if (_panel == Panel.ClockAlarm && _clockAlarmEditing) { ClockAlarmBack_Click(this, e); return; }
        if (_panel == Panel.ClockSettings) { ClockSettingsBack_Click(this, e); return; }
        if (_panel == Panel.Discord) { DiscordBack_Click(this, e); return; }
        if (_panel == Panel.DiscordPlugin) { DiscordPluginBack_Click(this, e); return; }
        if (_panel == Panel.BrowserMusic) { BrowserMusicBack_Click(this, e); return; }
        if (_panel == Panel.Holiday && _holidayOpen is { } options) { ToggleHolidayTiles(options); return; }
        if (_panel == Panel.Look && _openLookTiles is { } tiles) { ToggleLookTiles(tiles); return; }
        if (_panel == Panel.Qr && _qrResultOpen) { SetQrResult(false); return; }
        ShowPanel(_panel switch
        {
            Panel.Menu => Panel.Player,
            Panel.Holiday or Panel.IconPacks => Panel.Look,
            Panel.Player or Panel.ClockFace => Panel.None,
            Panel.Activities => Panel.Menu,
            Panel.Actions or Panel.Update or Panel.LyricsSettings or Panel.Sources or Panel.MiniSettings or Panel.LanguageSettings or Panel.Flex => Panel.Settings,
            Panel.Smart or Panel.Integrations => Panel.Actions,
            Panel.BrowserMusicGuide => Panel.BrowserMusic,
            Panel.DiscordVoice or Panel.DiscordMessages => Panel.Discord,
            Panel.Karaoke or Panel.Lyrics or Panel.LyricsSources or Panel.Voice => Panel.Player,
            _ => Panel.Menu,
        });
    });
}
