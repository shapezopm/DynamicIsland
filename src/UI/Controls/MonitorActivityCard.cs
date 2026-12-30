using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland;

// Six independent choices. Keep the hit rectangle fixed and only transform the
// inner face, so pressure never changes layout or the input area.
internal sealed class MonitorActivityCard : ToggleButton
{
    readonly SolidColorBrush _surface=new(), _outline=new(), _ink=new(), _status=new(), _statusEdge=new();
    readonly ScaleTransform _press=new(), _statusScale=new();
    readonly Color _dim, _accent;
    bool _ready;
    internal Border Face { get; }
    internal Border Indicator { get; }
    internal Icon Symbol { get; }
    internal TextBlock Label { get; }

    internal MonitorActivityCard(Glyph glyph,string caption,bool record,Color dim,Color accent)
    {
        _dim=dim;
        _accent=accent;
        // Stack the ink in layout rather than overlaying separate aligned children.
        var stack=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
        Face=new Border
        {
            CornerRadius=new CornerRadius(13), BorderThickness=new Thickness(1),
            Background=_surface, BorderBrush=_outline, Child=stack,
            RenderTransformOrigin=new Point(.5,.5),RenderTransform=_press,
        };
        Symbol=new Icon
        {
            Kind=glyph, Width=18,Height=18, Fill=record?Brushes.Salmon:_ink,
            HorizontalAlignment=HorizontalAlignment.Center, Margin=new Thickness(0,0,0,3),
        };
        Label=new TextBlock
        {
            Text=caption, Foreground=_ink, HorizontalAlignment=HorizontalAlignment.Center,
            Margin=new Thickness(1,0,1,0),
            IsHitTestVisible=false,
        };
        // Same pill for off / hover / on. An outlined empty pill is not a
        // selected state; neutral fill previews, green confirms.
        Indicator=new Border
        {
            Width=16,Height=5,HorizontalAlignment=HorizontalAlignment.Center,
            Margin=new Thickness(0,3,0,0),CornerRadius=new CornerRadius(2.5),BorderThickness=new Thickness(1),
            Background=_status,BorderBrush=_statusEdge,RenderTransformOrigin=new Point(.5,.5),RenderTransform=_statusScale,
            IsHitTestVisible=false,
        };
        stack.Children.Add(Symbol);
        stack.Children.Add(Label);
        stack.Children.Add(Indicator);
        Content=Face;
        _ready=true;
        Refresh(false);
        IsVisibleChanged+=(_,_)=>Refresh(false);
        Unloaded+=(_,_)=>Refresh(false);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_ready) return;
        if(e.Property==IsCheckedProperty || e.Property==IsMouseOverProperty ||
            e.Property==IsPressedProperty ||
            e.Property==IsEnabledProperty)
            Refresh(IsVisible && IsLoaded);
    }

    void Refresh(bool animate) => ApplyVisualState(IsChecked==true,IsMouseOver,IsPressed,
        IsEnabled,animate && SystemParameters.ClientAreaAnimation);

    // Every transition starts from the actual displayed value, so rapid hover
    // and alternating check states never flash or restart from a stale base.
    internal void ApplyVisualState(bool selected,bool hover,bool pressed,bool enabled,bool animate)
    {
        hover &= enabled;
        pressed &= enabled;
        double duration=pressed?105:250;
        Color surface=White(selected?(hover?47:35):hover?31:16);
        if (pressed) surface=White(selected?31:23);
        Color outline=White(pressed?50:hover?62:selected?47:35);
        Color text=selected || hover ? Colors.White : _dim;
        Color mark=selected ? _accent : hover ? Color.FromRgb(139,142,146) : Colors.Transparent;
        Color edge=selected ? _accent : Color.FromRgb(hover?(byte)139:(byte)83,hover?(byte)142:(byte)86,hover?(byte)146:(byte)91);
        Paint(_surface,surface,duration,animate);
        Paint(_outline,outline,duration,animate);
        Paint(_ink,text,220,animate);
        Paint(_status,mark,250,animate);
        Paint(_statusEdge,edge,250,animate);
        Change(_press,ScaleTransform.ScaleXProperty,pressed?.98:1,pressed?100:230,animate);
        Change(_press,ScaleTransform.ScaleYProperty,pressed?.98:1,pressed?100:230,animate);
        Change(_statusScale,ScaleTransform.ScaleXProperty,selected?1.22:1,270,animate);
        Face.Opacity=enabled?1:.45;
    }

    static Color White(int alpha)=>Color.FromArgb((byte)alpha,255,255,255);
    static IEasingFunction Ease()=>new CubicEase { EasingMode=EasingMode.EaseOut };

    static void Paint(SolidColorBrush brush,Color target,double ms,bool animate)
    {
        if (animate && Equals(brush.GetAnimationBaseValue(SolidColorBrush.ColorProperty),target)) return;
        Color shown=brush.Color;
        brush.BeginAnimation(SolidColorBrush.ColorProperty,null);
        brush.Color=target;
        if (animate && shown!=target)
            brush.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(shown,target,Motion.Ms(ms))
                { EasingFunction=Ease(),FillBehavior=FillBehavior.Stop });
    }

    static void Change(ScaleTransform transform,DependencyProperty property,double target,double ms,bool animate)
    {
        if (animate && Equals(transform.GetAnimationBaseValue(property),target)) return;
        double shown=(double)transform.GetValue(property);
        transform.BeginAnimation(property,null);
        transform.SetValue(property,target);
        if (animate && shown!=target)
            transform.BeginAnimation(property,new DoubleAnimation(shown,target,Motion.Ms(ms))
                { EasingFunction=Ease(),FillBehavior=FillBehavior.Stop });
    }
}
