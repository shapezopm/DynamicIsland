using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

/// <summary>Нативные значки звонка в PuffyPack без изменения состояний и цветов Discord.</summary>
static class PuffyVoiceArt
{
    const double Grid = 24, FullSourceSize = 16, Stroke = 1.5, SmallStroke = 2.5;
    const int SourceMic = 938, SourceHeadset = 1322;

    static readonly Geometry Frame = Freeze(new RectangleGeometry(new Rect(0, 0, Grid, Grid)));
    static readonly Geometry MicSmall = Path("M8.9 6.7 C8.9 2.9 15.1 2.8 15.1 6.7 L15 11.4 C15 15.4 8.9 15.2 8.9 11.6 Z M5.5 10.8 C5.4 14.9 8.1 17.5 12 17.5 C15.8 17.5 18.8 14.8 18.6 10.7");
    static readonly Geometry HeadsetSmall = Path("M4.3 15 C3.3 9.2 6.6 4.4 12 4.3 C17.8 4.3 20.7 9.4 19.8 15 M4.4 13.8 C7.2 13.2 8.6 16.6 8.1 19.2 C7.7 21.4 4.8 20.5 4.1 17.8 C3.7 16.4 3.6 15 4.4 13.8 M19.6 13.6 C17 13.2 15.4 16.3 15.9 19 C16.1 21.4 19.2 20.6 19.7 18 C20.1 16.5 20.5 14.4 19.6 13.6");
    static readonly Geometry Screen = Path("M3.6 6.7 C3.6 5.2 4.8 4.2 6.1 4.1 C10 3.8 14 3.9 18 4.2 C19.5 4.3 20.6 5.3 20.7 6.9 C20.9 9.3 20.9 11.6 20.7 13.9 C20.6 15.3 19.5 16.3 18 16.4 C14.2 16.7 9.5 16.6 6 16.4 C4.5 16.3 3.5 15.4 3.5 13.8 C3.3 11.5 3.4 9 3.6 6.7 Z M12.1 16.8 C12.2 17.9 12.1 18.8 11.9 19.6 M8.4 20.2 Q12 20.6 15.8 20.1");
    static readonly Geometry Slash = Path("M4.1 4.2 Q11.7 12.1 19.8 19.7");
    static readonly Geometry FullCut = Cut(Stroke + 2.4);
    static readonly Geometry SmallCut = Cut(SmallStroke + 1.85);
    static readonly Geometry BadgeCut = Cut(3.2 + 1.85);

    public static void Draw(DrawingContext dc, VoiceGlyph kind, Brush ink, double size, double nativeStroke)
    {
        bool small = size < FullSourceSize;
        bool off = kind is VoiceGlyph.MicOff or VoiceGlyph.HeadsetOff;
        double width = small ? Math.Max(SmallStroke, nativeStroke) : Stroke;
        var pen = PenFor(ink, width);
        if (off)
        {
            // Keep the gap transparent on colored action buttons and in the avatar badge.
            dc.PushClip(!small ? FullCut : width == SmallStroke ? SmallCut : width == 3.2 ? BadgeCut : Cut(width + 1.85));
        }

        switch (kind)
        {
            case VoiceGlyph.Mic:
            case VoiceGlyph.MicOff:
                if (small) dc.DrawGeometry(null, pen, MicSmall);
                else PuffyIconArt.DrawSource(dc, ink, SourceMic);
                break;
            case VoiceGlyph.Headset:
            case VoiceGlyph.HeadsetOff:
                if (small) dc.DrawGeometry(null, pen, HeadsetSmall);
                else PuffyIconArt.DrawSource(dc, ink, SourceHeadset);
                break;
            case VoiceGlyph.Screen:
                dc.DrawGeometry(null, pen, Screen);
                break;
        }

        if (off)
        {
            dc.Pop();
            dc.DrawGeometry(null, pen, Slash);
        }
    }

    static Geometry Cut(double width) => Freeze(new CombinedGeometry(GeometryCombineMode.Exclude, Frame,
        Slash.GetWidenedPathGeometry(PenFor(Brushes.White, width))));

    static Pen PenFor(Brush ink, double width) => new(ink, width)
    {
        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round,
    };

    static Geometry Path(string path) => Freeze(Geometry.Parse(path));

    static Geometry Freeze(Geometry geometry)
    {
        geometry.Freeze();
        return geometry;
    }
}
