using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    bool _playerLyricsHovered, _playerLyricsGutterShown, _playerLyricsGutterRevealed;
    static readonly TimeSpan PlayerLyricsGutterIdle = TimeSpan.FromMilliseconds(1050);
    DelayedAction? _playerLyricsGutterHide;
    int _playerBrowseIndex = -1, _playerLyricFocusIndex = -1;
    int _playerOffsetWheelRemainder, _playerTimedWheelRemainder;
    double _playerLyricsGrabOffset;

    void PlayerLyricOffsetWheel(object sender, MouseWheelEventArgs e)
    {
        if (_view != View.MediaBig || !PlayerLyricSyncBox.IsVisible) return;
        if (Native.IsCtrlDown) { Root_MouseWheel(sender, e); return; }
        e.Handled = true;
        int steps = LyricsWheelSteps(e.Delta, ref _playerOffsetWheelRemainder);
        if (steps != 0) AdjustLyricAdvance(steps * AdvanceStep, false, e);
    }

    static int LyricsWheelSteps(int delta, ref int remainder)
    {
        if (Math.Sign(delta) != Math.Sign(remainder)) remainder = 0;
        remainder += delta;
        int steps = remainder / WheelDelta;
        remainder %= WheelDelta;
        return steps;
    }

    bool TimedLyricsGutter => _view == View.MediaBig && PlayerTimedViewport.IsVisible && _playerCount > 0;
    bool TimedLyricsOverflow => TimedLyricsGutter && (_playerCount > 3 ||
        _playerRows.TryGetValue(0, out var first) && _playerRows.TryGetValue(_playerCount - 1, out var last) &&
        last.Middle - first.Middle + (last.Row.DesiredSize.Height + first.Row.DesiredSize.Height) / 2 > PlayerTimedViewport.Height);

    void PlayerTimedLyricsWheel(object sender, MouseWheelEventArgs e)
    {
        if (_view != View.MediaBig || !PlayerTimedViewport.IsVisible) return;
        if (Native.IsCtrlDown) { Root_MouseWheel(sender, e); return; }
        e.Handled = true; // Don't change volume when a lyric viewport has reached either end.
        if (!TimedLyricsOverflow) return;
        int steps = LyricsWheelSteps(e.Delta, ref _playerTimedWheelRemainder);
        if (steps != 0 && BrowsePlayerLyrics(Math.Max(0, _playerReadingIndex) - steps, snap: false))
            RevealPlayerLyricsGutter();
    }

    bool BrowsePlayerLyrics(int index, bool snap)
    {
        int target = Math.Clamp(index, 0, _playerCount - 1);
        if (target == _playerReadingIndex) return false;
        _playerBrowseIndex = target;
        UpdatePlayerLyrics(snap);
        SyncPlayerLyricsGutter();
        return true;
    }

    void StopBrowsingPlayerLyrics()
    {
        if (_playerBrowseIndex < 0) return;
        _playerBrowseIndex = -1;
        if (_view == View.MediaBig && PlayerTimedViewport.IsVisible)
            UpdatePlayerLyrics(snap: false);
    }

    void PlayerLyricBoxHover(object sender, MouseEventArgs e)
    {
        _playerLyricsHovered = e.RoutedEvent == MouseEnterEvent;
        if (!_playerLyricsHovered)
        {
            _playerOffsetWheelRemainder = _playerTimedWheelRemainder = 0;
            if (!PlayerLyricsGutter.IsMouseCaptured)
            {
                ResetPlayerLyricsGutterReveal();
                StopBrowsingPlayerLyrics();
            }
        }
        SyncPlayerLyricsGutter();
    }

    void PlayerLyricBoxVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (PlayerLyricsGutter is null || (bool)e.NewValue) return;
        _playerLyricsHovered = false;
        _playerBrowseIndex = -1;
        _playerOffsetWheelRemainder = _playerTimedWheelRemainder = 0;
        ResetPlayerLyricsGutterReveal();
        if (PlayerLyricsGutter.IsMouseCaptured) PlayerLyricsGutter.ReleaseMouseCapture();
        SyncPlayerLyricsGutter();
    }

    void RevealPlayerLyricsGutter()
    {
        if (_view != View.MediaBig || !PlayerLyricBox.IsVisible) return;
        (_playerLyricsGutterHide ??= new DelayedAction(() =>
        {
            _playerLyricsGutterRevealed = false;
            SyncPlayerLyricsGutter();
        })).Start(PlayerLyricsGutterIdle);
        _playerLyricsGutterRevealed = true;
        SyncPlayerLyricsGutter();
    }

    void ResetPlayerLyricsGutterReveal()
    {
        _playerLyricsGutterHide?.Cancel();
        _playerLyricsGutterRevealed = false;
    }

    void PlayerPlainLyricsScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        // A genuine touch pan can scroll without a mouse-wheel event. Text
        // changes, layout, and programmatic scrolling never reveal the gutter.
        if (e.VerticalChange != 0 && PlayerPlainScroll.AreAnyTouchesCapturedWithin)
            RevealPlayerLyricsGutter();
        else SyncPlayerLyricsGutter();
    }

    void SyncPlayerLyricsGutter()
    {
        if (PlayerLyricsGutter is null) return;
        bool timed = TimedLyricsGutter;
        bool scrollable = timed ? TimedLyricsOverflow : _view == View.MediaBig &&
            PlayerPlainScroll.IsVisible && PlayerPlainScroll.ScrollableHeight > 1;
        if (!scrollable || !PlayerLyricBox.IsVisible)
        {
            ResetPlayerLyricsGutterReveal();
            if (PlayerLyricsGutter.IsMouseCaptured) PlayerLyricsGutter.ReleaseMouseCapture();
        }
        bool active = scrollable && PlayerLyricBox.IsVisible &&
            (_playerLyricsGutterRevealed || PlayerLyricsGutter.IsMouseCaptured);
        if (active != _playerLyricsGutterShown)
        {
            _playerLyricsGutterShown = active;
            PlayerLyricsGutter.IsHitTestVisible = active;
            double target = active ? 1 : 0;
            if (PlayerLyricBox.IsVisible && SystemParameters.ClientAreaAnimation && Settings.Mode == IslandMode.Normal)
            {
                double from = PlayerLyricsGutter.Opacity;
                PlayerLyricsGutter.Opacity = target;
                PlayerLyricsGutter.BeginAnimation(OpacityProperty, new DoubleAnimation(from, target, Ms(active ? 135 : 210))
                {
                    FillBehavior = FillBehavior.Stop,
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                });
            }
            else
            {
                PlayerLyricsGutter.BeginAnimation(OpacityProperty, null);
                PlayerLyricsGutter.Opacity = target;
            }
        }
        if (!scrollable || !active) return;

        double length = Math.Max(0, (timed ? PlayerTimedViewport.Height : PlayerPlainScroll.ActualHeight) - 6);
        if (length <= 0) return;
        double visible = timed ? PlayerTimedViewport.Height / (18 + PlayerLineGap) / _playerCount :
            PlayerPlainScroll.ViewportHeight / PlayerPlainScroll.ExtentHeight;
        double height = Math.Min(length, Math.Max(18, length * visible));
        double fraction = timed ? (double)_playerReadingIndex / Math.Max(1, _playerCount - 1) :
            PlayerPlainScroll.VerticalOffset / PlayerPlainScroll.ScrollableHeight;
        if (PlayerLyricsGutter.Height != length) PlayerLyricsGutter.Height = length;
        if (PlayerLyricsThumb.Height != height) PlayerLyricsThumb.Height = height;
        double offset = (length - height) * Math.Clamp(fraction, 0, 1);
        if (PlayerLyricsThumbShift.Y != offset) PlayerLyricsThumbShift.Y = offset;
    }

    void MovePlayerLyricsThumb(double position)
    {
        double travel = PlayerLyricsGutter.Height - PlayerLyricsThumb.Height;
        if (travel <= 0) return;
        double fraction = Math.Clamp((position - _playerLyricsGrabOffset) / travel, 0, 1);
        if (TimedLyricsOverflow)
            BrowsePlayerLyrics((int)Math.Round(fraction * (_playerCount - 1)), snap: true);
        else if (PlayerPlainScroll.IsVisible)
            PlayerPlainScroll.ScrollToVerticalOffset(fraction * PlayerPlainScroll.ScrollableHeight);
    }

    void PlayerLyricsGutterDown(object sender, MouseButtonEventArgs e)
    {
        if (!_playerLyricsGutterShown || !PlayerLyricsGutter.CaptureMouse()) return;
        e.Handled = true;
        double y = e.GetPosition(PlayerLyricsGutter).Y, thumb = PlayerLyricsThumbShift.Y;
        _playerLyricsGrabOffset = y >= thumb && y <= thumb + PlayerLyricsThumb.Height ? y - thumb : PlayerLyricsThumb.Height / 2;
        MovePlayerLyricsThumb(y);
    }

    void PlayerLyricsGutterMove(object sender, MouseEventArgs e)
    {
        if (PlayerLyricsGutter.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
            MovePlayerLyricsThumb(e.GetPosition(PlayerLyricsGutter).Y);
    }

    void PlayerLyricsGutterUp(object sender, MouseButtonEventArgs e)
    {
        if (!PlayerLyricsGutter.IsMouseCaptured) return;
        e.Handled = true;
        if (_playerLyricsHovered) RevealPlayerLyricsGutter();
        PlayerLyricsGutter.ReleaseMouseCapture();
    }

    void PlayerLyricsGutterLost(object sender, MouseEventArgs e)
    {
        if (!_playerLyricsHovered)
        {
            ResetPlayerLyricsGutterReveal();
            StopBrowsingPlayerLyrics();
        }
        SyncPlayerLyricsGutter();
    }

    void PlayerLyricsGutterWheel(object sender, MouseWheelEventArgs e)
    {
        if (TimedLyricsGutter) PlayerTimedLyricsWheel(sender, e);
        else PlayerPlainScroll_PreviewMouseWheel(PlayerPlainScroll, e);
    }
}
