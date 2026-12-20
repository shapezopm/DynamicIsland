using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using D = System.Drawing;
using static System.Math;

namespace DynamicIsland;

static class Optics
{
    // React maps are decoded once. The browser uses red and blue for X and Y.
    static readonly Lazy<int[][]> Maps=new(()=>Enumerable.Range(0,3).Select(i=>{
        using var stream=typeof(Optics).Assembly.GetManifestResourceStream("map"+i)!;
        using var source=new D.Bitmap(stream);
        using var scaled=new D.Bitmap(source,256,256);
        return Pixels(scaled);
    }).ToArray());
    static int[] Pixels(D.Bitmap bitmap)
    {
        var data=bitmap.LockBits(new D.Rectangle(0,0,bitmap.Width,bitmap.Height),D.Imaging.ImageLockMode.ReadOnly,D.Imaging.PixelFormat.Format32bppArgb);
        try{
            var result=new int[bitmap.Width*bitmap.Height];
            Marshal.Copy(data.Scan0,result,0,result.Length);
            return result;
        }finally{bitmap.UnlockBits(data);}
    }
    static void Blur(int[] input,int[] output,int lines,int count,int step,int stride,int radius)
    {
        int n=radius*2+1;
        for(int i=0;i<lines;i++){
            int start=i*stride,r=0,g=0,b=0;
            for(int j=-radius;j<count+radius;j++){
                int c=input[start+Clamp(j,0,count-1)*step];
                r+=c>>16&255;g+=c>>8&255;b+=c&255;
                if(j<radius)continue;
                output[start+(j-radius)*step]=(r/n<<16)|(g/n<<8)|b/n;
                c=input[start+Max(0,j-2*radius)*step];
                r-=c>>16&255;g-=c>>8&255;b-=c&255;
            }
        }
    }
    // A single screen-aligned texture supplies all panes, including areas revealed
    // between two captures while the island is expanding.
    internal sealed record Background(int[] Raw,int[] Pixels,int Width,int Height,BitmapSource Image);

