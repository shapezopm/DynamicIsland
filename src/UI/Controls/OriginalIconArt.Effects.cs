using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

internal readonly partial struct OriginalIconArt
{
    void DrawEffects(Glyph kind)
    {
        switch (kind)
        {
            case Glyph.Bars:
                for(int i=0;i<5;i++)
                {
                    double phase=Curve((seconds-i*.105)/1.18);
                    double h=(10+5.7*Math.Cos((i-2)*1.36-4*Math.PI*phase))*1.26;
                    Rect(1+4.8*i,12-h/2,2.8,h,.22);
                }
                break;
            case Glyph.Lines:
                for(int i=0;i<4;i++)
                {
                    double d=i*.105;
                    double drift=(i%2==0?1:-1)*(Accent(d,d+.3,d+.65)-Accent(d+.3,d+.65,d+1.12));
                    Rect(2+i*1.8+drift*1.8*i,3+5*i,20-i*3.6,2.5,.25);
                }
                break;
            case Glyph.Sparkle:
            case Glyph.Stars:
                bool cluster=kind==Glyph.Stars;
                double x=cluster?9:12, flash=Accent(.18,.51,.96);
                using(Pose(angle:90*Travel(.1,.84),cx:x))
                    Star(x,12,(cluster?8.5:11)-4*Accent(0,.26,.55)+flash);
                Star(19,5,(cluster?4:0)+2.7*flash);
                Star(18,19,(cluster?3.4:0)+2.5*Accent(.39,.7,1.16));
                break;
            case Glyph.LyricEffects:
                // Read as a line of type catching light, not as the adjacent
                // line-transition control. The text strokes move in sequence.
                for (int i = 0; i < 3; i++)
                {
                    double lag = .10 * i;
                    double lift = Accent(.02 + lag,.32 + lag,.80 + lag);
                    double length = Accent(.19 + lag,.47 + lag,1.00 + lag);
                    double y = 8.0 + 5.3 * i - 1.65 * lift;
                    double width = (i == 0 ? 9.0 : i == 1 ? 14.0 : 11.0) + 2.8 * length;
                    Stroke(3.2,y,3.2+width,y,2.4);
                }
                double twinkle = Accent(.19,.62,1.25);
                using (Pose(angle:32*twinkle,cx:18.9,cy:5.7))
                    Star(18.9,5.7,3.4+1.6*twinkle);
                Star(20.3,12.0,1.45*Accent(.43,.73,1.14));
                break;
            case Glyph.Parting:
                double apart=3.5*Accent(.1,.53,1.16);
                for(int i=0;i<2;i++)
                {
                    using var half=Pose(angle:180*i);
                    Rect(5-apart,6,3,12); Rect(9,2,6,2.5);
                }
                Rect(10.8,4,2.4,16);
                break;
            case Glyph.PointerText:
            case Glyph.Bulge:
                double click=Accent(.25,.48,.79);
                bool lyrics=kind==Glyph.PointerText;
                if(lyrics)
                {
                    Rect(2,3,18-6*click,2.7); Rect(2,8,8-3*click,2.7);
                }
                else for(int i=0;i<4;i++)
                {
                    double h=3+4*Accent(i*.14,.30+i*.14,.68+i*.14);
                    Rect(2+5.4*i,22-h,3.7,h);
                }
                using(Pose(lyrics?9-2*click:2+3*Accent(0,.46,1.1),lyrics?5:-1,sx:lyrics?.74:.76,sy:lyrics?.74:.76,cx:0,cy:0))
                using(Pose(angle:11*Accent(0,.28,.58)-6*Accent(.28,.58,.98)))
                using(Pose(sx:1-.24*click,sy:1-.24*click,cx:18,cy:21))
                    Path("M4.1,1.2 21.9,11.9 14.45,13.15 18.9,20.05 15.3,22.45 11,15.15 6.05,21.1Z");
                break;
            case Glyph.Segments:
                double play=8+7*Accent(0,.63,1.29);
                Rect(1,10.5,play-6,3); Dot(play,12,4); Rect(play+5,10.5,18-play,3);
                break;
            case Glyph.Drop:
                double splash=Accent(.2,.5,.78)-.42*Accent(.5,.78,1.17);
                using(Pose(sx:1+.21*splash,sy:1-.27*splash,cy:22))
                    Path("M12,1.1 C9.2,4.6 4,9.9 4,14.1 C4,24.7 20,24.7 20,14.1 C20,9.9 14.8,4.6 12,1.1Z M7,14 H9 Q9.4,16.8 12,17 V19 Q7,18.9 7,14Z");
                break;
            case Glyph.Pin:
                double jump=4*Accent(.08,.39,.69)+1.3*Accent(.69,.88,1.12);
                using(Pose(dy:-.5*jump))
                using(Pose(sy:1-jump/17))
                    Path("M12,1.1 A7.9,7.9 0 0 1 19.9,9 C19.9,12.7 16.9,17.8 12,22.8 C7.1,17.8 4.1,12.7 4.1,9 A7.9,7.9 0 0 1 12,1.1Z M12,5.5 A3.5,3.5 0 1 1 12,12.5 A3.5,3.5 0 1 1 12,5.5Z");
                break;
            case Glyph.Location:
                using(Pose(angle:-35*Accent(0,.27,.57)+19*Accent(.27,.57,.81)-7*Accent(.57,.81,1.24)))
                    Path("M1.15,11 21.85,2.1 13,22.9 10.45,13.5Z");
                break;
            case Glyph.Search:
                double sweep=Accent(.3,.76,1.4), anticipation=Accent(0,.29,.55);
                using(Pose(-2*anticipation+1.4*sweep,-1.5*sweep,-17*Accent(0,.29,.6)+14*sweep,cx:10,cy:10))
                {
                    var glass=Vector("M15.1,17 A8.5,8.5 0 1 1 17,15.1 L22.35,20.55 20.55,22.35Z");
                    double glint=3.4*Accent(.65,.94,1.23);
                    if(glint>0)
                    {
                        var cut=Vector("M0,-1 Q.16,-.17 1,0 Q.16,.17 0,1 Q-.16,.17 -1,0 Q-.16,-.17 0,-1Z").Clone();
                        cut.Transform=new MatrixTransform(glint,0,0,glint,7.5,7.8);
                        glass=new CombinedGeometry(GeometryCombineMode.Exclude,glass,cut);
                    }
                    dc.DrawGeometry(ink,null,glass);
                }
                break;
        }
    }
}
