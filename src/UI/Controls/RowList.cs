using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland;

public sealed class RowList : StackPanel
{
    const double Radius = 12;
    const double HoverOpacity = 0.12, PressOpacity = 0.21;
    const double PressInsetX = 5, PressInsetY = 2;
    const double BackInsetX = 6, BackInsetY = 4;
    const double AppearSquish = 0.6;
    const double HiddenBelow = 0.05;

    public static readonly DependencyProperty IsBackActionProperty = DependencyProperty.RegisterAttached(
        "IsBackAction", typeof(bool), typeof(RowList), new PropertyMetadata(false));

    public static bool GetIsBackAction(DependencyObject row) => (bool)row.GetValue(IsBackActionProperty);
    public static void SetIsBackAction(DependencyObject row, bool value) => row.SetValue(IsBackActionProperty, value);

    public static readonly DependencyProperty SuppressHoverProperty = DependencyProperty.RegisterAttached(
        "SuppressHover", typeof(bool), typeof(RowList), new PropertyMetadata(false));

    public static bool GetSuppressHover(DependencyObject row) => (bool)row.GetValue(SuppressHoverProperty);
    public static void SetSuppressHover(DependencyObject row, bool value) => row.SetValue(SuppressHoverProperty, value);

    public static readonly DependencyProperty HoverButtonProperty = DependencyProperty.RegisterAttached(
        "HoverButton", typeof(ButtonBase), typeof(RowList), new PropertyMetadata(null));

    public static ButtonBase? GetHoverButton(DependencyObject row) => (ButtonBase?)row.GetValue(HoverButtonProperty);
    public static void SetHoverButton(DependencyObject row, ButtonBase value) => row.SetValue(HoverButtonProperty, value);

    readonly RectangleGeometry _shape = new() { RadiusX = Radius, RadiusY = Radius };
    readonly SolidColorBrush _fill = new(Colors.White) { Opacity = 0 };
    readonly LinearGradientBrush _glassFill = new(
        Color.FromArgb(32, 255, 255, 255), Color.FromArgb(14, 255, 255, 255), 90) { Opacity = 0 };

    readonly Spring _leading = new(0), _trailing = new(0);
    readonly Spring _shown = new(0), _squish = new(0);
    readonly Spring _back = new(0, 420, 38);
    readonly FrameLoop _loop;
    bool _lit, _pressed, _reordering;
    UIElement? _highlightRow;
    (Spring Left, Spring Right)? _sideEdges;
    
    // Opt in for a vertical list containing a row of smaller, independent controls.
    internal void TrackRowSideEdges() => _sideEdges ??= (new Spring(0, 420, 42), new Spring(0, 420, 42));

    bool IsHorizontal => Orientation == Orientation.Horizontal;

    internal int TileColumns { get; set; }
    readonly Spring _tileTop = new(0, 380, 32);
    double _tileHeight;

    public double? CellHighlightInset { get; set; }
    internal bool MatchHighlightToRowWidth { get; set; }
    internal double HoverInset { get; set; }
    internal double HoverStrength { get; set; } = 1;

    internal void SetReorderActive(bool active)
    {
        if (_reordering == active) return;
        _reordering = active;
        Reset();
    }

    internal void RefreshHighlightBounds()
    {
        if (IsMouseOver) FollowPointer();
        ApplyHighlight();
    }

