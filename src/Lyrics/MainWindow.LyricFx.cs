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

    static readonly string[] SampleLyrics = ["Тише город", "Ближе звёзды", "Слышишь ритм"];
    string? _previewPlain;
    string[] _previewLines = [];
    FrameLoop? _previewLoop;
    double _previewTime, _previewDt;
    void SyncLyricFxPreviews()
    {
        bool running = _view == View.Look && (_openLookTiles == LyricFxTiles || _openLookTiles == LyricChangeTiles);
        _previewLoop?.Stop();
        if (!running) { _previewPlain = null; _previewLines = []; return; }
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
        string text = SampleLyrics[sample % SampleLyrics.Length];
        double progress = animate ? Math.Clamp((_previewTime%seconds-.28)/(seconds-.43),0,1) : .6;
        long stamp = -1L-sample;
        var result = CurrentLyricsResult();
        var lines = result.Lines;
        if (lines.Length > 0 && result.Status == LyricsStatus.Synced)
        {
            var at = LyricTime;
            int index = LyricTiming.LineAt(lines,at);
            if (index >= 0 && !string.IsNullOrWhiteSpace(lines[index].Text))
            {
                var line = lines[index];
                var end = LyricTiming.EndFor(lines,index,_media.SourceDuration,result.Candidate?.Duration ?? 0);
                if (end == null || at < end)
                {
                    text = line.Text;
                    stamp = index;
                    if (_openLookTiles == LyricChangeTiles && animate)
                    {
                        text = lines[(index + sample) % lines.Length].Text;
                        if (string.IsNullOrWhiteSpace(text)) text = SampleLyrics[sample % SampleLyrics.Length];
                        stamp = ((long)index << 32) + sample;
                    }
                    progress = LyricTiming.FillProgress(at,line.Time,end);
                }
            }
        }
        else if (result.Status == LyricsStatus.Plain && lines.Length > 0 && !string.IsNullOrWhiteSpace(lines[sample%lines.Length].Text))
            text = lines[sample%lines.Length].Text;
        else if (result.Status == LyricsStatus.Plain && result.Candidate?.PlainLyrics is { } plain)
        {
            if (!ReferenceEquals(plain,_previewPlain))
            {
                _previewPlain = plain;
                _previewLines = plain.Split('\n',StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }
            if (_previewLines.Length > 0) text = _previewLines[sample%_previewLines.Length];
        }
        var strip = _openLookTiles == LyricFxTiles ? LyricFxStrip : LyricChangeStrip;
        foreach (RadioButton tile in strip.Children)
            ((TextEffectPreview)tile.Content).Present(text,stamp,progress,dt,animate);
        return true;
    }
}
