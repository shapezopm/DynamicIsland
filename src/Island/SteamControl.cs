using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland;

// Steam's CEF downloads page does not expose InvokePattern. Only act on a
// matching library logo AND the expected play/pause glyph in the header.
static class SteamControl
{
    internal static volatile int Revision;
    [DllImport("user32")] static extern nint FindWindow(string cls,string title);
    [DllImport("user32")] static extern nint WindowFromPoint(long pt);
    [DllImport("user32")] static extern bool ClientToScreen(nint h,ref long pt);
    [DllImport("user32")] static extern bool ScreenToClient(nint h,ref long pt);
    [DllImport("user32")] static extern nint GetAncestor(nint h,uint flags);
    [DllImport("user32")] static extern int GetClassName(nint h,System.Text.StringBuilder name,int length);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h,out int pid);
    [DllImport("user32")] static extern bool GetClientRect(nint h,out Rect r);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,W,H; }
    [DllImport("user32")] static extern bool PostMessage(nint h,int msg,nint wp,nint lp);
    [DllImport("user32")] static extern nint GetDC(nint h);
    [DllImport("user32")] static extern int ReleaseDC(nint h,nint dc);
    [DllImport("user32")] static extern bool PrintWindow(nint h,nint dc,uint flags);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] static extern nint CreateCompatibleBitmap(nint dc,int w,int h);
    [DllImport("gdi32")] static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32")] static extern int GetBitmapBits(nint bmp,int size,[Out] byte[] data);
    [DllImport("gdi32")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);

    static bool Capture(nint h,int w,int height,byte[] pixels)
    {
        var dc=GetDC(h);
        if(dc==0) return false;
        var mem=CreateCompatibleDC(dc);
        var bmp=CreateCompatibleBitmap(dc,w,height);
        var old=SelectObject(mem,bmp);
        try {
            return old!=0 && PrintWindow(h,mem,3) && GetBitmapBits(bmp,pixels.Length,pixels)==pixels.Length;
        } finally {
            SelectObject(mem,old); DeleteObject(bmp); DeleteDC(mem); ReleaseDC(h,dc);
        }
    }

    static (int X,int Y,bool Play)? Detect(byte[] p,int w,int height,BitmapSource logo)
    {

        bool Blue(int i)=>p[i]>190 && p[i+1]>80 && p[i+2]<65 && p[i]-p[i+1]>55;
        bool White(int i)=>Math.Min(p[i],Math.Min(p[i+1],p[i+2]))>210;
        for(int size=32;size<=84;size++)
        {
            int x=w-(int)Math.Round(size*7d/6,MidpointRounding.AwayFromZero), left=x-size/2;
            for(int y=(int)(6.85*size)-9;y<=Math.Min(height-size,6.85*size+9);y++)
            {
                int row=4*(w*y+left);
                if(!Blue(row+12) || !Blue(row+4*(size-4)) || Blue(row-4) || Blue(row+4*size)) continue;
                bool play=White(row+4*(size/2));
                bool valid=true;
                for(int j=2;j<size-2;j++)
                {
                    double d=Math.Abs(j-size/2)/(double)size;
                    int k=row+4*j;
                    bool background=d>.21 || (!play && d<.04);
                    bool glyph=d<.135 && (play || d>.075);
                    valid=background ? Blue(k) : glyph ? White(k) : p[k]>190 && p[k+1]>80;
                    if(!valid) break;
                }

                if(!valid || !Blue(row+4*(size/5+w*(size/3))) || !Blue(row+4*(size/5-w*(size/3)))) continue;
                // Locate vertical center independently of header padding.
                int top=y;
                while(top>y-size && Blue(4*(top*w+left+4))) top--;
                int cy=top+1+size/2;
                if(Math.Abs(cy-y)>1) continue;
                int lw=(int)Math.Round(size*480d/45), lh=(int)Math.Round(lw*(double)logo.PixelHeight/logo.PixelWidth);
                int ox=(int)Math.Round(size*24d/45), oy=cy-(int)Math.Round(size*85d/45)-lh/2;
                if(oy<0 || oy+lh>height || lw+ox>=left) continue;
                var data=new byte[logo.PixelWidth*logo.PixelHeight*4];
                logo.CopyPixels(data,logo.PixelWidth*4,0);
                int tested=0,good=0;
                for(int a=3;a<lw;a+=9)
                for(int b=3;b<lh;b+=5)
                {
                    int k=4*((int)((b+.5)*logo.PixelHeight/lh)*logo.PixelWidth+(int)((a+.5)*logo.PixelWidth/lw));
                    if(data[k+3]<246) continue;
                    tested++;
                    int pos=4*((oy+b)*w+ox+a);
                    if(Math.Abs(p[pos]-data[k])+Math.Abs(p[pos+1]-data[k+1])+Math.Abs(p[pos+2]-data[k+2])<85) good++;
                }
                if(tested>=60 && good>.82*tested) return (x,cy,play);
            }
        }
        return null;
    }

    internal static bool Run(LiveTask task)
    {
        if(task.AppId<=0 || task.SteamRoot==null) return false;
        var file=Path.Combine(task.SteamRoot,"appcache","librarycache",task.AppId.ToString(),"logo.png");
        Process.Start(new ProcessStartInfo("steam://open/downloads"){UseShellExecute=true})?.Dispose();
        if(!File.Exists(file)) return false;
        using var stream=File.OpenRead(file);
        var logo=new FormatConvertedBitmap(BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad),PixelFormats.Bgra32,null,0);
        bool sent=false;
        byte[] buffer=[];
        try {
            for(int attempt=0;attempt<10;attempt++)
            {
                Thread.Sleep(260);
                var h=FindWindow("SDL_app","Steam");
                if(h==0 || !GetClientRect(h,out var r) || r.W<780 || r.W>8192) continue;
                GetWindowThreadProcessId(h,out int pid);
                using var owner=Process.GetProcessById(pid);
                if(owner.ProcessName!="steamwebhelper" || owner.MainModule?.FileName.StartsWith(Path.GetFullPath(task.SteamRoot).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)!=true) return false;
                int height=Math.Min(700,r.H);
                if(buffer.Length!=4*r.W*height) buffer=new byte[4*r.W*height];
                if(!Capture(h,r.W,height,buffer) || Detect(buffer,r.W,height,logo) is not {} hit) continue;

                if(hit.Play!=task.Waiting) return sent;
                if(sent) continue;
                long pt=hit.X+((long)hit.Y<<32);
                if(!ClientToScreen(h,ref pt)) continue;
                var target=WindowFromPoint(pt);
                var name=new System.Text.StringBuilder(80);
                GetClassName(target,name,80);
                GetWindowThreadProcessId(target,out int childPid);
                if(childPid!=pid || GetAncestor(target,2)!=h || name.ToString()!="Chrome_RenderWidgetHostHWND" || !ScreenToClient(target,ref pt)) continue;
                int point=(int)pt+((int)(pt>>32)<<16);
                if(!PostMessage(target,512,0,point) || !PostMessage(target,513,1,point) || !PostMessage(target,514,0,point)) return false;
                sent=true;
            }
            return false;
        } finally {Interlocked.Increment(ref Revision);}
    }
}
