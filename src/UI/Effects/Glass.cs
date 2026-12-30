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

        bool _hostSized;
        // A host backdrop is sampled in the desktop target's coordinate space. Keep the
        // normal material host-sized and clip in target pixels, as upstream v1.31.1 does.
        // Rotated docks and GPU textures retain their original per-pane coordinate path.
        public void Fit((Rect Box, double Radius) part, Matrix toPixels)
        {
            bool visible = !part.Box.IsEmpty;
            if (_visible != visible) Visual.IsVisible = _visible = visible;
            if (!visible) return;
            double sx=Math.Sqrt(toPixels.M11*toPixels.M11+toPixels.M12*toPixels.M12);
            double sy=Math.Sqrt(toPixels.M21*toPixels.M21+toPixels.M22*toPixels.M22);
            float angle=(float)Math.Atan2(toPixels.M12,toPixels.M11);
            var from=toPixels.Transform(part.Box.TopLeft);
            Vector3 offset = new((float)from.X,(float)from.Y,0);
            Vector2 size = new((float)(part.Box.Width*sx),(float)(part.Box.Height*sy));
            Vector2 cornerRadius = new((float)(part.Radius*sx),(float)(part.Radius*sy));
            bool hostSized = _surfaceBrush == null && !Settings.TransparentGlass && !Settings.LiquidGlass
                && toPixels.M12 == 0 && toPixels.M21 == 0 && toPixels.M11 > 0 && toPixels.M22 > 0;
            if (hostSized)
            {
                if (!_hostSized) {
                    Visual.RelativeSizeAdjustment = Vector2.One; Visual.Size = Vector2.Zero;
                    Visual.Offset = Vector3.Zero; Visual.RotationAngle = 0; _hostSized = true;
                }
                var at = new Vector2(offset.X, offset.Y);
                if (_outline.Offset != at) _outline.Offset = at;
                if (_outline.Size != size) _outline.Size = size;
                if (_outline.CornerRadius != cornerRadius) _outline.CornerRadius = cornerRadius;
                return;
            }
            if (_hostSized)
            {
                Visual.RelativeSizeAdjustment = Vector2.Zero; _outline.Offset = Vector2.Zero;
                _offset = new Vector3(float.NaN); _size = _cornerRadius = new Vector2(float.NaN); _hostSized = false;
            }
            if (Visual.RotationAngle!=angle) Visual.RotationAngle=angle;
            if (_surfaceBrush is {} texture && (angle!=0 || texture.RotationAngle!=0))
            {
                texture.RotationAngle=-angle;
                texture.Offset=Vector2.Transform(new Vector2(-offset.X,-offset.Y),Matrix3x2.CreateRotation(-angle));
            }
            if (_offset != offset){
                Visual.Offset = _offset = offset;
                if(angle==0 && _surfaceBrush is {} brush)brush.Offset=new Vector2(-offset.X,-offset.Y);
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
    readonly Func<bool>? _frontContentVisible;
    bool _hasShape,_presented;
    Compositor? _compositor;
    DesktopWindowTarget? _target;
    IntPtr _hwnd;
    Pane? _pill, _bubble, _oppositeBubble, _clockRail;

    public Glass(Window over,Func<bool>? frontContentVisible=null)
    {
        _over = over;
        _frontContentVisible=frontContentVisible;
        _over.Closed += (_, _) => Hide();
        _over.IsVisibleChanged += (_, _) =>
        {
            if (_over.IsVisible) _over.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, (Action)Place);
            else SuspendPresentation();
        };
    }

    public bool IsOn => _target != null;

    public IntPtr Handle => _hwnd;

    internal async Task<bool> ConfirmCommitAsync(CancellationToken token)
    {
        var compositor = _compositor;
        if (compositor == null || _target == null) return false;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            await compositor.RequestCommitAsync().AsTask(limit.Token).WaitAsync(limit.Token);
            token.ThrowIfCancellationRequested();
            return ReferenceEquals(compositor, _compositor) && _target != null;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            App.Log("island glass: compositor commit timed out"); return false;
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            App.Log($"island glass: compositor commit failed: 0x{ex.HResult:X8} {ex.Message}"); return false;
        }
    }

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
            App.Log("island glass: Windows Composition backdrop attached");
        }
        catch (Exception ex)
        {
            App.Log($"island glass: attach failed: 0x{ex.HResult:X8} {ex.Message}");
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
        _hasShape=_presented=false;
        lastGlassBounds=Rect.Empty;
    }

    bool CanPresent => _hwnd!=IntPtr.Zero && _hasShape && _over.IsVisible && (_frontContentVisible?.Invoke() ?? true);

    void SuspendPresentation()
    {
        if(_hwnd!=IntPtr.Zero && _presented) Native.Hide(_hwnd);
        _presented=false;
    }

    // Called alongside existing shape frames and at the end of root opacity
    // transitions. Native show/hide only occurs on a visibility change; no
    // new polling, capture, or compositor allocation is needed.
    internal void SyncFrontVisibility()
    {
        if(!CanPresent) { SuspendPresentation(); return; }
        if(!_presented)
        {
            Native.PlaceBehind(_hwnd,new WindowInteropHelper(_over).Handle);
            _presented=true;
        }
    }

    public void Place()
    {
        // A queued layout callback cannot resurrect glass without its front
        // and a valid shape. Explicit moves still keep the helper in sync.
        if(!CanPresent) { SuspendPresentation(); return; }
        Native.PlaceBehind(_hwnd,new WindowInteropHelper(_over).Handle);
        _presented=true;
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
        var dpi=VisualTreeHelper.GetDpi(_over);
        // Fullscreen/edge hiding translates the composition beyond its native
        // client rect. A valid but entirely offscreen geometry should not keep
        // a separate visible backdrop HWND alive either.
        _hasShape=!lastGlassBounds.IsEmpty && lastGlassBounds.Width>0 && lastGlassBounds.Height>0 &&
            double.IsFinite(lastGlassBounds.X) && double.IsFinite(lastGlassBounds.Y) &&
            double.IsFinite(lastGlassBounds.Width) && double.IsFinite(lastGlassBounds.Height) &&
            lastGlassBounds.Right>0 && lastGlassBounds.Bottom>0 &&
            lastGlassBounds.Left<_over.ActualWidth*dpi.DpiScaleX &&
            lastGlassBounds.Top<_over.ActualHeight*dpi.DpiScaleY;
        SyncFrontVisibility();
    }
}
