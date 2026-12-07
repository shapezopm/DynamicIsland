using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

internal readonly record struct PlayerLayoutDelta(double X, double Y);

public partial class MainWindow
{
    const double LayoutWidth = 380, CompactPlayerHeight = 176, PlayerWithLyricsHeight = 294, LayoutInset = 8;
    static readonly (string Id, Rect Bounds, double Height)[] SavedLayoutBounds =
    [
        ("cover", new(20, 20, 64, 64), CompactPlayerHeight),
        ("header", new(98, 34, 196, 34), CompactPlayerHeight),
        ("equalizer", new(320, 38, 38, 27), CompactPlayerHeight),
        ("timeline", new(20, 94, 340, 26), CompactPlayerHeight),
        ("headset", new(35, 122, 54, 40), CompactPlayerHeight),
        ("previous", new(114, 120, 44, 44), CompactPlayerHeight),
        ("play", new(164, 116, 52, 52), CompactPlayerHeight),
        ("next", new(222, 120, 44, 44), CompactPlayerHeight),
        ("heart", new(296, 120, 44, 44), CompactPlayerHeight),
        ("sources", new(98, 76, 80, 18), CompactPlayerHeight),
        ("compactRetry", new(98, 76, 76, 18), CompactPlayerHeight),
        ("currentSource", new(20, 186, 142, 20), PlayerWithLyricsHeight),
        ("retry", new(284, 186, 75, 22), PlayerWithLyricsHeight),
    ];

    Dictionary<string, PlayerLayoutDelta> _playerLayout = [];

    void LoadPlayerLayout()
    {
        string json = Settings.PlayerLayout;
        if (json.Length is > 0 and <= 4096)
        {
            try
            {
                if (JsonSerializer.Deserialize<Dictionary<string, PlayerLayoutDelta>>(json) is { } saved)
                    _playerLayout = NormalizePlayerLayout(saved);
            }
            catch (JsonException ex) { App.Log(ex); }
        }
        ApplyPlayerLayout();
    }

    static Dictionary<string, PlayerLayoutDelta> NormalizePlayerLayout(IReadOnlyDictionary<string, PlayerLayoutDelta> saved)
    {
        var result = new Dictionary<string, PlayerLayoutDelta>(StringComparer.Ordinal);
        foreach (var (id, bounds, height) in SavedLayoutBounds)
        {
            if (!saved.TryGetValue(id, out var offset) || !double.IsFinite(offset.X) || !double.IsFinite(offset.Y)) continue;
            var value = new PlayerLayoutDelta(
                Math.Clamp(offset.X, LayoutInset - bounds.Left, LayoutWidth - LayoutInset - bounds.Right),
                Math.Clamp(offset.Y, LayoutInset - bounds.Top, height - LayoutInset - bounds.Bottom));
            if (value != default) result[id] = value;
        }
        return result;
    }

    Point PlayerLayoutOffset(string id)
    {
        var delta = _playerLayout.GetValueOrDefault(id);
        return new Point(delta.X, delta.Y);
    }

    void ApplyPlayerLayout()
    {
        (string Id, FrameworkElement Element)[] elements =
        [
            ("header", PlayerTrackHeader), ("timeline", PlayerSeekTimeline), ("headset", PlayerHeadsetAnchor),
            ("previous", PlayerPreviousButton), ("play", PlayerPlayButton), ("next", PlayerNextButton),
            ("heart", SoundCloudHeart), ("sources", PlayerLyricSourcesAction), ("compactRetry", PlayerLyricRetryCompactHost),
            ("currentSource", PlayerLyricSource), ("retry", PlayerLyricRetryAction),
        ];
        foreach (var (id, element) in elements)
        {
            Point offset = PlayerLayoutOffset(id);
            element.RenderTransform = offset == default ? Transform.Identity : new TranslateTransform(offset.X, offset.Y);
        }
        PositionSeekActions();
    }
}
