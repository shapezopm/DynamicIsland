using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace DynamicIsland;

sealed class CarryHint : Window
{
    readonly TextBlock _text = new() { Foreground=Brushes.White, FontSize=12, FontWeight=FontWeights.SemiBold,
        VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis };
    Point _last = new(double.NaN, double.NaN);
    Rect _work = Rect.Empty;
    double _scale;
    public CarryHint(ImageSource? picture = null)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Topmost = true;
        ShowActivated = ShowInTaskbar = IsHitTestVisible = false;
        Background = Brushes.Transparent;
        Width = 202;
        Height = 34;
        var body = new DockPanel();
        if (picture != null) body.Children.Add(new Image { Source = picture, Width = 22, Height = 22, Margin = new(0,0,7,0) });
        body.Children.Add(_text);
        Content = new Border { Background = Brushes.Black, CornerRadius = new(17), Padding = new(13,0,13,0),
            BorderBrush = Brushes.DimGray, BorderThickness = new(1), Child = body };
    }

    internal void Follow(Point p, string label)
    {
        if (_text.Text != label) _text.Text = label;
        if (_last == p) return;
        _last = p;
        if (!_work.Contains(p))
        {
            _work = Native.WorkAreaAt(p);
            _scale = Native.ScaleAt(p);
        }
        var handle = new WindowInteropHelper(this).EnsureHandle();
        double x = p.X + 16*_scale, y = p.Y + 20*_scale;
        if (x + Width*_scale > _work.Right) x = p.X - (Width+16)*_scale;
        if (y + Height*_scale > _work.Bottom) y = p.Y - (Height+16)*_scale;
        Native.PlaceAt(handle, new Point(x + Width*_scale/2,0), y, Width, Height, _scale);
        if (!IsVisible) { Native.MakeHintTransparent(handle); Show(); }
    }
}

static partial class Native
{
    internal static void MakeHintTransparent(IntPtr handle)
    {
        HideFromTaskSwitcher(handle);
        SetWindowLongPtr(handle,GWL_EXSTYLE,new IntPtr(GetWindowLongPtr(handle,GWL_EXSTYLE).ToInt64() | WS_EX_TRANSPARENT));
    }
}