    static BitmapSource Freeze(int[] pixels,int w,int h)
    {
        var result=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,pixels,w*4);
        result.Freeze();
        return result;
    }

    // A wide blur removes high frequencies. Keep geometry and text at display resolution.
    public static int SampleStep(double blur)=>blur>=12?4:blur>=8?3:blur>=4?2:1;

    public static Background Capture(Rect screen,double[] a,DpiScale dpi,Background? previous)
    {
        int step=SampleStep(a[4]);
        int W=(int)Round(screen.Width/dpi.DpiScaleX/step),H=(int)Round(screen.Height/dpi.DpiScaleY/step);
        using var capture=new D.Bitmap((int)screen.Width,(int)screen.Height);
        using(var graphics=D.Graphics.FromImage(capture))
            graphics.CopyFromScreen((int)screen.X,(int)screen.Y,0,0,capture.Size);
        using var scaled=capture.Width==W && capture.Height==H ? null : new D.Bitmap(capture,W,H);
        var raw=Pixels(scaled??capture);
        if(previous!=null && previous.Width==W && previous.Height==H && raw.AsSpan().SequenceEqual(previous.Raw))
            return previous;
        var src=a[4]>0?(int[])raw.Clone():raw;
        if(a[4]>0){
            int radius=Max(1,(int)Round((a[4]*.65+.5)/step-.5));
            var original=a[4]<1?(int[])src.Clone():null;
            var temp=new int[src.Length];
            for(int i=0;i<3;i++){
                Blur(src,temp,H,W,1,W,radius);
                Blur(temp,src,W,H,W,1,radius);
            }
            if(original!=null)for(int i=0;i<src.Length;i++){
                int Mix(int shift)=>(int)(((original[i]>>shift)&255)*(1-a[4])+((src[i]>>shift)&255)*a[4]);
                src[i]=Mix(16)<<16|Mix(8)<<8|Mix(0);
            }
        }
        var flat=new int[src.Length];
        double tint=a[8]*.01,bright=a[7]*.01*(1-a[22]*.005);
        for(int i=0;i<src.Length;i++){
            int c=src[i],red=c>>16&255,green=c>>8&255,blue=c&255;
            double lum=.213*red+.715*green+.072*blue;
            int Tone(int channel,double color)=>(int)Clamp((lum+(channel-lum)*a[6]*.01)*bright*(1-tint)+color*tint,0,255);
            flat[i]=Tone(red,a[9])<<16|Tone(green,a[10])<<8|Tone(blue,a[11]);
        }
        return new Background(raw,src,W,H,Freeze(flat,W,H));
    }

    public static BitmapSource Make(Background bg, Rect box,double[] a)
    {
        int w=Max(1,(int)Round(box.Width)),h=Max(1,(int)Round(box.Height));
        int mode=(int)a[0],W=bg.Width,H=bg.Height;
        var src=bg.Pixels;
        var dst=new int[w*h];
        int step=SampleStep(a[4]);
        var map=mode<3?Maps.Value[mode]:null;
        double rx=w*.5,ry=h*.5,r=Min(a[15]/step,Min(rx,ry)),edge=Max(1,Min(w,h)*a[3]*.01);
        double angle=a[13]*PI/180,lightX=Cos(angle),lightY=Sin(angle);
        double strength=(a[1]-a[2])/(mode==7?1:step),tint=a[8]*.01;
        int Sample(double x,double y)=>src[Clamp((int)Round(y+box.Y),0,H-1)*W+Clamp((int)Round(x+box.X),0,W-1)];
        Parallel.For(0,h,new ParallelOptions{MaxDegreeOfParallelism=4},y=>{
            for(int x=0;x<w;x++){
                double u=x+.5-rx,v=y+.5-ry;
                double qx=Abs(u)-rx+r+a[23]/step,qy=Abs(v)-ry+r+a[23]/step;
                double nx=Max(0,qx),ny=Max(0,qy),len=Sqrt(nx*nx+ny*ny);
                double depth=Max(0,r-len-Min(0,Max(qx,qy)));
                if(len<.001){nx=qx>qy?1:0;ny=1-nx;len=1;}
                nx*=Sign(u)/len;ny*=Sign(v)/len;
                double radial=Max(.001,Sqrt(u*u+v*v)),t=Max(0,1-depth/edge);
                double curve=1-Sqrt(Max(0,1-t*t)),dx,dy;
                if(map!=null){
                    int color=map[(int)(y*256.0/h)*256+(int)(x*256.0/w)];
                    dx=(.5-(color>>16&255)/255d)*strength*t;
                    dy=(.5-(color&255)/255d)*strength*t;
                }else if(mode==3){
                    double s=t*t*(3-2*t);
                    dx=-u/rx*s*s*(3-2*s)*strength*.5;
                    dy=-v/ry*s*s*(3-2*s)*strength*.5;
                }else if(mode==4){
                    double k=-curve*strength*a[16]*.01/radial;
                    dx=u*k;dy=v*k;
                }else if(mode==7){
                    double gx=nx+a[17]*.01*u/radial,gy=ny+a[17]*.01*v/radial;
                    double k=curve*strength*.01*Min(w,h)/Max(.001,Sqrt(gx*gx+gy*gy));
                    dx=gx*k;dy=gy*k;
                }else{dx=-nx*strength*t*t;dy=-ny*strength*t*t;}
                // Keep the strip pinned to the screen edge optically stationary.
                // Blend into the lens below the compact header, without a seam.
                double ramp=Clamp(((y+.5)*step-26)/16,0,1);
                double lens=ramp*ramp*(3-2*ramp);
                dx*=lens;
                dy*=lens;
                double px=x+dx,py=y+dy;
                double split=mode==7?a[5]*.1*u*v/(rx*ry):a[5]*.05;
                double sx=dx*split,sy=dy*split;
                int mid=Sample(px,py);
                double red=Sample(px+sx,py+sy)>>16&255,green=mid>>8&255,blue=Sample(px-sx,py-sy)&255;
                if(mode==7&&split!=0){
                    for(int i=1;i<=2;i++){
                        double xx=sx*i/3,yy=sy*i/3;
                        int plus=Sample(px+xx,py+yy),minus=Sample(px-xx,py-yy);
                        red+=plus>>16&255;blue+=minus&255;green+=(plus>>8&255)+(minus>>8&255);
                    }
                    red/=3;blue/=3;green/=5;
                }
                double lum=.213*red+.715*green+.072*blue;
                double bright=a[7]*.01*(1-a[22]*.005);
                double glare=Max(0,1-depth*step/3)*Abs(nx*lightX+ny*lightY)*a[12]*1.3;
                int Channel(double c,double tone)=>(int)Clamp((lum+(c-lum)*a[6]*.01)*bright*(1-tint)+tone*tint+glare,0,255);
                dst[y*w+x]=Channel(red,a[9])<<16|Channel(green,a[10])<<8|Channel(blue,a[11]);
            }
        });
        return Freeze(dst,w,h);
    }
}
