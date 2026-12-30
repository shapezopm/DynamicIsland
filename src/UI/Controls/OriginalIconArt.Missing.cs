using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

// These controls appeared after the original release. Animate their own vector
// components, on the same one-shot timeline, without replacing existing glyph roles.
internal readonly partial struct OriginalIconArt
{
    internal static bool HasNewRoleMotion(Glyph kind) =>
        kind is Glyph.Bolt or Glyph.Note or Glyph.Plus or Glyph.Minus or Glyph.Pointer or Glyph.Cross;

    bool DrawNewRole(Glyph kind)
    {
        switch (kind)
        {
            case Glyph.Bolt:
                DrawActivityBolt();
                return true;
            case Glyph.Note:
                DrawTrackNote();
                return true;
            case Glyph.Plus:
                DrawPlus();
                return true;
            case Glyph.Minus:
                DrawMinus();
                return true;
            case Glyph.Pointer:
                DrawPointer();
                return true;
            case Glyph.Cross:
                DrawClose();
                return true;
            default: return false;
        }
    }

    void DrawActivityBolt()
    {
        // A kick down the vertical tip, followed by two independent discharge strokes.
        double strike = Accent(.08, .34, .76) - .32 * Accent(.65, .91, 1.25);
        using (Pose(dy:.8*strike, sx:1-.08*strike, sy:1+.1*strike, cy:11))
            Path("M13.1,1.5 L5.8,13.3 H11.2 L10.5,22.4 L18.5,10.2 H13.3Z");
        double upper = Accent(.28, .48, .82), lower = Accent(.40, .61, 1.02);
        if (upper > 0) Stroke(4.2,5.8,4.2-2.1*upper,5.8-2*upper,1.15*upper);
        if (lower > 0) Stroke(19.2,16.8,19.2+2.3*lower,16.8+1.75*lower,1.15*lower);
    }

    void DrawTrackNote()
    {
        // The note's stem stays put while its head beats twice and its flag lifts.
        double downbeat = Accent(.02,.26,.53), echo = Accent(.51,.76,1.17);
        dc.DrawRoundedRectangle(ink,null,new Rect(11.1,3.2,2.5,14.3),.8,.8);
        using (Pose(dy:-1.35*Accent(.14,.45,.89), angle:-8*echo,cx:12,cy:4))
            Path("M12.4,2.9 L20.3,1.4 V5.5 L12.4,7Z");
        using (Pose(dy:.55*echo,angle:-17,cx:9.3,cy:17.3))
            dc.DrawEllipse(ink,null,new Point(9.3,17.3),4.25+.66*downbeat+.4*echo,2.8-.45*downbeat-.3*echo);

        double first = Accent(.31,.54,.9), second = Accent(.51,.78,1.18);
        if(first>0) Dot(17.2+1.5*first,11.8-first,1.2*first);
        if(second>0) Dot(18.8+1.3*second,15.3-1.7*second,1.05*second);
    }

    void DrawPlus()
    {
        // Each bar moves separately; the vertical piece lands into a waiting crossbar.
        double open = Accent(.17,.43,.76), spring=Accent(.49,.78,1.19);
        double half = 7.5 + 1.1*spring;
        Stroke(12-half,12,12+half,12,2.5);
        using (Pose(dy:-2.2*open+.6*spring,sy:1-.17*open,cy:12))
            Stroke(12,4.5,12,19.5,2.5);
    }

    void DrawMinus()
    {
        // Draw the permanent center with each rounded edge moving inward in turn.
        double left=Accent(.04,.33,.79), right=Accent(.12,.43,.96);
        double lo=4.5+2.2*left, hi=19.5-2.2*right;
        Rect(lo,10.75,hi-lo,2.5,1.25);
        // Detach the indication from its body for just the strongest part of the recoil.
        double recoil=Accent(.3,.47,.83);
        if(recoil>0)
        {
            Dot(3.3,12,.72*recoil);
            Dot(20.8,12,.72*recoil);
        }
    }

    void DrawPointer()
    {
        // Press by the tip, with a ring independent of the pointer silhouette.
        double press = Accent(.18,.42,.75);
        double settle = Accent(.48,.75,1.14);
        using(Pose(dx:1.05*press-.35*settle,dy:1.3*press-.4*settle,angle:8*press-4*settle,
                    sx:1-.13*press,sy:1-.13*press,cx:5,cy:3.8))
            Path("M4.1,2.5 L20.4,12.1 L13.8,13.2 L17.6,19.1 L14.4,21.6 L10.3,15.2 L6.3,20.3Z");
        double ripple=Accent(.29,.58,.97);
        if(ripple>0)
        {
            dc.PushOpacity(.72*ripple);
            Circle(5.7,5.2,2.3+3.0*Travel(.29,.97),1.15);
            dc.Pop();
        }
    }

    void DrawClose()
    {
        // Let each crossed leg contract and settle on its own timing.
        double a=5.4*(1-.24*Accent(.08,.36,.75)+.12*Accent(.36,.68,1.07));
        double b=5.4*(1-.24*Accent(.17,.45,.88)+.12*Accent(.45,.78,1.2));
        Stroke(12-a,12-a,12+a,12+a,2.55);
        Stroke(12+b,12-b,12-b,12+b,2.55);
    }
}
