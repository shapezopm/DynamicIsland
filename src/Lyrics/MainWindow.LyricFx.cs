using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland;

// «Эффекты текста» в «Оформлении»: раскрывающийся список стилей.
public partial class MainWindow
{
    void LyricFxRow_Click(object sender, RoutedEventArgs e) => ToggleLookTiles(LyricFxTiles);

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

    void SyncLyricFxPreviews()
    {
        bool running = _view == View.Look && _openLookTiles == LyricFxTiles;
        foreach (RadioButton tile in LyricFxStrip.Children)
            ((TextEffectPreview)tile.Content).SetRunning(running);
    }

}
