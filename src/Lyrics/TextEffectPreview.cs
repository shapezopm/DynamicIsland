using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DynamicIsland;

// Both rows reuse the actual compact caption. Only the open strip advances.
class TextEffectPreview : Grid
{
    readonly CompactLyric[] _blocks = [Block(), Block()];
    int _current;
    LyricChange _change;
    long _stamp = long.MinValue;
    public LyricFx Kind { get; set; }

    public TextEffectPreview()
    {
        ClipToBounds = true;
        IsHitTestVisible = false;
        foreach (var b in _blocks) Children.Add(b);
    }

    static CompactLyric Block() => new()
    {
        Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, EffectStrength = 2,
        LayoutTransform = new ScaleTransform(.88,.88)
    };

    internal void Present(string text, long stamp, double progress, double dt, bool animate)
    {
        if (ActualWidth < 10 || !IsVisible) return;
        var transition = this is LyricPreview preview ? preview.Change : Settings.LyricChange;
        var effect = this is LyricPreview ? LyricFx.Off : Kind;
        var current = _blocks[_current];
        if (stamp != _stamp || text != current.Text || transition != _change || effect != current.TextEffect)
        {
            bool snap = !animate || _stamp == long.MinValue;
            current.CompleteShimmer();
            current.Leave(snap);
            _current ^= 1;
            current = _blocks[_current];
            current.PreviewOnly = true;
            current.Sweeps = effect != LyricFx.Off;
            current.TextEffect = effect;
            current.Show(text, Brushes.White, (ActualWidth-6)/.88, transition);
            var accent = LyricFxPaint.Accent(this);
            if (Math.Min(accent.R,Math.Min(accent.G,accent.B)) > 195 && TryFindResource("Indigo") is SolidColorBrush tint)
                accent = tint.Color;
            current.SetAccent(accent);
            current.Enter(snap);
            current.SnapProgress(progress);
            _stamp = stamp;
            _change = transition;
        }
        if (!animate) return;
        current.Progress = progress;
        current.Part(null,dt);
    }
}
