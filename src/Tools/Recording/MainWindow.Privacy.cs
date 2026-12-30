using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DynamicIsland;

public partial class MainWindow
{
    bool PrivateMessages => Settings.Privacy && _obs.Capturing && Settings.HideMessages;
    bool PrivateMusic => Settings.Privacy && _obs.Capturing && Settings.HideMusic;
    bool PrivateFiles => Settings.Privacy && _obs.Capturing && Settings.HideFiles;
    (bool Music, bool Files, bool Messages)? _lastPrivacy;

    void Privacy_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        switch (key)
        {
            case "Privacy": Settings.Privacy = !Settings.Privacy; break;
            case "HideFiles": Settings.HideFiles = !Settings.HideFiles; break;
            case "HideMusic": Settings.HideMusic = !Settings.HideMusic; break;
            case "HideMessages": Settings.HideMessages = !Settings.HideMessages; break;
        }
        SyncPrivacyControls(true);
        SyncPrivacy();
        UpdateView();
    }

    void SyncPrivacyControls(bool animate)
    {
        void Set(Toggle toggle, bool on, View view, bool rule = true)
        {
            toggle.Set(on, animate && _view == view);
            if (!rule || toggle.Parent is not Grid { Parent: Button row }) return;
            row.IsEnabled = Settings.Privacy;
            row.Opacity = Settings.Privacy ? 1 : .45;
        }
        // The live controls belong to the window. Only the settings template owns a local namescope.
        Set(RecordBigPrivacySwitch, Settings.Privacy, View.RecordBig, false);
        Set(RecordBigHideFilesSwitch, Settings.HideFiles, View.RecordBig);
        Set(RecordBigHideMessagesSwitch, Settings.HideMessages, View.RecordBig);
        Set(RecordBigHideMusicSwitch, Settings.HideMusic, View.RecordBig);
        if (!_views.TryGetValue(View.RecordSet, out var page)) return;
        Set((Toggle)page.FindName("RecordSetPrivacySwitch"), Settings.Privacy, View.RecordSet, false);
        Set((Toggle)page.FindName("RecordSetHideFilesSwitch"), Settings.HideFiles, View.RecordSet);
        Set((Toggle)page.FindName("RecordSetHideMessagesSwitch"), Settings.HideMessages, View.RecordSet);
        Set((Toggle)page.FindName("RecordSetHideMusicSwitch"), Settings.HideMusic, View.RecordSet);
    }

    static LiveTask RedactTask(LiveTask task) => task with
    {
        Name = task.IsDownload ? IslandLocale.T("system.down","Загрузка") : IslandLocale.T("system.operation","Операция"),
        Subtitle = task.Waiting ? IslandLocale.T("system.waiting","Ожидание") : IslandLocale.T("system.running","Выполняется")
    };

    string RedactedText() => PrivateFiles && _noticeCategory is "Downloads" or "Recording"
        ? IslandLocale.T("system.hiddenFile","Имя файла скрыто") : _noticeBody;

    static bool SongPage(View view) => view is View.Karaoke or View.Lyrics or View.LyricsSources
        or View.LyricsManual or View.LyricsDiagnostics;

    void SyncPrivacy()
    {
        var now = (PrivateMusic, PrivateFiles, PrivateMessages);
        if (_lastPrivacy == now) return;
        _lastPrivacy = now;
        if (PrivateMusic || PrivateFiles || PrivateMessages)
        {
            _noticeEnd = 0;
            _remoteNotice = "";
            _remoteAction = null;
            bool Hidden(PendingNotification item) =>
                item.Category is "Messages" && PrivateMessages || item.Category is "Tracks" && PrivateMusic;
            _notifications.RemoveAll(Hidden);
            if (_activeNotification is { } current && Hidden(current))
            {
                CollapseView(_views[current.View]);
                _transientView = null;
                _transientTimeout.Cancel();
                ClearActiveNotification();
            }
        }
        NoticeText.Text = RedactedText();
        MessageView.OpacityMask = PrivateMessages ? Brushes.Transparent : null;
        ToastView.OpacityMask = PrivateMusic ? Brushes.Transparent : null;
        LyricBox.Visibility = PlayerTrackHeader.Visibility = PrivateMusic ? Visibility.Hidden : Visibility.Visible;
        PrivateCaption.SetVisible(PrivateMusic);
        PrivatePlayerCaption.SetVisible(PrivateMusic);
        PrivateArt.SetVisible(PrivateMusic);
        Art.OpacityMask = PlayerLyricBox.OpacityMask = PrivateMusic ? Brushes.Transparent : null;
        PlayerLyricBox.IsHitTestVisible = !PrivateMusic;
        if (PrivateMusic)
        {
            ClosePointerLyric();
            PlayerTrackHeader.ToolTip = IslandLocale.T("system.playbackSource","Источник воспроизведения");
        }
        foreach (var (key, page) in _views)
            if (SongPage(key)) page.OpacityMask = PrivateMusic ? Brushes.Transparent : null;
        if (LoadedPage(View.Shelf)) SyncShelfPrivacy();
        if (PrivateMusic && SongPage(_view)) SelectPanel(Panel.Player);
        ShowActivities(_activities);
        if (_screens.Count > 0) RefreshScreens();
    }

    void SyncShelfPrivacy()
    {
        ShelfHint.Visibility = ShelfTiles.Visibility = PrivateFiles ? Visibility.Hidden : Visibility.Visible;
        ((TextBlock)ShelfView.FindName("PrivateShelfCaption")).SetVisible(PrivateFiles);
        ShelfClear.IsEnabled = !PrivateFiles;
    }
}
