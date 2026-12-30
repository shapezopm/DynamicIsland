using DynamicIsland;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class GooCoreProbe
{
    static readonly Action<Goo,DrawingContext> Render=typeof(Goo).GetMethod("OnRender",BindingFlags.Instance|BindingFlags.NonPublic)!.CreateDelegate<Action<Goo,DrawingContext>>();
    static Geometry? outline;
    static Rect last=Rect.Empty;
    static double lastR;
    static void Set(Goo goo,int layout,int step, bool morph,bool opacity=false)
    {
        double w=morph ? 118+220*(Math.Sin(step*Math.PI/29)+1)/2 : layout==0 ? 118:246;
        double h=morph ? 34+110*(Math.Sin(step*Math.PI/29)+1)/2 : layout==0 ? 34:80;
        double r=layout==6?0:Math.Min(32,h/2);
        Rect pill=new(180-w/2,110,w,h);
        if(last!=pill || lastR!=r){outline=Squircle.Of(pill,r);last=pill;lastR=r;}
        Rect c=Rect.Empty,b=Rect.Empty,v=Rect.Empty;
        if(layout>=2){c=new(pill.Left-54,110,44,34);b=new(pill.Right+((layout==3)?-15:layout==4?1:12),110,34,34);}
        if(layout==3||layout==4) v=new(pill.Left-21,110,32,34);
        double alpha=opacity?.12+.84*((step%41)/40d):.73;
        goo.SetShape(pill,r,b,v,alpha,layout==2||layout==5,c,alpha,outline);
    }
    static void Rim(Goo goo,int mode) {
        Geometry? mask=null;
        if(mode==2){ mask=new RectangleGeometry(new Rect(0,0,221,400));mask.Freeze();}
        goo.SetHolidayRims(mode==1,mask);
    }
    public static int Run()
    {
        System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        var g=new Goo();
        using var sums=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int count=0;
        var flash=typeof(Goo).GetField("_flash",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(g)!;
        foreach(var n in new[]{"Edge","Mist"}) {
            var brush=(SolidColorBrush)flash.GetType().GetField(n)!.GetValue(flash)!;
            brush.Color=Colors.OrangeRed;brush.Opacity=n=="Edge"?.7:.13;
        }
        for(int i=0;i<175;i++){
            int m=i%4;Settings.GuideGlass=m;
            g.Thin(m!=0,TimeSpan.Zero,()=>{});
            // No wall-clock-driven flash or brush animations in reference images.
            var brush=(SolidColorBrush)typeof(Goo).GetField("_fill",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(g)!;
            brush.BeginAnimation(SolidColorBrush.ColorProperty,null);
            brush.Color=m==3?GlassSession.TransparentColor:m==2?Color.FromArgb(154,12,13,16):m==1?Color.FromArgb(153,0,0,0):Colors.Black;
            g.Refract(Colors.Aqua);
            typeof(Goo).GetField("_flashing",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(g,i%3==1);
            Rim(g,(i/7)%3);
            if(i<105) Set(g,i%7,i*5,i%2==1,true); else Set(g,((i-105)/10)%7,i,false,true);
            double scale=new double[]{.85,1,1.15,1.3}[i%4];
            var dv=new DrawingVisual();
            using(var dc=dv.RenderOpen()){
                dc.DrawRectangle(Brushes.SlateGray,null,new Rect(0,0,552,550));
                dc.PushTransform(new TranslateTransform(276,275));
                dc.PushTransform(new RotateTransform(90*(i%4)));
                dc.PushTransform(new ScaleTransform(scale,scale));
                dc.PushTransform(new TranslateTransform(-180,-170));Render(g,dc);
                dc.Pop();dc.Pop();dc.Pop();dc.Pop();
            }
            var bmp=new RenderTargetBitmap(552,550,96,96,PixelFormats.Pbgra32);bmp.Render(dv);
            var pixels=new byte[552*550*4];bmp.CopyPixels(pixels,552*4,0);sums.AppendData(pixels);count++;
        }
        Console.WriteLine("SHA "+Convert.ToHexString(sums.GetHashAndReset())+" frames="+count);
        Settings.GuideGlass=0;
        Bench("compact-stable",0,false,0);Bench("detached-opacity",2,false,0);Bench("merged-stable",4,false,0);Bench("compact-morph",1,true,0);Bench("merged-morph",4,true,0);Bench("winter-full-morph",2,true,1);Bench("winter-full-merged",4,true,1);
        static void Bench(string name,int layout,bool moving,int rim){
            var g=new Goo();Rim(g,rim);var v=new DrawingVisual();
            const int n=300;
            var times=new List<double>();var bytes=new List<double>();
            for(int k=0;k<8;k++){
                var alloc=GC.GetAllocatedBytesForCurrentThread();var t=Stopwatch.GetTimestamp();
                for(int i=0;i<n;i++){Set(g,layout,i,moving,!moving);using var dc=v.RenderOpen();Render(g,dc);}
                var elapsed=Stopwatch.GetElapsedTime(t).TotalMicroseconds/n;
                var a=(GC.GetAllocatedBytesForCurrentThread()-alloc)/(double)n;
                if(k>1){times.Add(elapsed);bytes.Add(a);}
            }
            times.Sort();bytes.Sort();Console.WriteLine($"METRIC {name} microseconds={times[times.Count/2]:F2} managed-bytes={bytes[bytes.Count/2]:F0}");
        }
        return 0;
    }
}