    public RowList()
    {
        _loop = new FrameLoop(Advance);
        AddHandler(Mouse.MouseMoveEvent, new MouseEventHandler((_, _) => UpdateHighlight()), true);
        AddHandler(Mouse.MouseDownEvent, new MouseButtonEventHandler((_, _) => UpdateHighlight()), true);
        AddHandler(Mouse.MouseUpEvent, new MouseButtonEventHandler((_, _) => UpdateHighlight()), true);
        AddHandler(Mouse.LostMouseCaptureEvent, new MouseEventHandler((_, _) => UpdateHighlight()), true);
        MouseEnter += (_, _) => UpdateHighlight();
        MouseLeave += (_, _) => UpdateHighlight();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) Reset();
        };
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawGeometry(_fill, null, _shape);
        dc.DrawGeometry(_glassFill, null, _shape);
    }

    protected override Size MeasureOverride(Size available)
    {
        int count = InternalChildren.Count;
        if (!IsHorizontal || count == 0) return base.MeasureOverride(available);

        int columns = TileColumns > 0 ? TileColumns : count;
        Size cell = new(available.Width / columns, available.Height);
        double width = 0, height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(cell);
            width = Math.Max(width, child.DesiredSize.Width);
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(width * columns, height * ((count + columns - 1) / columns));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int count = InternalChildren.Count;
        if (!IsHorizontal || count == 0) return base.ArrangeOverride(finalSize);

        int columns = TileColumns > 0 ? TileColumns : count;
        double width = finalSize.Width / columns;
        double height = finalSize.Height / ((count + columns - 1) / columns);
        for (int i = 0; i < count; i++)
            InternalChildren[i].Arrange(new Rect(i % columns * width, i / columns * height, width, height));
        return finalSize;
    }

    public void FollowPointer()
    {
        Mouse.Synchronize();
        UpdateHighlight();
    }

    internal Func<Visual, FrameworkElement?>? NestedRow { get; set; }

    void UpdateHighlight()
    {
        if (_reordering) return;
        UIElement? row = InternalChildren.Cast<UIElement>()
            .FirstOrDefault(item => item.IsMouseOver && !GetSuppressHover(item) && (item is ButtonBase || GetHoverButton(item) is not null));
        if (row == null && IsMouseOver && Mouse.DirectlyOver is Visual hit) row = NestedRow?.Invoke(hit);
        ApplyHover(row);
    }

    void ApplyHover(UIElement? row)
    {
        if (row != null) MoveTo(row);

        bool lit = row != null;
        bool pressed = row != null && (row as ButtonBase ?? GetHoverButton(row)) is { IsPressed: true };
        if (lit != _lit) _shown.Tune(lit ? 420 : 90, lit ? 41 : 19);
        if (pressed != _pressed) _squish.Tune(pressed ? 700 : 380, pressed ? 44 : 16);
        _lit = lit;
        _pressed = pressed;
        _shown.Target = lit ? 1 : 0;
        _squish.Target = pressed ? 1 : 0;
        if (!SystemParameters.ClientAreaAnimation)
        {
            _loop.Stop();
            _tileTop.Snap(_tileTop.Target);
            if (_sideEdges is { } edges)
            {
                edges.Left.Snap(edges.Left.Target);
                edges.Right.Snap(edges.Right.Target);
            }
            _leading.Snap(_leading.Target);
            _trailing.Snap(_trailing.Target);
            _shown.Snap(_shown.Target);
            _squish.Snap(_squish.Target);
            _back.Snap(_back.Target);
            ApplyHighlight();
            return;
        }
        _loop.Start();
    }

    internal bool FollowRowMotion { get; set; }
    void MoveTo(UIElement row)
    {
        if (FollowRowMotion) _shape.Transform = row.RenderTransform;
        if (MatchHighlightToRowWidth) _highlightRow = row;
        Vector offset = VisualTreeHelper.GetParent(row) == this
            ? VisualTreeHelper.GetOffset(row)
            : (Vector)row.TranslatePoint(new Point(), this);
        if (_sideEdges is { } edges)
        {
            edges.Left.Target = offset.X;
            edges.Right.Target = offset.X + row.RenderSize.Width;
            if (_shown.Value < HiddenBelow)
            {
                edges.Left.Snap(edges.Left.Target);
                edges.Right.Snap(edges.Right.Target);
            }
        }
        if (TileColumns > 0)
        {
            _tileTop.Target = offset.Y;
            if (_shown.Value < HiddenBelow) _tileTop.Snap(offset.Y);
            _tileHeight = row.RenderSize.Height;
        }
        double leading = IsHorizontal ? offset.X : offset.Y;
        double trailing = leading + (IsHorizontal ? row.RenderSize.Width : row.RenderSize.Height);
        _back.Target = (IsHorizontal || GetIsBackAction(row)) ? 1 : 0;
        if (_shown.Value < HiddenBelow)
        {
            _leading.Snap(leading);
            _trailing.Snap(trailing);
            _back.Snap(_back.Target);
            _squish.Value = AppearSquish;
            return;
        }

        if (leading != _leading.Target)
        {
            bool forward = leading > _leading.Target;
            (forward ? _trailing : _leading).Tune(560, 36);
            (forward ? _leading : _trailing).Tune(230, 26);
        }
        _leading.Target = leading;
        _trailing.Target = trailing;
    }

    void Reset()
    {
        _loop.Stop();
        _lit = _pressed = false;
        _highlightRow = null;
        _shown.Snap(0);
        _squish.Snap(0);
        _back.Snap(0);
        ApplyHighlight();
    }

    bool Advance(double dt)
    {
        bool moving = _leading.Advance(dt);
        moving |= _trailing.Advance(dt);
        if (TileColumns > 0) moving |= _tileTop.Advance(dt);
        moving |= _shown.Advance(dt);
        moving |= _squish.Advance(dt);
        moving |= _back.Advance(dt);
        if (_sideEdges is { } edges)
        {
            moving |= edges.Left.Advance(dt);
            moving |= edges.Right.Advance(dt);
        }
        ApplyHighlight();
        return moving;
    }

    void ApplyHighlight()
    {
        double back = Math.Clamp(_back.Value, 0, 1);
        double glass = Settings.GlassEnabled ? back : 0;
        bool horizontal = IsHorizontal;
        bool fullCell = horizontal && CellHighlightInset.HasValue;
        double x = fullCell ? CellHighlightInset.GetValueOrDefault() : horizontal ? 1 + 2 * _squish.Value : PressInsetX * _squish.Value + BackInsetX * back;
        double y = fullCell ? 0 : horizontal ? 2 + _squish.Value : PressInsetY * _squish.Value + BackInsetY * back;
        if (!horizontal && back == 0) { x += HoverInset; y += HoverInset; }
        double extent = Math.Max(_trailing.Value - _leading.Value - (horizontal ? x : y) * 2, 0);
        _shape.RadiusX = _shape.RadiusY = fullCell ? 11 : horizontal ? 9 : Math.Min(Radius, extent / 2);
        if (horizontal)
            _shape.Rect = new Rect(_leading.Value + x, y + (TileColumns > 0 ? _tileTop.Value : 0), extent,
                Math.Max((TileColumns > 0 ? _tileHeight : ActualHeight) - y * 2, 0));
        else
        {
            double left = 0, width = ActualWidth;
            if (_sideEdges is { } edges)
            {
                left = Math.Clamp(edges.Left.Value, 0, ActualWidth);
                width = Math.Clamp(edges.Right.Value - left, 0, ActualWidth - left);
            }
            else if (_highlightRow is { } row && VisualTreeHelper.GetParent(row) == this)
            {
                Rect bounds = row.TransformToAncestor(this).TransformBounds(new Rect(row.RenderSize));
                left = bounds.Left;
                width = bounds.Width;
            }
            _shape.Rect = new Rect(left + x, _leading.Value + y, Math.Max(width - x * 2, 0), extent);
        }
        double shown = Math.Clamp(_shown.Value, 0, 1), pressed = Math.Clamp(_squish.Value, 0, 1);
        if (horizontal) shown *= 0.8;
        _fill.Opacity = shown * HoverStrength * (1 - glass) * (HoverOpacity + (PressOpacity - HoverOpacity) * pressed);
        _glassFill.Opacity = shown * glass * (0.85 + 0.15 * pressed);
    }
}
