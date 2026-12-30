using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

// Independently constructed WPF vectors, based on the visual poses and component
// timing at mihailkotovski/DynamicIsland v1.31.1, MenuArt.cs (cd479ce).
internal readonly partial struct OriginalIconArt(DrawingContext dc, Brush ink, double seconds)
{
    internal const double Duration = 1.60;
    internal static bool IsWeather(Glyph kind) => kind is Glyph.Sun or Glyph.Moon or Glyph.Cloud or
        Glyph.CloudSun or Glyph.CloudMoon or Glyph.Fog or Glyph.Rain or Glyph.Snow or Glyph.Storm;

    internal static bool HasMotion(Glyph kind) => kind is Glyph.Globe or Glyph.Gift or Glyph.Calendar or Glyph.Clock or Glyph.IconSets or Glyph.CopyPath or Glyph.Plugins or Glyph.DiscordBrand or Glyph.Cat or Glyph.Timer or Glyph.Record or Glyph.Tray or
        Glyph.Qr or Glyph.Mixer or Glyph.Gear or Glyph.Look or Glyph.Power or Glyph.Monitor or Glyph.Windows or
        Glyph.Quote or Glyph.Folder or Glyph.Rim or Glyph.Volume or Glyph.Bell or Glyph.Expand or Glyph.Update or Glyph.LyricEffects or
        Glyph.Gap or Glyph.Battery or Glyph.Size or Glyph.Bars or Glyph.Lines or Glyph.Sparkle or Glyph.Stars or
        Glyph.Parting or Glyph.PointerText or Glyph.Bulge or Glyph.Segments or Glyph.Drop or Glyph.Pin or
        Glyph.Location or Glyph.Search || IsWeather(kind) || HasNewRoleMotion(kind) || HasDeviceMotion(kind) || HasMarkerMotion(kind);

    internal static bool Draw(DrawingContext dc, Brush ink, Glyph kind, double seconds)
    {
        if (!HasMotion(kind)) return false;
        if (IsWeather(kind)) return OriginalWeatherArt.Draw(dc, ink, kind, seconds);
        if (kind == Glyph.Globe) { LanguageGlobeArt.Draw(dc, ink, seconds); return true; }
        if (kind == Glyph.DiscordBrand) { DiscordIconArt.Draw(dc, ink, seconds); return true; }
        var art = new OriginalIconArt(dc, ink, seconds);
        if (!art.DrawTools(kind) && !art.DrawMenu(kind) && !art.DrawSettings(kind) && !art.DrawNewRole(kind) &&
            !art.DrawDevice(kind) && !art.DrawMarker(kind)) art.DrawEffects(kind);
        return true;
    }

    bool DrawTools(Glyph kind)
    {
        switch (kind)
        {
            case Glyph.Gift:
                Border("M4,12 V20 Q4,21 5,21 H19 Q20,21 20,20 V12 M12,12 V21",1.9);
                double lift=3*Accent(.03,.38,.90);
                using(Pose(dy:-lift))
                {
                    Border("M3,8 H21 V12 H3 Z M12,8 V12",1.9);
                    Border("M12,8 C4,8 4,3 8,3 Q11,3 12,8 C13,3 16,3 16,3 C22,3 20,8 12,8",1.8);
                }
                return true;
            case Glyph.Calendar:
                Border("M5,5 H19 Q21,5 21,7 V19 Q21,21 19,21 H5 Q3,21 3,19 V7 Q3,5 5,5 Z M3,10 H21",2.1);
                Stroke(8,3,8,7,2.2);
                Stroke(16,3,16,7,2.2);
                Rect(6+4.5*Accent(.05,.42,1.1),13,3.5,4,1);
                return true;
            case Glyph.Clock:
                Circle(12,12,9.4,2.2);
                Stroke(12,12,16,14,2);
                using (Pose(angle:360*Travel(.05,.96))) Stroke(12,12,12,6,2);
                return true;
            case Glyph.IconSets:
                for (int i = 0; i < 4; i++)
                {
                    double x = 6.5 + i % 2 * 11, y = 6.5 + i / 2 * 11;
                    double beat = Accent(.09*i, .24+.09*i, .62+.09*i);
                    using var tile = Pose(angle: 12*beat, sx:1-.26*beat, sy:1-.26*beat, cx:x, cy:y);
                    if (i == 1) Star(x,y,5.2);
                    else if (i == 2) Dot(x,y,4.2);
                    else Rect(x-4,y-4,8,8,2.4);
                }
                return true;
            case Glyph.Plugins:
                using (Pose(angle: -16*Accent(0,.23,.56)+6*Accent(.35,.56,.86)))
                    Path("M4,5 H9 C8,-.5 16,-.5 15,5 H18 Q19,5 19,7 V10 C24,9 24,17 19,16 V19 Q19,21 17,21 H14 C15,15 7,15 8,21 H4 Q2,21 2,19 V16 C8,17 8,9 2,10 V7 Q2,5 4,5 Z");
                return true;
            case Glyph.CopyPath:
                double separation = Accent(0,.28,.78);
                using (Pose(dx:-1.5*separation,dy:-1.5*separation))
                    Border("M5,15 Q3,15 3,13 V5 Q3,3 5,3 H13 Q15,3 15,5 V6",2.4);
                using (Pose(dx:1.3*separation,dy:1.3*separation))
                    Rect(8,8,13,14,3);
                return true;
            default: return false;
        }
    }

    static double Curve(double p) { p = Math.Clamp(p, 0, 1); return p * p * (3 - 2 * p); }
    double Travel(double a, double b) => Curve((seconds - a) / (b - a));
    double Accent(double a, double b, double c) => Travel(a, b) - Travel(b, c);

    readonly struct Pop(DrawingContext context) : IDisposable { public void Dispose() => context.Pop(); }
    Pop Pose(double dx = 0, double dy = 0, double angle = 0, double sx = 1, double sy = 1, double cx = 12, double cy = 12)
    {
        var m = Matrix.Identity;
        m.ScaleAt(sx, sy, cx, cy);
        m.RotateAt(angle, cx, cy);
        m.Translate(dx, dy);
        dc.PushTransform(new MatrixTransform(m));
        return new Pop(dc);
    }

    void Rect(double x, double y, double w, double h, double r = .6)
    {
        if (w > 0 && h > 0) dc.DrawRoundedRectangle(ink, null, new Rect(x, y, w, h), r, r);
    }
    void Dot(double x, double y, double r) { if (r > 0) dc.DrawEllipse(ink, null, new Point(x,y), r, r); }
    void Circle(double x, double y, double r, double thickness)
        => dc.DrawEllipse(null, new Pen(ink, thickness), new Point(x, y), r, r);
    void Stroke(double x1, double y1, double x2, double y2, double width)
        => dc.DrawLine(new Pen(ink, width){ StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round }, new Point(x1,y1), new Point(x2,y2));

    // Cache artwork, not transforms, so the idle shape remains deterministic.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Geometry> Paths = new();
    static Geometry Vector(string d) => Paths.GetOrAdd(d, static text => { var g = Geometry.Parse(text); g.Freeze(); return g; });
    void Path(string d) => dc.DrawGeometry(ink, null, Vector(d));
    void Border(string d, double weight) => dc.DrawGeometry(null, new Pen(ink, weight){LineJoin=PenLineJoin.Round}, Vector(d));
    void Star(double x,double y,double radius)
    {
        if (radius <= 0) return;
        using var p = Pose(x, y, sx:radius, sy:radius, cx:0, cy:0);
        Path("M0,-1 Q.16,-.17 1,0 Q.16,.17 0,1 Q-.16,.17 -1,0 Q-.16,-.17 0,-1Z");
    }

    static readonly Geometry SettingsCog = CreateSettingsCog();

    static Geometry CreateSettingsCog()
    {
        static Point Polar(double radius, double degrees)
        {
            double theta=degrees * Math.PI / 180;
            return new Point(12+radius*Math.Cos(theta),12+radius*Math.Sin(theta));
        }
        var contour=new StreamGeometry();
        using (var outline=contour.Open())
        {
            outline.BeginFigure(Polar(7.75,-22.5),isFilled:true,isClosed:true);
            for (int i=0;i<8;i++)
            {
                // A continuous profile with tapered tooth shoulders. The
                // annulus and teeth share one fill, never two translucent layers.
                double angle=45*i;
                outline.LineTo(Polar(7.75,angle-15),true,false);
                outline.LineTo(Polar(10.85,angle-10),true,false);
                outline.LineTo(Polar(10.95,angle-6),true,false);
                outline.LineTo(Polar(10.95,angle+6),true,false);
                outline.LineTo(Polar(10.85,angle+10),true,false);
                outline.LineTo(Polar(7.75,angle+15),true,false);
                outline.LineTo(Polar(7.75,angle+22.5),true,false);
            }
        }
        contour.Freeze();
        var cog=new CombinedGeometry(GeometryCombineMode.Exclude,contour,new EllipseGeometry(new Point(12,12),4.6,4.6));
        cog.Freeze();
        return cog;
    }

    bool DrawMenu(Glyph kind)
    {
        switch (kind)
        {
            case Glyph.Cat:
                using (Pose(angle:-9*Accent(0,.35,.85)+5*Accent(.65,1,1.5)))
                {
                    Border("M3.3,5.2 L4,3.5 9,7 Q12,6 15,7 L20,3.5 20.7,5.2 V13.5 C20.7,23.4 3.3,23.4 3.3,13.5Z",2);
                    var h=4-2.6*Accent(.20,.36,.51);
                    Rect(7.55,12-h/2,1.9,h,1); Rect(14.55,12-h/2,1.9,h,1);
                    Path("M9.8,15.2 H14.2 L12,17.3Z");
                }
                return true;
            case Glyph.Timer:
                Rect(8.5,1,7,2.5);
                using (Pose(angle:-45,cx:19.5,cy:5.5)) Rect(17.5,4.3,4,2.4);
                var dial=new EllipseGeometry(new Point(12,13.5),9,9);
                var cutHand=new RectangleGeometry(new Rect(10.7,6.7,2.6,8))
                {
                    Transform=new RotateTransform(-25*Accent(0,.22,.45)+360*Travel(.22,1)+18*Accent(.8,1,1.32),12,13.5)
                };
                dc.DrawGeometry(ink,null,new CombinedGeometry(GeometryCombineMode.Exclude,dial,cutHand));
                return true;
            case Glyph.Record:
                Circle(12,12,9.25,2.5);
                Dot(12,12,5.6-2.8*(Accent(0,.23,.47)+Accent(.5,.76,1.06))+.7*Accent(.76,1.06,1.3));
                return true;
            case Glyph.Tray:
                var landing=Accent(.34,.54,.82)-.3*Accent(.54,.82,1.1);
                using (Pose(dy:1.6*landing))
                    Path("M2,12 5.2,4.1 H18.8 L22,12 V18.8 Q22,21 19.8,21 H4.2 Q2,21 2,18.8Z M5,12 H8.2 L9.7,15 H14.3 L15.8,12 H19 L17.1,6.4 H6.9Z");
                using (Pose(dy:-6*Accent(0,.25,.55)+1.5*landing)) Rect(8.5,8.5,7,2.4);
                return true;
            case Glyph.Qr:
                for (int i=0;i<3;i++)
                {
                    double p=Accent(i*.12,.31+i*.12,.7+i*.12);
                    double x=i==1?18:6, y=i==2?18:6;
                    using var a=Pose(angle:90*p,sx:1-.4*p,sy:1-.4*p,cx:x,cy:y);
                    dc.DrawRectangle(null,new Pen(ink,2.6),new Rect(x-2.7,y-2.7,5.4,5.4));
                }
                using (Pose(angle:90*Accent(.36,.72,1.15),cx:18,cy:18))
                {
                    Rect(14,14,3,8,0); Rect(17,19,2,3,0); Rect(19,14,3,3,0);
                }
                return true;
            case Glyph.Mixer:
                for(int i=0;i<3;i++)
                {
                    double x=5+7*i, y=(i==1?16:7)+(i==1?-9:9)*Accent(i*.12,.45+i*.12,1.1+i*.12);
                    Rect(x-1.15,2,2.3,y-4.7); Rect(x-2.8,y-1.6,5.6,3.2); Rect(x-1.15,y+2.7,2.3,19.3-y);
                }
                return true;
            case Glyph.Gear:
                using (Pose(angle:-16*Accent(0,.22,.44)+90*Travel(.22,.82)+12*Accent(.6,.82,1.1)-3*Accent(.82,1.1,1.35)))
                {
                    dc.DrawGeometry(ink, null, SettingsCog);
                }
                return true;
            case Glyph.Look:
                double wind=Accent(0,.26,.55), flick=Accent(.24,.54,1.22);
                using(Pose(-2*wind+1.6*flick,2.6*wind-1.5*flick,-14*wind+12*flick,cx:10,cy:10))
                {
                    Path("M2.6,2.7 9.1,4.6 14.7,1.6 15.6,8.1 19.9,12.5 13.8,14.2 11.1,19.8 7.5,14.5 1.2,13.8 5,8.7Z");
                    Stroke(16.6,16.2,21,21,2.8);
                }
                Star(3.5,7,2.5*Accent(.36,.6,.89)); Star(19.8,3.7,2.2*Accent(.5,.78,1.1));
                return true;
            case Glyph.Power:
                using(Pose(dy:3*Accent(0,.35,.59)-Accent(.35,.59,.97))) Rect(10.5,1,3,11,1);
                double squash=Accent(.23,.44,.75);
                using(Pose(sx:1+.08*squash,sy:1-.2*squash,cy:22))
                    Border("M7.9,4.7 A8.55,8.55 0 1 0 16.1,4.7",3);
                return true;
            default:return false;
        }
    }
}
