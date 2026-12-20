using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland;

public sealed class TransferButton : Button
{
    readonly ScaleTransform scale = new();
    int current = -1;
    object? identity;
    bool pending, failed;

    public TransferButton()
    {
        RenderTransformOrigin = new Point(.5, .5);
        RenderTransform = scale;
        Loaded += (_, _) => UpdateFace();
        DataContextChanged += (_, _) => UpdateFace();
    }

    internal void Status(bool busy, bool error)
    {
        pending = busy;
        failed = error;
        UpdateFace();
    }

    static DoubleAnimation Tween(double to, int ms) => new(to, Motion.Ms(ms))
    {
        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
    };

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsMouseOverProperty)
            UpdateFace();
        if (e.Property == IsPressedProperty && SystemParameters.ClientAreaAnimation)
            scale.AnimateScale(Tween(IsPressed ? .87 : 1, IsPressed ? 85 : 190));
    }

    object? pressedIdentity;

    protected override void OnPreviewMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        pressedIdentity = (DataContext as LiveTask)?.Identity;
        base.OnPreviewMouseLeftButtonDown(e);
    }

    protected override void OnMouseLeftButtonUp(System.Windows.Input.MouseButtonEventArgs e)
    {
        if (pressedIdentity != null && !Equals(pressedIdentity, (DataContext as LiveTask)?.Identity))
            ReleaseMouseCapture();
        pressedIdentity = null;
        base.OnMouseLeftButtonUp(e);
    }

    void UpdateFace()
    {
        if (DataContext is not LiveTask task || Content is not Grid grid || grid.Children.Count < 6) return;
        // Meter is always visible. Crossfade only its central glyph.
        int next = pending ? 4 : failed ? 5 :
            IsMouseOver || task.Percent == null ? (task.Waiting ? 3 : 2) : 1;
        bool same = Equals(identity, task.Identity);
        if (same && next == current) return;
        bool animate = same && IsVisible && SystemParameters.ClientAreaAnimation;
        for (int i = 1; i < grid.Children.Count; i++)
        {
            var glyph = grid.Children[i];
            double target = i == next ? 1 : 0;
            if (animate)
            {
                if (glyph.Opacity != target)
                    glyph.BeginAnimation(OpacityProperty, Tween(target, target == 1 ? 155 : 90));
                if (i == next)
                {
                    glyph.RenderTransformOrigin = new Point(.5, .5);
                    var pop = new ScaleTransform();
                    glyph.RenderTransform = pop;
                    var enter = Tween(1, 180);
                    enter.From = .68;
                    pop.AnimateScale(enter);
                }
            }
            else
            {
                glyph.BeginAnimation(OpacityProperty, null);
                glyph.Opacity = target;
            }
        }
        identity = task.Identity;
        current = next;
    }
}
