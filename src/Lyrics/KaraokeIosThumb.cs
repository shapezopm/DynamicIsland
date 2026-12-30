using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland;

// The glass is local to the thumb: the real progress line shows through it.
// No backdrop capture, global glass state, permanent render loop or bitmap effect.
public sealed class KaraokeIosThumb : FrameworkElement
{
    static readonly DependencyProperty GrabProperty=DependencyProperty.Register("Grab",typeof(double),
        typeof(KaraokeIosThumb),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));

    internal const double RestWidth=19.24, RestHeight=12.48, LiftWidth=26.208, LiftHeight=17.992, RailHeight=3.744;
    static LinearGradientBrush Gradient(params (double at, uint argb)[] stops)
    {
        var b=new LinearGradientBrush { StartPoint = new Point(.23,0), EndPoint = new Point(.67,1) };
        foreach(var (at,c) in stops)
            b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(c>>24),(byte)(c>>16),(byte)(c>>8),(byte)c),at));
        b.Freeze();
        return b;
    }

    static readonly SolidColorBrush Rest=Freeze(new SolidColorBrush(Color.FromRgb(246,246,247)));
    static readonly SolidColorBrush Shadow=Freeze(new SolidColorBrush(Color.FromArgb(43,0,0,0)));
    static readonly Brush Body=Gradient((0,0x409FA2AD),(.36,0x25363A44),(.67,0x19262B33),(1,0x686D737E));
    static readonly Brush Rim=Gradient((0,0xA7FFFFFF),(.25,0x5ECDD0DB),(.50,0x35262531),(.76,0x769CA1AD),(1,0xC8FFFFFF));
    static readonly Pen Edge=Freeze(new Pen(Rim,.9));
    static readonly CubicEase Ease=Freeze(new CubicEase { EasingMode=EasingMode.EaseOut });
    bool _held;
    double _stretch;

    internal void Stretch(double value)
    {
        if(Math.Abs(_stretch-value)<.0008 && value!=0 || _stretch==value) return;
        _stretch=value;
        InvalidateVisual();
    }

    static T Freeze<T>(T value) where T:Freezable { value.Freeze(); return value; }

    internal double Grab => (double)GetValue(GrabProperty);

    public KaraokeIosThumb()
    {
        IsHitTestVisible=false;
        IsVisibleChanged+=(_,_)=>{ if(!IsVisible) SetGrabbed(false,animate:false); };
    }

    internal void SetGrabbed(bool held,bool animate=true)
    {
        if(_held==held && animate) return;
        _held=held;
        double target=held?1:0, from=Grab;
        BeginAnimation(GrabProperty,null);
        SetValue(GrabProperty,target);
        if(!animate || !IsVisible || !SystemParameters.ClientAreaAnimation || Settings.GameMode || Settings.Economy || Math.Abs(target-from)<.001) return;
        BeginAnimation(GrabProperty,new DoubleAnimation(from,target,Motion.Ms(held?135:185))
            { EasingFunction=Ease,FillBehavior=FillBehavior.Stop });
    }

    protected override void OnRender(DrawingContext dc) => Draw(dc,RenderSize.Width*.5,RenderSize.Height*.5,Grab,1,_stretch);

    internal static void Draw(DrawingContext dc,double centerX,double centerY,double grab,double scale=1,double stretch=0)
    {
        grab=Math.Clamp(grab,0,1);
        // Rustify's lifted slider gets wider and flatter under acceleration, at constant area.
        double flex=1+Math.Clamp(stretch,0,.16)*grab;
        double width=(RestWidth+(LiftWidth-RestWidth)*grab)*scale*flex;
        double height=(RestHeight+(LiftHeight-RestHeight)*grab)*scale/flex,r=height*.5;
        var body=new Rect(centerX-width*.5,centerY-r,width,height);
        var shade=body; shade.Offset(0,.7*scale);
        dc.DrawRoundedRectangle(Shadow,null,shade,r,r);
        double solid=Math.Pow(Math.Max(0,1-grab*1.35),1.2);
        if(solid>0)
        {
            if(solid<1) dc.PushOpacity(solid);
            dc.DrawRoundedRectangle(Rest,null,body,r,r);
            if(solid<1) dc.Pop();
        }
        if(grab>0)
        {
            if(grab<1) dc.PushOpacity(grab);
            dc.DrawRoundedRectangle(Body,Edge,body,r,r);
            if(grab<1) dc.Pop();
        }
    }
}
