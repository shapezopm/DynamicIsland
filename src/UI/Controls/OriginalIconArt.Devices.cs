using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

// Quiet one-shot cues for the device readouts inside the Player and Info cards.
// Existing headset decision/announcement animations remain in MainWindow.Notices.
internal readonly partial struct OriginalIconArt
{
    internal static bool HasDeviceMotion(Glyph kind) => kind is Glyph.Headphones or Glyph.Speaker;

    bool DrawDevice(Glyph kind)
    {
        switch (kind)
        {
            case Glyph.Headphones:
                DrawHeadsetReadout();
                return true;
            case Glyph.Speaker:
                DrawSpeakerReadout();
                return true;
            default: return false;
        }
    }

    void DrawHeadsetReadout()
    {
        // Band remains legible. Left and right cushions settle independently.
        Border("M4.3,15.5 V11.7 A7.7,7.7 0 0 1 19.7,11.7 V15.5",2.2);
        for(int side=-1;side<=1;side+=2)
        {
            double delay=side>0?.12:0;
            double seat=Accent(.04+delay,.34+delay,.74+delay);
            double returnTap=Accent(.55+delay,.72+delay,1.14+delay);
            double x=side<0?5.2:18.8;
            using var pad=Pose(dx:side*(1.10*seat-.30*returnTap),dy:.65*seat-.25*returnTap,
                angle:side*12*seat,sx:1-.08*seat,sy:1+.06*seat,cx:x,cy:16.8);
            Rect(x-2.35,13.05,4.7,7.5,1.5);
        }
    }

    void DrawSpeakerReadout()
    {
        // Two fixed socket openings isolate each moving driver from the body.
        Path("F0 M7.3,2.7 H16.7 Q19,2.7 19,5 V19 Q19,21.3 16.7,21.3 H7.3 Q5,21.3 5,19 V5 Q5,2.7 7.3,2.7Z M12,7.5 m-2.25,0 a2.25,2.25 0 1 0 4.5,0 a2.25,2.25 0 1 0 -4.5,0Z M12,15.1 m-4.05,0 a4.05,4.05 0 1 0 8.1,0 a4.05,4.05 0 1 0 -8.1,0Z");
        double treble=Accent(.06,.25,.60)+.55*Accent(.59,.78,1.08);
        double bass=Accent(.21,.45,.82)+.46*Accent(.73,.96,1.29);
        Dot(12,7.5,1.12+.46*treble);
        Circle(12,15.1,2.55+.39*bass,.94);
        Dot(12,15.1,1.03-.18*bass);
    }
}
