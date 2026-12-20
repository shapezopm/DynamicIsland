using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland;

// Rasterize once. Only the straight strips stretch during a morph.
public sealed class LiveShadow : FrameworkElement
{
    const int Reach = 36, Corner = 32, Half = Reach + Corner, Side = 2*Half+1;
    static readonly BitmapSource[,] Parts = MakeParts();
    Rect _pill;
    double _radius;

    static BitmapSource[,] MakeParts()
    {
        byte[] pixels = new byte[Side*Side*4];
        for (int y=0; y<Side; y++)
        for (int x=0; x<Side; x++)
        {
            double dx = x-Half, dy = y-Half;
            double distance = Math.Sqrt(dx*dx+dy*dy)-Corner;
            double alpha = .58 / (1 + Math.Exp(distance / 7.3));
            pixels[(y*Side+x)*4+3] = (byte)Math.Round(255*alpha);
        }
        var image = BitmapSource.Create(Side,Side,96,96,PixelFormats.Pbgra32,null,pixels,Side*4);
        image.Freeze();
        var parts = new BitmapSource[3,3];
        for (int y=0; y<3; y++)
        for (int x=0; x<3; x++)
        {
            var part = new CroppedBitmap(image,new Int32Rect(x==0 ? 0 : Half+x-1, y==0 ? 0 : Half+y-1,
                x==1 ? 1 : Half, y==1 ? 1 : Half));
            part.Freeze();
            parts[x,y] = part;
        }
        return parts;
    }

    internal void Fit(Rect pill, double radius)
    {
        if (_pill == pill && _radius == radius) return;
        _pill = pill;
        _radius = radius;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_pill.IsEmpty || _pill.Width <= 0 || _pill.Height <= 0) return;
        double r = Math.Min(_radius,Math.Min(_pill.Width,_pill.Height)/2);
        double reach = Reach*r/Corner;
        Span<double> xs = stackalloc double[] { _pill.Left-reach, _pill.Left+r, _pill.Right-r, _pill.Right+reach };
        Span<double> ys = stackalloc double[] { _pill.Top-reach, _pill.Top+r, _pill.Bottom-r, _pill.Bottom+reach };
        for (int y=0; y<3; y++)
        for (int x=0; x<3; x++)
        {
            if (x==1 && y==1 || xs[x+1]<=xs[x] || ys[y+1]<=ys[y]) continue;
            dc.DrawImage(Parts[x,y],new Rect(xs[x],ys[y]+7,xs[x+1]-xs[x],ys[y+1]-ys[y]));
        }
    }
}

public partial class MainWindow
{
    void UpdateMiniProgress()
    {
        double p = _media.Progress;
        MiniProgressScale.ScaleX = Settings.MiniProgress && _media.Duration > TimeSpan.Zero && double.IsFinite(p)
            ? Math.Clamp(p,0,1) : 0;
    }
}
