using System.Windows.Media;

namespace DynamicIsland;

public partial class MainWindow
{
    readonly FrameLoop _miniProgressLoop;
    readonly SolidColorBrush _miniProgressBrush = new(Colors.White);

    void SyncMiniProgressTint()
    {
        Color color = Settings.MiniProgressAccent ?? _media.Accent;
        if (_miniProgressBrush.Color != color) _miniProgressBrush.Color = color;
    }

    void UpdateMiniProgress()
    {
        if (AdvanceMiniProgress(0)) _miniProgressLoop.Start();
        else _miniProgressLoop.Stop();
    }

    bool AdvanceMiniProgress(double _)
    {
        if (_view != View.Media || !MiniProgressLine.IsVisible || HiddenByFullscreen || _sentAway || _atEdge)
            return false;

        // Sample the anchored playback position on the render clock, not the coarse UI timer.
        // No easing across a seek, pause, or track change: user actions land at the real position.
        bool valid = Settings.MiniProgress && _media.Duration > TimeSpan.Zero;
        double p = valid ? _media.Progress : 0;
        p = double.IsFinite(p) ? Math.Clamp(p, 0, 1) : 0;
        if (MiniProgressScale.ScaleX != p) MiniProgressScale.ScaleX = p;
        return valid && p < 1 && _media.HasAdvancingPosition;
    }
}
