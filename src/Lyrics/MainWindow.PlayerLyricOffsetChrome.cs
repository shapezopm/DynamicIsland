using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    bool _playerOffsetShown, _playerOffsetHovered, _playerOffsetKeyboard;

    // Like Karaoke's HeaderHotspot, the transparent parent stays reachable while
    // the actual capsule has no pointer targets. The lyrics gutter is independent.
    void PlayerLyricOffsetHotspotHover(object sender, MouseEventArgs e)
    {
        _playerOffsetHovered = e.RoutedEvent == MouseEnterEvent;
        RefreshPlayerLyricOffsetChrome();
    }

    void PlayerLyricOffsetFocusChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _playerOffsetKeyboard = (bool)e.NewValue &&
            (!_playerOffsetHovered || InputManager.Current.MostRecentInputDevice is KeyboardDevice);
        RefreshPlayerLyricOffsetChrome();
    }

    void PlayerLyricOffsetKey(object sender, KeyEventArgs e)
    {
        _playerOffsetKeyboard = true;
        RefreshPlayerLyricOffsetChrome();
    }

    void PlayerLyricOffsetPointer(object sender, MouseButtonEventArgs e)
    {
        _playerOffsetKeyboard = false;
        RefreshPlayerLyricOffsetChrome();
    }

    void PlayerLyricOffsetHotspotVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (PlayerLyricSyncBox is null) return;
        if (!(bool)e.NewValue)
        {
            _playerOffsetHovered = _playerOffsetKeyboard = _playerOffsetShown = false;
            _playerOffsetWheelRemainder = 0;
            PlayerLyricSyncBox.IsHitTestVisible = false;
            PlayerLyricSyncBox.BeginAnimation(OpacityProperty, null);
            PlayerLyricSyncBox.Opacity = 0;
            return;
        }

        _playerOffsetHovered = PlayerLyricSyncHotspot.IsMouseOver;
        RefreshPlayerLyricOffsetChrome();
    }

    void RefreshPlayerLyricOffsetChrome()
    {
        if (PlayerLyricSyncBox is null) return;
        bool shown = PlayerLyricSyncHotspot.IsVisible &&
            (_playerOffsetHovered || _playerOffsetKeyboard && PlayerLyricSyncHotspot.IsKeyboardFocusWithin);
        if (shown == _playerOffsetShown) return;
        _playerOffsetShown = shown;
        PlayerLyricSyncBox.IsHitTestVisible = shown;
        if (!shown) _playerOffsetWheelRemainder = 0;
        double from = PlayerLyricSyncBox.Opacity, to = shown ? 1 : 0;
        PlayerLyricSyncBox.Opacity = to;
        bool motion = SystemParameters.ClientAreaAnimation && Settings.Mode == IslandMode.Normal;
        PlayerLyricSyncBox.BeginAnimation(OpacityProperty, motion ? new DoubleAnimation(from, to, Ms(shown ? 135 : 210))
        {
            FillBehavior = FillBehavior.Stop,
        } : null);
    }

    void PlayerLyricVisibleOffsetWheel(object sender, MouseWheelEventArgs e)
    {
        if (_playerOffsetShown && PlayerLyricSyncBox.IsHitTestVisible)
            PlayerLyricOffsetWheel(sender, e);
    }
}
