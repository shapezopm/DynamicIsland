using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland;

// «Эффекты текста» на вкладке «Текст песен»: раскрывающийся список стилей.
public partial class MainWindow
{
    bool _lyricFxOpen;
    bool _lyricFxOpening;

    void LyricFxRow_Click(object sender, RoutedEventArgs e) => ToggleLyricFx();

    void LyricFxTile_Click(object sender, RoutedEventArgs e)
    {
        Settings.TextEffect = ((TextEffectPreview)((RadioButton)sender).Content).Kind;
        RefreshLyricFxPage();
        RebuildPlayerLyrics();
    }

    void RefreshLyricFxPage()
    {
        foreach (RadioButton tile in LyricFxStrip.Children)
        {
            bool selected = ((TextEffectPreview)tile.Content).Kind == Settings.TextEffect;
            tile.IsChecked = selected;
            if (selected) LyricFxText.Text = (string)tile.Tag;
        }
    }

    void ToggleLyricFx()
    {
        _lyricFxOpen = !_lyricFxOpen;
        _lyricFxOpening = _lyricFxOpen;
        double height = LyricFxStrip.Height + LyricFxStrip.Margin.Top + LyricFxStrip.Margin.Bottom;
        if (!_lyricFxOpen) SetLyricFxPreviewsRunning(false);
        SlideSettingsTiles(LyricFxTiles, LyricFxChevron, height, () => _lyricFxOpen, onOpened: () =>
        {
            _lyricFxOpening = false;
            ResumeLyricFxPreviews();
        });
    }

    void ResumeLyricFxPreviews()
    {
        if (_view == View.LyricsSettings && _lyricFxOpen && !_lyricFxOpening && !_morphing)
            SetLyricFxPreviewsRunning(true);
    }

    void SetLyricFxPreviewsRunning(bool running)
    {
        foreach (RadioButton tile in LyricFxStrip.Children)
            ((TextEffectPreview)tile.Content).SetRunning(running);
    }

}
