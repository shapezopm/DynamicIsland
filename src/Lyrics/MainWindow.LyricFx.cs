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

    readonly string[] SampleLyrics = new string[3];
    void RefreshPreviewSample()
    {
        SampleLyrics[0] = IslandLocale.T("welcome.line0","Тише город");
        SampleLyrics[1] = IslandLocale.T("welcome.line1","Ближе звёзды");
        SampleLyrics[2] = IslandLocale.T("welcome.line2","Слышишь ритм");
    }
    FrameLoop? _previewLoop;
    double _previewTime, _previewDt;
    void SyncLyricFxPreviews()
    {
        bool running = _view == View.Look && (_openLookTiles == LyricFxTiles || _openLookTiles == LyricChangeTiles);
        _previewLoop?.Stop();
        if (!running) return;
        RefreshPreviewSample();
        _previewTime = _openLookTiles == LyricChangeTiles ? 2.12 : 0;
        _previewDt = .04;
        (_previewLoop ??= new FrameLoop(AdvancePreviews)).Start();
    }

    bool AdvancePreviews(double dt)
    {
        if (_view != View.Look || (_openLookTiles != LyricFxTiles && _openLookTiles != LyricChangeTiles)) return false;
        bool animate = SystemParameters.ClientAreaAnimation;
        _previewDt += dt;
        if (_previewDt < (animate ? 1.0/30 : .25)) return true;
        dt = _previewDt;
        _previewDt = 0;
        if (animate) _previewTime += dt;
        const double seconds = 2.6;
        int sample = (int)(_previewTime/seconds);
        // Both preview strips demonstrate predictable motion. Do not copy words or timing from the media session.
        string text = SampleLyrics[sample % SampleLyrics.Length];
        double progress = animate ? Math.Clamp((_previewTime%seconds-.28)/(seconds-.43),0,1) : .6;
        long stamp = -1L-sample;

        var strip = _openLookTiles == LyricFxTiles ? LyricFxStrip : LyricChangeStrip;
        foreach (RadioButton tile in strip.Children)
            ((TextEffectPreview)tile.Content).Present(text,stamp,progress,dt,animate);
        return true;
    }
}
