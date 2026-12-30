using System.Runtime.InteropServices;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Windows.UI.Composition;
using WinRT;

namespace DynamicIsland;

sealed class GpuGlass : IDisposable
{
    [ComImport,Guid("25297D5C-3AD4-4C9C-B5CF-E36A38512330"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICompositorInterop
    {
        void CreateCompositionSurfaceForHandle(IntPtr handle,out IntPtr result);
        void CreateCompositionSurfaceForSwapChain(IntPtr swap,out IntPtr result);
    }

    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
    delegate int Start(IntPtr hwnd,int width,int height,float sigma,out IntPtr instance,out IntPtr swap);
    delegate int Frames(IntPtr instance,float sigma);
    delegate void Region(IntPtr instance,ulong bounds);
    Region? region;
    ulong packed;
    internal void Fit(Rect r)
    {
        if(r.IsEmpty || instance==0)return;
        static ulong Coord(double v)=>(ulong)Math.Clamp(Math.Round(v),0,65535);
        ulong next=Coord(r.Left)|(Coord(r.Top)<<16)|(Coord(r.Right)<<32)|(Coord(r.Bottom)<<48);
        if(next!=packed)region!(instance,packed=next);
    }
    delegate void Stop(IntPtr instance);
    readonly IntPtr front,back;
    IntPtr lib,instance;
    Frames? frames;
    Stop? stop;
    readonly DispatcherTimer watch=new(){Interval=TimeSpan.FromMilliseconds(500)};
    public ICompositionSurface? Surface {get; private set;}
    float sigma;
    public float Sigma {
        get=>sigma;
        set{
            sigma=value;
            if(instance!=0)frames!(instance,value);
        }
    }
    public Action? Failed;
    int empty;
    public int Count=>instance==0?0:frames!(instance,Sigma);
    public GpuGlass(Window window,IntPtr backdrop)
    {
        front=new WindowInteropHelper(window).Handle;
        back=backdrop;
        watch.Tick+=(_,_)=>{
            int count=Count;
            if(count<0 || (count==0 && ++empty>3)){
                App.Log($"glass GPU stopped {count:X8}");
                Failed?.Invoke();
            }
        };
    }
    public void Open(Window window,Compositor compositor,double blur)
    {
        var path=Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!,"GlassLab","GlassGpu.dll");
        lib=NativeLibrary.Load(path);
        T Export<T>(string name) where T:Delegate=>Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(lib,name));
        region=Export<Region>("GlassRegion");
        frames=Export<Frames>("GlassFrames");
        stop=Export<Stop>("StopGlass");
        if(!SetWindowDisplayAffinity(front,0x11)||!SetWindowDisplayAffinity(back,0x11))
            throw new InvalidOperationException("GPU backdrop capture exclusion failed");
        var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(window);
        Sigma=(float)(blur*.73*dpi.DpiScaleY);
        int height=(int)Math.Ceiling(Math.Max(window.ActualHeight,MainWindow.BufferHeight(622,Math.Max(1,Settings.Scale/100d)))*dpi.DpiScaleY);
        int width=(int)Math.Ceiling(window.ActualWidth*dpi.DpiScaleX);
        int hr=Export<Start>("StartGlass")(front,width,height,Sigma,out instance,out var swap);
        Marshal.ThrowExceptionForHR(hr);
        try{
            compositor.As<ICompositorInterop>().CreateCompositionSurfaceForSwapChain(swap,out var raw);
            try{Surface=MarshalInterface<ICompositionSurface>.FromAbi(raw);}
            finally{Marshal.Release(raw);}
        }finally{Marshal.Release(swap);}
        watch.Start();
        App.Log($"glass GPU display adapter DXGI {width}x{height}");
    }
    public void Dispose()
    {
        watch.Stop();
        if(instance!=0){stop!(instance);instance=0;}
        Surface=null;
        if(lib!=0){NativeLibrary.Free(lib);lib=0;}
        SetWindowDisplayAffinity(front,0);
        SetWindowDisplayAffinity(back,0);
    }
}
