using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DynamicIsland;

internal sealed class PackOrdering
{
    readonly StackPanel list;
    readonly ScrollViewer scroll;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };

    // Default input is entirely WPF; the offscreen probe can supply pointer
    // coordinates and capture without grabbing the user's real mouse.
    internal readonly record struct PointerInput(Func<MouseEventArgs?, double> ViewportY,
        Func<bool> Capture, Action Release, Func<bool> IsPressed, Func<ModifierKeys> Modifiers);
    readonly PointerInput input;
    RadioButton? held;
    double startY, startContentY;
    int destination;
    bool dragging, takingCapture;
    const double Gap = 8;

    internal PackOrdering(StackPanel list, ScrollViewer scroll, PointerInput? pointer = null)
    {
        this.list = list;
        this.scroll = scroll;
        input = pointer ?? new PointerInput(
            e => (e == null ? Mouse.GetPosition(scroll) : e.GetPosition(scroll)).Y,
            list.CaptureMouse,
            () => { if (list.IsMouseCaptured) list.ReleaseMouseCapture(); },
            () => Mouse.LeftButton == MouseButtonState.Pressed,
            () => Keyboard.Modifiers);
        var cards = list.Children.Cast<RadioButton>().ToArray();
        var saved = Settings.IconPackOrder.Split(',');
        int Rank(RadioButton row)
        {
            int index = Array.IndexOf(saved, row.Tag.ToString());
            return index < 0 ? int.MaxValue : index;
        }
        foreach (var row in cards.OrderBy(Rank))
        {
            list.Children.Remove(row);
            list.Children.Add(row);
            row.RenderTransform = new TranslateTransform();
        }
        Refresh();
        list.AddHandler(Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler(OnMouseDown), true);
        list.AddHandler(Mouse.PreviewMouseMoveEvent, new MouseEventHandler(OnMouseMove), true);
        list.AddHandler(Mouse.PreviewMouseUpEvent, new MouseButtonEventHandler(OnMouseUp), true);
        timer.Tick += (_, _) =>
        {
            if (!input.IsPressed()) Finish(false);
            else Track(input.ViewportY(null), true);
        };
        list.AddHandler(Mouse.LostMouseCaptureEvent, new MouseEventHandler((_, e) =>
        {
            if (!takingCapture && (dragging ? ReferenceEquals(e.OriginalSource,list) : ReferenceEquals(e.OriginalSource,held)))
                Finish(false);
        }), true);
        list.IsVisibleChanged += (_, _) => { if (!list.IsVisible) Cancel(); };
        list.IsHitTestVisibleChanged += (_, _) => { if (!list.IsHitTestVisible) Cancel(); };
        list.Unloaded += (_, _) => Cancel();
        list.PreviewKeyDown += (_, e) =>
        {
            if (held != null && (dragging || e.Key == Key.Escape)) { if (e.Key == Key.Escape) Cancel(); e.Handled = true; return; }
            if (input.Modifiers() == ModifierKeys.Control && e.Key is Key.Up or Key.Down && FindRow(e.OriginalSource) is { } row)
            {
                Move(row, e.Key == Key.Up ? -1 : 1);
                e.Handled = true;
            }
        };
    }

    RadioButton? FindRow(object source)
    {
        for (var item=source as DependencyObject; item!=null && item!=list;)
        {
            if (item is RadioButton row && list.Children.Contains(row)) return row;
            item = item is Visual ? VisualTreeHelper.GetParent(item)
                : item is ContentElement content ? ContentOperations.GetParent(content) ?? LogicalTreeHelper.GetParent(content)
                : LogicalTreeHelper.GetParent(item);
        }
        return null;
    }

    void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton!=MouseButton.Left || held!=null || !list.IsHitTestVisible ||
            e.StylusDevice?.TabletDevice.Type==TabletDeviceType.Touch ||
            FindRow(e.OriginalSource) is not { IsEnabled:true } row) return;
        // Don't handle down: the normal RadioButton still focuses and clicks
        // normally if the pointer never crosses the drag threshold.
        held=row;
        startY=input.ViewportY(e);
        startContentY=startY+scroll.VerticalOffset;
        destination=list.Children.IndexOf(row);
    }

    void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (held==null) return;
        if (!input.IsPressed()) { Cancel(); return; }
        double y=input.ViewportY(e);
        if (!dragging && Math.Abs(y-startY)>=SystemParameters.MinimumVerticalDragDistance)
        {
            takingCapture=true;
            bool captured;
            try { captured=input.Capture(); }
            finally { takingCapture=false; }
            e.Handled=true;
            if (!captured) { Cancel(); return; }
            dragging=true;
            (list as RowList)?.SetReorderActive(true);
            held.Opacity=.92;
            Panel.SetZIndex(held,1);
            list.Cursor=Cursors.SizeNS;
            list.ForceCursor=true;
            timer.Start();
        }
        if (!dragging) return;
        e.Handled=true;
        Track(y,false);
    }

    void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (held==null || e.ChangedButton!=MouseButton.Left) return;
        if (!dragging) { held=null; return; }
        e.Handled=true;
        Track(input.ViewportY(e),false);
        Finish(true);
    }

    internal void Cancel()
    {
        var pressedRow=dragging?null:held;
        Finish(false);
        if(pressedRow?.IsMouseCaptured==true) pressedRow.ReleaseMouseCapture();
    }

    void Refresh()
    {
        for (int i = 0; i < list.Children.Count; i++)
        {
            var row = (RadioButton)list.Children[i];
            row.Margin = new Thickness(0, 0, 0, i == list.Children.Count - 1 ? 0 : Gap);
        }
    }

    static double Pitch(RadioButton row) => row.ActualHeight + Gap;

    static void Shift(UIElement row, double y, bool animate = true)
    {
        var transform = (TranslateTransform)row.RenderTransform;
        double from = transform.Y;
        if (from == y && !transform.HasAnimatedProperties) return;
        transform.BeginAnimation(TranslateTransform.YProperty, null);
        transform.Y = y;
        if (animate && SystemParameters.ClientAreaAnimation && Math.Abs(from - y) > .1)
            transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from, y, TimeSpan.FromMilliseconds(180))
                { EasingFunction = new CubicEase(), FillBehavior = FillBehavior.Stop });
    }

    void Track(double pointerY, bool scrollEdge)
    {
        if (held == null || !dragging) return;
        double speed = pointerY < 32 ? pointerY - 32 : Math.Max(0, pointerY - scroll.ViewportHeight + 32);
        if (scrollEdge && speed != 0) scroll.ScrollToVerticalOffset(scroll.VerticalOffset + Math.Clamp(speed * .35, -12, 12));
        double delta = pointerY + scroll.VerticalOffset - startContentY;
        int index = list.Children.IndexOf(held);
        double pitch = Pitch(held);
        delta = Math.Clamp(delta, -index * pitch, (list.Children.Count - 1 - index) * pitch);
        Shift(held, delta, false);
        int target = index + (int)Math.Round(delta / pitch);
        if (target == destination) return;
        destination = target;
        for (int i = 0; i < list.Children.Count; i++)
            if (i != index) Shift(list.Children[i], i > index && i <= target ? -pitch : i < index && i >= target ? pitch : 0);
    }

    void Finish(bool commit)
    {
        if (held is not { } row) return;
        held = null;
        if (!dragging) return;
        dragging = false;
        timer.Stop();
        list.ClearValue(FrameworkElement.CursorProperty);
        list.ClearValue(FrameworkElement.ForceCursorProperty);
        try
        {
            input.Release();
            Panel.SetZIndex(row, 0);
            row.Opacity = 1;
            int delta = destination - list.Children.IndexOf(row);
            if (commit && delta != 0) Move(row, delta);
            else foreach (UIElement item in list.Children) Shift(item, 0);
        }
        finally { (list as RowList)?.SetReorderActive(false); }
    }

    void Move(RadioButton row, int delta)
    {
        int target = list.Children.IndexOf(row) + delta;
        if (target < 0 || target >= list.Children.Count) return;
        bool focused = row.IsKeyboardFocused;
        var before = list.Children.Cast<RadioButton>().ToArray();
        list.Children.Remove(row);
        list.Children.Insert(target, row);
        for (int i = 0; i < before.Length; i++)
        {
            var item = before[i];
            double offset = ((TranslateTransform)item.RenderTransform).Y + (i - list.Children.IndexOf(item)) * Pitch(row);
            Shift(item, offset, false);
            Shift(item, 0);
        }
        Settings.IconPackOrder = string.Join(",", list.Children.Cast<RadioButton>().Select(r => r.Tag));
        Refresh();
        if (focused) row.Focus();
        list.UpdateLayout();
        scroll.ScrollToVerticalOffset(Math.Max(target * Pitch(row) + row.ActualHeight - scroll.ViewportHeight,
            Math.Min(scroll.VerticalOffset, target * Pitch(row))));
    }
}
