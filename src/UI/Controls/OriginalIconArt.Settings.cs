using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

internal readonly partial struct OriginalIconArt
{
    bool DrawSettings(Glyph kind)
    {
        switch (kind)
        {
            case Glyph.Monitor:
                double rise=2.4*Accent(.2,.53,.88)-Accent(0,.2,.48);
                using(Pose(dy:-rise))
                    dc.DrawRoundedRectangle(null,new Pen(ink,2.65),new Rect(2.4,5.4,19.2,10.3),.9,.9);
                Rect(10,16.9-rise,4,2.6+rise); Rect(6,19,12,2.5);
                return true;
            case Glyph.Windows:
                for (int i=0;i<4;i++)
                {
                    double start=i*.12, p=Accent(start,.32+start,.75+start), side=9-4.6*p;
                    double x=i is 1 or 2?17.5:6.5, y=i<2?6.5:17.5;
                    using var a=Pose(angle:90*Travel(start,.75+start),cx:x,cy:y);
                    Rect(x-side/2,y-side/2,side,side);
                }
                return true;
            case Glyph.Quote:
                using(Pose(angle:-9*Accent(0,.24,.52)+7*Accent(.24,.52,.82)-3*Accent(.52,.82,1.18)))
                    Path("M4.3,3.1 H19.7 C21.1,3.1 22,4 22,5.4 V15.7 Q22,18 19.7,18 H11.1 L5.1,21.8 V18 H4.3 Q2,18 2,15.7 V5.4 Q2,3.1 4.3,3.1Z M6,7.1 V11.1 H7.7 L5.8,13.9 H8.2 L11,10.9 V7.1Z M13,7.1 V11.1 H14.7 L12.8,13.9 H15.2 L18,10.9 V7.1Z");
                return true;
            case Glyph.Folder:
                Path("M2,7.2 V5.4 Q2,3 4.3,3 H8.9 L12,5.1 H19.7 Q22,5.1 22,7.2Z");
                double open=Accent(.1,.52,1.12);
                using(Pose(sx:1+.08*open,sy:1-.42*open,cy:21)) Rect(2,9,20,12,1.5);
                Rect(5,9,14,3*open);
                return true;
            case Glyph.Rim:
                double stretch=Accent(0,.25,.6)-.55*Accent(.25,.6,1.03);
                using(Pose(sx:1-.24*stretch,sy:1+.25*stretch))
                {
                    dc.DrawRoundedRectangle(null,new Pen(ink,2.5),new Rect(2.2,6.75,19.6,10.5),5.25,5.25);
                    Dot(8+8*Accent(0,.52,1.12),12,2);
                }
                return true;
            case Glyph.Volume:
                Path("M1.1,8 H5.2 L11.9,2.2 V21.8 L5.2,16 H1.1Z");
                SpeakerWave(0,"M14.65,8.1 Q18.85,12 14.65,15.9");
                SpeakerWave(.18,"M17.85,4.35 Q24.7,12 17.85,19.65");
                return true;
            case Glyph.Bell:
                double swing=-6*Accent(0,.12,.22)+14*Accent(.12,.31,.45)-13*Accent(.31,.52,.66)
                           +10*Accent(.52,.73,.89)-8*Accent(.73,.96,1.12)+4*Accent(.96,1.18,1.42);
                using(Pose(angle:swing,cy:8))
                    Path("M2.1,17.1 3.6,15.2 V10 A8.4,8.4 0 0 1 20.4,10 V15.2 L21.9,17.1 V19 H2.1Z");
                using(Pose(dx:-.22*swing)) Path("M9.5,20.5 H14.5 Q13.8,23.2 12,23.2 T9.5,20.5Z");
                double ring=Math.Abs(swing)/14;
                if(ring>.35)
                {
                    dc.PushOpacity(ring);
                    using(Pose(sx:swing<0?-1:1)) Border("M20,2.55 Q22.7,4.4 23.2,7.6",1.4);
                    dc.Pop();
                }
                return true;
            case Glyph.Expand:
                double inset=2.85*Accent(0,.33,.71)-1.1*Accent(.33,.71,1.08);
                for(int i=0;i<4;i++)
                {
                    using var corner=Pose(angle:90*i);
                    Rect(2+inset,2+inset,6,3,.15); Rect(2+inset,2+inset,3,6,.15);
                }
                return true;
            case Glyph.Update:
                double impact=Accent(.35,.49,.72)-.4*Accent(.49,.72,1.07);
                using(Pose(dy:3.2*Accent(.23,.47,.77)-1.8*Accent(0,.23,.45)-Accent(.47,.77,1.1)))
                {
                    Rect(10.5,3,3,11,.2);
                    Stroke(5.6,8.1,12,14.5,2.8); Stroke(12,14.5,18.4,8.1,2.8);
                }
                Rect(3,18.5+2*impact,18,2.8);
                return true;
            case Glyph.Gap:
                Rect(2,2,20,2.8);
                using(Pose(dy:2*Accent(0,.22,.45)-2.5*Accent(.22,.45,.73)+Accent(.45,.73,1.04)))
                {
                    Rect(10.5,9.5,3,11.5,.15);
                    Stroke(5.6,15.1,12,8.7,2.8); Stroke(12,8.7,18.4,15.1,2.8);
                }
                return true;
            case Glyph.Battery:
                dc.DrawRoundedRectangle(null,new Pen(ink,2.45),new Rect(2.25,6.2,16.55,11.5),1.75,1.75);
                Rect(21,9,2,6); Rect(5,9,11-9*Accent(0,.36,1.1),6);
                return true;
            case Glyph.Size:
                double shift=1.65*Accent(0,.28,.58)-1.6*Accent(.28,.58,1.08);
                for(int i=0;i<2;i++)
                {
                    using var side=Pose(angle:180*i);
                    using var p=Pose(shift,shift);
                    Rect(3,3,9,3,.2); Rect(3,3,3,9,.2);
                    Stroke(5,5,10.15,10.15,2.65);
                }
                return true;
            default:return false;
        }
    }

    void SpeakerWave(double delay,string sweep)
    {
        double pulse=Accent(delay,delay+.23,delay+.59)+Accent(delay+.59,delay+.82,delay+1.23);
        dc.PushOpacity(1-.83*pulse);
        using(Pose(dx:-1.5*pulse)) Border(sweep,2.65);
        dc.Pop();
    }
}
