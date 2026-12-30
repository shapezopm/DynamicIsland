using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland;

public sealed class MonitorRuler : UniformGrid
{
    static readonly DependencyProperty PositionProperty=DependencyProperty.Register(
        "Position",typeof(double),typeof(MonitorRuler),new FrameworkPropertyMetadata(0d,
        FrameworkPropertyMetadataOptions.AffectsArrange|FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly SolidColorBrush Minor=Ink(78), Major=Ink(155), Well=Ink(32);
    static SolidColorBrush Ink(byte alpha)
    {
        var b=new SolidColorBrush(Color.FromArgb(alpha,255,255,255)); b.Freeze(); return b;
    }
    double Position => (double)GetValue(PositionProperty);
    // The short rotation ring keeps each option visible once, including Auto.
    // The longer inches tape deliberately ends at the physical size limits.
    public bool Circular { get; set; }
    int VisibleStops => Circular?Math.Max(1,Children.Count):7;
    double Pitch => ActualWidth/VisibleStops;
    int selected=-1;
    double startX,startPosition;
    bool dragging,committing;

    public MonitorRuler()
    {
        ClipToBounds=true;
        AddHandler(ToggleButton.CheckedEvent,new RoutedEventHandler((_,e)=>
        {
            if(e.OriginalSource is not RadioButton stop) return;
            int index=Children.IndexOf(stop);
            if(index<0) return;
            bool animate=selected>=0 && IsVisible;
            selected=index;
            Snap(index,animate);
        }));
        LostMouseCapture+=(_,_)=> {
            dragging=false;
            if(!committing && selected>=0) Snap(selected,IsVisible);
        };
        IsVisibleChanged+=(_,_)=> {
            if(IsVisible) return;
            if(IsMouseCaptured) ReleaseMouseCapture();
            if(selected>=0) Snap(selected,false);
        };
    }

    double Offset(double delta)
    {
        int n=Children.Count;
        return Circular && n>0?delta-n*Math.Floor(delta/n+.5):delta;
    }

    int Index(int i)
    {
        int n=Children.Count;
        return Circular?((i%n)+n)%n:Math.Clamp(i,0,n-1);
    }

    void Snap(int index,bool animate)=>Move(animate?Position+Offset(index-Position):index,animate);
    void Move(double target,bool animate)
    {
        double from=Position;
        SetValue(PositionProperty,target);
        BeginAnimation(PositionProperty,animate && SystemParameters.ClientAreaAnimation && Math.Abs(from-target)>.001
            ? new DoubleAnimation(from,target,Motion.Ms(245)) {
                EasingFunction=new CubicEase { EasingMode=EasingMode.EaseOut },FillBehavior=FillBehavior.Stop }
            : null);
    }

    internal void SetHint(int index)
    {
        if(Children.Count==0) return;
        // Automatic mode previews the detected size without marking a manual value chosen.
        if(selected>=0 && Children[selected] is RadioButton previous && previous.IsChecked==true)
            previous.IsChecked=false;
        if(selected!=index) { bool animate=selected>=0 && IsVisible; selected=index; Snap(index,animate); }
    }

    protected override Size MeasureOverride(Size size)
    {
        foreach(UIElement stop in Children) stop.Measure(new Size(size.Width/VisibleStops,size.Height));
        return new Size(0,28);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double pitch=size.Width/VisibleStops;
        for(int i=0;i<Children.Count;i++)
        {
            double offset=Offset(i-Position);
            var stop=(RadioButton)Children[i];
            stop.Arrange(new Rect(((VisibleStops-1)*.5+offset)*pitch,0,pitch,size.Height));
            double focus=Math.Max(0,1-Math.Abs(offset));
            stop.Opacity=Math.Clamp(1.05-.08*Math.Abs(offset),.72,1);
            if(stop.Template.FindName("Label",stop) is TextBlock label)
            {
                if(label.RenderTransform.IsFrozen) label.RenderTransform=new ScaleTransform();
                var zoom=(ScaleTransform)label.RenderTransform;
                zoom.ScaleX=zoom.ScaleY=1+.09*focus;
            }
        }
        return size;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double width=RenderSize.Width,height=RenderSize.Height,pitch=width/VisibleStops;
        if(Children.Count==0 || pitch<=0 || height<20) return;
        double center=width*.5, bottom=height-3;
        var dpi=VisualTreeHelper.GetDpi(this);
        double pixel=1/dpi.DpiScaleX;
        double pixelX(double x)=>Math.Round(x*dpi.DpiScaleX)/dpi.DpiScaleX;
        // A stationary focus window; numerals and their graduated tape slide beneath it.
        double pill=Math.Min(pitch-4,Circular?42:28);
        if(pill>0) dc.DrawRoundedRectangle(Well,null,new Rect(center-pill*.5,2,pill,height-14),5,5);
        const int subdivisions=4;
        double left=Position-VisibleStops*.5,right=Position+VisibleStops*.5;
        int first=(int)Math.Ceiling(left*subdivisions),last=(int)Math.Floor(right*subdivisions);
        if(!Circular) { first=Math.Max(0,first); last=Math.Min((Children.Count-1)*subdivisions,last); }
        for(int j=first;j<=last;j++)
        {
            bool major=j%subdivisions==0;
            double x=center+(j/(double)subdivisions-Position)*pitch;
            if(x<2 || x>width-2) continue;
            double h=major?6:3;
            dc.DrawRectangle(major?Major:Minor,null,new Rect(pixelX(x-pixel*.5),bottom-h,pixel,h));
        }
        var mark=TryFindResource("Green") as Brush ?? Brushes.MediumSpringGreen;
        dc.DrawRoundedRectangle(mark,null,new Rect(pixelX(center-1),bottom-8,2,8),1,1);
    }

    void Select(int index)
    {
        int i=Index(index);
        var stop=(RadioButton)Children[i];
        stop.Focus();
        if(stop.IsChecked==true) Snap(i,true);
        else stop.IsChecked=true;
    }

    internal void Step(int delta)
    {
        if(!IsMouseCaptured && Children.Count>0) Select(selected+delta);
    }

    internal void StartDrag(double x)
    {
        if(Pitch<=0 || Children.Count==0) return;
        startX=x;
        startPosition=Position;
        dragging=false;
        if(CaptureMouse()) Move(startPosition,false);
    }

    internal void Drag(double x)
    {
        if(!dragging && Math.Abs(x-startX)<SystemParameters.MinimumHorizontalDragDistance) return;
        dragging=true;
        double p=startPosition+(startX-x)/Pitch;
        Move(Circular?p:Math.Clamp(p,0,Children.Count-1),false);
    }

    internal void EndDrag(double x)
    {
        if(!IsMouseCaptured) return;
        int target=(int)Math.Floor(.5+(dragging?Position:startPosition+(x-ActualWidth/2)/Pitch));
        committing=true;
        try { ReleaseMouseCapture(); Select(target); }
        finally { committing=false; }
    }
}
