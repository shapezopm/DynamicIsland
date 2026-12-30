using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

// Hand-authored simplified coastlines. Orthographic projection makes land
// disappear at the horizon rather than rotating a flat map or the outer ring.
internal static class LanguageGlobeArt
{
    const int Frames = 180;
    const double Radius = 9.05;
    const double Rad = Math.PI / 180;
    static readonly Point Centre = new(12, 12);
    // Longitude, latitude; deliberately simplified for 16–20 DIP row icons.
    static readonly Point[][] Land =
    [
        // North America and Central America
        [new(-168,66),new(-145,71),new(-124,57),new(-110,70),new(-87,72),new(-61,60),new(-59,49),new(-76,44),new(-82,30),new(-97,20),new(-87,15),new(-78,8),new(-87,8),new(-103,22),new(-118,33),new(-129,52),new(-148,59)],
        // Greenland
        [new(-73,72),new(-54,83),new(-20,80),new(-19,67),new(-43,59),new(-53,65)],
        // South America
        [new(-81,10),new(-68,12),new(-52,6),new(-35,-6),new(-43,-23),new(-55,-35),new(-68,-55),new(-76,-37),new(-74,-20),new(-81,-4)],
        // Europe and Asia, with Arabian and Indian peninsulas
        [new(-10,36),new(-11,46),new(4,51),new(13,57),new(8,70),new(27,72),new(42,59),new(70,73),new(103,77),new(133,72),new(159,64),new(178,67),new(190,60),new(155,49),new(141,35),new(125,40),new(117,23),new(106,14),new(101,2),new(94,8),new(88,22),new(78,8),new(71,21),new(58,26),new(49,12),new(40,18),new(36,29),new(25,36),new(16,45),new(11,38),new(1,43)],
        // Africa
        [new(-17,15),new(-10,31),new(6,37),new(30,31),new(35,21),new(51,11),new(42,2),new(39,-17),new(28,-34),new(16,-34),new(10,-16),new(5,3),new(-8,5)],
        // Australia and Madagascar
        [new(113,-22),new(121,-15),new(135,-12),new(144,-20),new(153,-26),new(146,-40),new(130,-34),new(115,-35)],
        [new(46,-13),new(50,-17),new(47,-26),new(43,-23)],
        // Island Southeast Asia / New Guinea
        [new(96,5),new(110,-2),new(119,-5),new(135,-3),new(150,-7),new(141,-10),new(119,-10),new(107,-7)],
    ];
    // Frozen geometry, shared by every row / pack. One finite gesture uses the
    // normal Island FrameLoop, not another timer or a new raster asset.
    static readonly Lazy<Geometry[]> Maps = new(() => Enumerable.Range(0,Frames).Select(Build).ToArray());
    static readonly ConditionalWeakTable<Brush,Pen> Pens = new(), PuffyPens = new();
    static Pen Ring(Brush ink,double width)
    {
        var p=new Pen(ink,width);
        if(ink.IsFrozen)p.Freeze();
        return p;
    }
    internal static void Draw(DrawingContext dc,Brush ink,double seconds,bool puffy=false)
    {
        double t=Math.Clamp(seconds/OriginalIconArt.Duration,0,1);
        // Same start/end pose, smooth acceleration and deceleration.
        t=t*t*(3-2*t);
        int frame=(int)Math.Round(t*Frames)%Frames;
        dc.DrawGeometry(ink,null,Maps.Value[frame]);
        dc.DrawEllipse(null,puffy?PuffyPens.GetValue(ink,b=>Ring(b,1.5)):Pens.GetValue(ink,b=>Ring(b,1.8)),Centre,10,10);
    }

    static Geometry Build(int frame)
    {
        double meridian=12+360d*frame/Frames;
        var shape=new StreamGeometry{FillRule=FillRule.Nonzero};
        using(var path=shape.Open())
            foreach(var coast in Land)
                for(int wrap=-1;wrap<=2;wrap++)
                {
                    var copy=coast.Select(p=>new Point(p.X+360*wrap,p.Y)).ToList();
                    var front=Clip(Clip(copy,meridian-90,true),meridian+90,false);
                    if(front.Count<3)continue;
                    Point Project(Point p)
                    {
                        double lat=p.Y*Rad,lon=(p.X-meridian)*Rad;
                        return new Point(12+Radius*Math.Cos(lat)*Math.Sin(lon),12-Radius*Math.Sin(lat));
                    }
                    path.BeginFigure(Project(front[0]),true,true);
                    // Densify coastlines and the clipped limb so they bend on
                    // the sphere, including at the antimeridian.
                    for(int i=0;i<front.Count;i++)
                    {
                        Point a=front[i],b=front[(i+1)%front.Count];
                        int n=Math.Max(1,(int)Math.Ceiling(Math.Max(Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y))/5));
                        for(int j=1;j<=n;j++)
                        {
                            double f=j/(double)n;
                            path.LineTo(Project(new Point(a.X+(b.X-a.X)*f,a.Y+(b.Y-a.Y)*f)),true,true);
                        }
                    }
                }
        shape.Freeze();
        return shape;
    }
    static List<Point> Clip(List<Point> source,double longitude,bool lower)
    {
        List<Point> result=[];
        if(source.Count==0)return result;
        bool In(Point p)=>lower?p.X>=longitude:p.X<=longitude;
        Point a=source[^1];
        foreach(Point b in source)
        {
            bool ai=In(a),bi=In(b);
            if(ai!=bi)
            {
                double f=(longitude-a.X)/(b.X-a.X);
                result.Add(new Point(longitude,a.Y+(b.Y-a.Y)*f));
            }
            if(bi)result.Add(b);
            a=b;
        }
        return result;
    }
}
