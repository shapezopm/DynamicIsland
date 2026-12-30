using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

sealed partial class WindowProbe
{
    static void CheckPuffyArtwork(Action<bool,string> check)
    {
        static (byte[] px,BitmapSource bmp) Pixels(Glyph g, Brush brush,int n=32)
        {
            var dv=new DrawingVisual();
            using(var dc=dv.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(n/24d,n/24d));
                PuffyIconArt.Draw(dc,brush,g); dc.Pop();
            }
            var bmp=new RenderTargetBitmap(n,n,96,96,PixelFormats.Pbgra32);
            bmp.Render(dv); var px=new byte[n*n*4]; bmp.CopyPixels(px,n*4,0); return (px,bmp);
        }
        // LyricEffects is authored exclusively for the Animated sibling, never a Puffy Kind.
        var all=Enum.GetValues<Glyph>().Distinct().Where(g=>g!=Glyph.LyricEffects).ToArray();
        check(all.Length==70,"every distinct Island glyph has an assigned Puffy role");
        foreach(var g in all)
        {
            foreach(int n in new[]{16,22})
            {
                var (px,_)=Pixels(g,Brushes.White,n);
                int count=0;for(int i=3;i<px.Length;i+=4)if(px[i]>64)count++;
                check(count>=5&& count<n*n*.72,$"Puffy {g} visible, not a solid square at {n}px");
            }
        }
        var reds=Pixels(Glyph.Gear,Brushes.Red).px;
        check(Enumerable.Range(0,reds.Length/4).Any(i=>reds[4*i+2]>100)
            && Enumerable.Range(0,reds.Length/4).All(i=>reds[4*i]==0&&reds[4*i+1]==0),"original bitmap applied as alpha only, caller tint survives");
        var rec=Pixels(Glyph.Record,Brushes.Red).px;
        check(Enumerable.Range(0,rec.Length/4).Any(i=>rec[4*i+2]>100)
            && Enumerable.Range(0,rec.Length/4).All(i=>rec[4*i]==0&&rec[4*i+1]==0),"authored recording outline also honors caller tint");
        int Ink(Glyph g)=>Pixels(g,Brushes.White,64).px.Where((b,i)=>i%4==3).Sum(x=>(int)x);
        check(Ink(Glyph.Quiet)<Ink(Glyph.Mid)&&Ink(Glyph.Mid)<Ink(Glyph.Loud),"original sound arcs increase across all three volume states");
        var q=Pixels(Glyph.Quiet,Brushes.White,64).px;var loud=Pixels(Glyph.Loud,Brushes.White,64).px;
        check(Enumerable.Range(0,64*64).Where(i=>i%64<44).All(i=>q[i*4+3]==loud[i*4+3]),"speaker body never jitters between volume levels");
        foreach(var pair in new[]{(Glyph.Wifi,Glyph.Offline),(Glyph.Vpn,Glyph.VpnOff),(Glyph.DiscordBrand,Glyph.Gear),(Glyph.CloudSun,Glyph.CloudMoon)})
            check(!Pixels(pair.Item1,Brushes.White).px.SequenceEqual(Pixels(pair.Item2,Brushes.White).px),"distinct new-pack state "+pair.Item1+" / "+pair.Item2);
        // At archive-native resolution all alpha-mask coverage reproduces the actual PNG.
        var alpha=Pixels(Glyph.Gear,Brushes.White,64).px;
        using var stream=typeof(Icon).Assembly.GetManifestResourceStream("Puffy/1000691012.png")!;
        var img=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
        var converted=new FormatConvertedBitmap(img,PixelFormats.Pbgra32,null,0);
        var refPx=new byte[64*64*4]; converted.CopyPixels(refPx,64*4,0);
        int error=Enumerable.Range(0,64*64).Sum(i=>Math.Abs(refPx[4*i+3]-alpha[4*i+3]));
        check(error/(64d*64)<2,"Puffy gear faithfully reproduces source alpha (MAE="+(error/4096d).ToString("F2")+")");
        CheckPuffyScopedRoles(check);
        if(!Environment.GetCommandLineArgs().Contains("--capture-icon-packs")) return;
        int w=8*88,h=((all.Length+7)/8)*64;
        var board=new DrawingVisual();
        using(var dc=board.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(25,25,28)),null,new Rect(0,0,w,h));
            for(int i=0;i<all.Length;i++)
            {
                double x=(i%8)*88,y=(i/8)*64;
                dc.PushTransform(new TranslateTransform(x+30,y+6));dc.PushTransform(new ScaleTransform(28d/24,28d/24));
                PuffyIconArt.Draw(dc,Brushes.White,all[i]);dc.Pop();dc.Pop();
                var label=new FormattedText(all[i].ToString(),System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"),10.5,new SolidColorBrush(Color.FromRgb(195,195,203)),1);
                dc.DrawText(label,new Point(x+(88-label.Width)/2,y+40));
            }
        }
        var b=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);b.Render(board);
        var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(b));
        string dir=Path.Combine(Environment.CurrentDirectory,"out","IconPacksQA");Directory.CreateDirectory(dir);
        using var file=File.Create(Path.Combine(dir,"puffy-glyphs.png"));encoder.Save(file);
    }
}
