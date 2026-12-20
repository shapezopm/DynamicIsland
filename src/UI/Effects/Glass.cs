using System.Numerics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace DynamicIsland;

sealed class Glass
{
    sealed class Pane
    {
        public readonly SpriteVisual Visual;
        readonly CompositionBrush normal;
        readonly CompositionRoundedRectangleGeometry _outline;
        bool _visible;
        Vector3 _offset;
        Vector2 _size, _cornerRadius;

        public Pane(Compositor compositor, CompositionBrush backdrop)
        {
            _outline = compositor.CreateRoundedRectangleGeometry();
            Visual = compositor.CreateSpriteVisual();
            Visual.Brush = normal = backdrop;
            Visual.Clip = compositor.CreateGeometricClip(_outline);
            Visual.IsVisible = false;
        }

        CompositionSurfaceBrush? _surfaceBrush;
        public void SetSurface(Compositor compositor,ICompositionSurface? surface)
        {
            var old=_surfaceBrush;
            _surfaceBrush=null;
            if(surface==null) Visual.Brush=normal;
            else{
                var brush=compositor.CreateSurfaceBrush(surface);
                brush.Stretch=CompositionStretch.None;
                brush.HorizontalAlignmentRatio=brush.VerticalAlignmentRatio=0;
                brush.Offset=new Vector2(-_offset.X,-_offset.Y);
                Visual.Brush=_surfaceBrush=brush;
            }
            old?.Dispose();
        }

        public void Fit((Rect Box, double Radius) part, Matrix toPixels)
        {
            bool visible = !part.Box.IsEmpty;
            if (_visible != visible) Visual.IsVisible = _visible = visible;
            if (!visible) return;
            Point from = toPixels.Transform(part.Box.TopLeft), to = toPixels.Transform(part.Box.BottomRight);
            Vector3 offset = new((float)from.X, (float)from.Y, 0);
            Vector2 size = new((float)(to.X - from.X), (float)(to.Y - from.Y));
            Vector2 cornerRadius = new((float)(part.Radius * toPixels.M11), (float)(part.Radius * toPixels.M22));
            if (_offset != offset){
                Visual.Offset = _offset = offset;
                if(_surfaceBrush is {} brush)brush.Offset=new Vector2(-offset.X,-offset.Y);
            }
            if (_size != size)
            {
                Visual.Size = _outline.Size = size;
                _size = size;
            }
            if (_cornerRadius != cornerRadius) _outline.CornerRadius = _cornerRadius = cornerRadius;
        }
    }

    readonly Window _over;
    Compositor? _compositor;
    DesktopWindowTarget? _target;
    IntPtr _hwnd;
    Pane? _pill, _bubble, _oppositeBubble, _clockRail;

    public Glass(Window over) => _over = over;

    public bool IsOn => _target != null;

    public IntPtr Handle => _hwnd;

    public void Show()
    {
        if (_target != null) return;
        try
        {
            Native.EnsureDispatcherQueue();
            _hwnd = Native.CreateBackdropWindow();
            _compositor = new Compositor();
            _target = DesktopComposition.TargetFor(_compositor, _hwnd);

            var backdrop = _compositor.CreateHostBackdropBrush();
            Windows.UI.Composition.ContainerVisual root = _compositor.CreateContainerVisual();
            root.RelativeSizeAdjustment = Vector2.One;
            _pill = new Pane(_compositor, backdrop);
            _bubble = new Pane(_compositor, backdrop);
            _oppositeBubble = new Pane(_compositor, backdrop);
            _clockRail = new Pane(_compositor, backdrop);
            root.Children.InsertAtTop(_clockRail.Visual);
            root.Children.InsertAtTop(_oppositeBubble.Visual);
            root.Children.InsertAtTop(_pill.Visual);
            root.Children.InsertAtTop(_bubble.Visual);
            _target.Root = root;
            Place();
            App.Log("island glass: Windows Composition backdrop active");
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Hide();
        }
    }

    GpuGlass? gpu;
    Point gpuOrigin;
    double gpuDpi, gpuBlur;
    Rect lastGlassBounds=Rect.Empty;
    internal int GpuFrames=>gpu?.Count??0;
    internal void Gpu(double? blur)
    {
        if(_compositor==null)return;
        if(blur==null){
            if(gpu==null)return;
            foreach(var pane in new[]{_pill,_bubble,_oppositeBubble,_clockRail})pane?.SetSurface(_compositor,null);
            gpu.Dispose();
            gpu=null;
            return;
        }
        gpuOrigin=_over.PointToScreen(new Point());
        gpuDpi=VisualTreeHelper.GetDpi(_over).DpiScaleY;
        gpuBlur=blur.Value;
        if(gpu!=null){
            gpu.Sigma=(float)(blur.Value*.73*VisualTreeHelper.GetDpi(_over).DpiScaleY);
            return;
        }
        try{
            gpu=new GpuGlass(_over,_hwnd){Failed=()=>{Gpu(null);GlassSession.NotifyFallback();}};
            gpu.Open(_over,_compositor,blur.Value);
            gpu.Fit(lastGlassBounds);
            foreach(var pane in new[]{_pill,_bubble,_oppositeBubble,_clockRail})pane?.SetSurface(_compositor,gpu.Surface);
        }catch(Exception ex){App.Log(ex);Gpu(null);GlassSession.NotifyFallback();}
    }

    public void Hide()
    {
        Gpu(null);
        _target?.Dispose();
        _compositor?.Dispose();
        if (_hwnd != IntPtr.Zero) Native.Destroy(_hwnd);
        _target = null;
        _compositor = null;
        _hwnd = IntPtr.Zero;
        _pill = _bubble = _oppositeBubble = _clockRail = null;
    }

    public void Place()
    {
        if (_hwnd != IntPtr.Zero) Native.PlaceBehind(_hwnd, new WindowInteropHelper(_over).Handle);
        if(gpu!=null && (gpuOrigin!=_over.PointToScreen(new Point()) || gpuDpi!=VisualTreeHelper.GetDpi(_over).DpiScaleY)){
            Gpu(null);
            Gpu(gpuBlur);
        }
    }

    public void Cut((Rect Box, double Radius) pill, (Rect Box, double Radius) bubble,
        (Rect Box, double Radius) oppositeBubble, (Rect Box, double Radius) clockRail, Matrix toPixels)
    {
        var bounds=Rect.Union(Rect.Union(pill.Box,bubble.Box),Rect.Union(oppositeBubble.Box,clockRail.Box));
        lastGlassBounds=Rect.Transform(bounds,toPixels);
        gpu?.Fit(lastGlassBounds);
        _pill?.Fit(pill, toPixels);
        _bubble?.Fit(bubble, toPixels);
        _oppositeBubble?.Fit(oppositeBubble, toPixels);
        _clockRail?.Fit(clockRail, toPixels);
    }
}
