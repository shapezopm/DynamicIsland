using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland;

// PuffyPack 1.1 / @yzewe. Source PNGs are opacity masks so the actual UI owns ink and state colors.
internal static class PuffyIconArt
{
    static readonly Rect View = new(0,0,24,24);
    static readonly Dictionary<int,ImageBrush> Masks = [];
    static readonly Dictionary<Glyph, int> Sources = new()
    {
        [Glyph.Mute] = 998,
        [Glyph.Loud] = 1001,
        [Glyph.Volume] = 1001,
        [Glyph.Headphones] = 1322,
        [Glyph.Vpn] = 987,
        [Glyph.Bell] = 949,
        [Glyph.Note] = 972,
        [Glyph.Battery] = 981,
        [Glyph.Minus] = 1047,
        [Glyph.Plus] = 1031,
        [Glyph.Chevron] = 964,
        [Glyph.Back] = 1024,
        [Glyph.Timer] = 994,
        [Glyph.Gear] = 1012,
        [Glyph.Lines] = 1008,
        [Glyph.Quote] = 1052,
        [Glyph.Sparkle] = 1009,
        [Glyph.Expand] = 1308,
        [Glyph.Update] = 991,
        [Glyph.Look] = 978,
        [Glyph.Drop] = 1310,
        [Glyph.Moon] = 1017,
        [Glyph.Cross] = 945,
        [Glyph.Stars] = 955,
        [Glyph.Folder] = 985,
        [Glyph.Snow] = 1042,
        [Glyph.Qr] = 996,
        [Glyph.Pin] = 995,
        [Glyph.Search] = 944,
        [Glyph.Check] = 1074,
        [Glyph.Cat] = 1054,
        [Glyph.Mixer] = 966,
    };
    // Additional Island-only outlines on a 24-unit grid; rounded strokes, hand-bowed contours.
    static readonly Dictionary<Glyph, Geometry> Paths = new()
    {
        [Glyph.Tray] = Path("M2.6,12.8 Q3.8,8.7 5.4,5.6 Q5.9,4.6 7.1,4.5 Q11.8,4 17,4.6 Q18.3,4.7 18.7,5.8 Q20.2,9 21.3,12.6 Q21.9,15.2 21.2,18.3 Q21,19.5 19.5,19.7 Q12.4,20.6 4.7,19.7 Q3,19.5 2.8,18 Q2.2,15.4 2.6,12.8 Z M2.8,12.2 Q5.4,11.9 8.6,12.1 C9.1,16.9 14.8,16.8 15.5,12 Q18.2,11.8 21.1,12.2"),
        [Glyph.Speaker] = Path("M6.4,2.9 Q11.8,2.2 17.8,2.9 Q19.3,3.2 19.2,5.1 L18.9,19.6 Q18.7,21.3 17.1,21.5 Q11.9,22.1 6.4,21.4 Q4.9,21.2 4.8,19.3 L4.8,5.3 Q4.8,3.3 6.4,2.9 Z M16.2,14.6 A4.2,4 0 1 1 7.8,14.5 A4.2,4.2 0 1 1 16.2,14.6 Z M13.2,6.6 A1.15,1.1 0 1 1 10.9,6.6 A1.15,1.1 0 1 1 13.2,6.6 Z"),
        [Glyph.Wifi] = Path("M2.1,8.9 C7,3.7 16.6,4.2 21.8,8.7 M5.6,12.3 C9.4,9 14.7,9 18.5,12 M8.7,15.8 Q12,13 15.4,15.5 M12.7,18.8 A.85,.8 0 1 1 11,18.8 A.85,.8 0 1 1 12.7,18.8 Z"),
        [Glyph.Offline] = Path("M2.2,9 Q4,7.2 6.3,6.6 M10.6,5.3 Q17.2,4.7 21.6,8.6 M5.5,12.3 Q7.5,10.7 9.5,10.5 M14.9,10.8 Q17,11.1 18.5,12.3 M8.7,15.9 Q11.3,13.7 13.9,15 M12,18.7 L12.1,18.8 M3.3,2.7 Q11.3,11.5 20.6,21"),
        [Glyph.Wired] = Path("M7.4,3.6 Q12.1,3.2 16.3,3.7 L16.6,7 Q18.3,7.1 18.7,7.7 L18.4,14.9 Q17.8,17.7 15.4,18.2 L8.7,18.1 Q6.3,17.6 5.6,15.1 L5.5,8 Q5.7,7.2 7.2,7.1 Z M9.6,8.3 L9.7,12 M12,8.1 L12.1,11.9 M14.6,8.2 L14.5,12 M11.9,18.3 L12,22"),
        [Glyph.VpnOff] = Path("M12,2.6 C14.5,4.4 18.4,4.5 20.3,5.5 C21.5,13.7 18.4,18.4 12.3,21.3 C5.3,18.5 2.8,13 3.7,5.6 Q7.9,4.8 12,2.6 Z"),
        [Glyph.Rim] = Path("M7.8,6.2 Q12,5.8 16.6,6.2 C23.7,6.6 23.6,17.7 16.4,18 Q12,18.4 7.3,18 C.7,17.7 .6,6.7 7.8,6.2 Z M7.1,9.7 Q10.5,9.4 13.8,9.6"),
        [Glyph.Windows] = Path("M3,4 Q7.1,3.8 10.5,4 L10.5,10.5 Q6.9,10.4 3.1,10.6 Z M13.6,3.9 Q16.8,3.5 20.8,3.8 L20.8,10.5 L13.6,10.5 Z M3.2,13.6 L10.5,13.5 L10.6,20.5 Q6.8,20.5 3.2,20.7 Z M13.7,13.6 L20.8,13.4 L20.7,20.5 Q17.4,20.9 13.6,20.6 Z"),
        [Glyph.Power] = Path("M12.1,2.1 Q11.9,7.1 12.1,12 M7.4,5.3 C-.6,10.1 3.5,21 12.1,21 C20.8,21.2 24.1,9.4 16.5,5.3"),
        [Glyph.Size] = Path("M3.7,9.2 Q3.5,6.6 3.7,3.5 Q6.6,3.5 9.2,3.7 M3.8,3.6 L10.3,10.3 M20.2,14.8 Q20.5,17.9 20.2,20.6 Q17.5,20.7 14.7,20.3 M20.2,20.4 L13.7,13.9"),
        [Glyph.Gap] = Path("M3,3.8 Q12,3.2 21,3.8 M3,20.3 Q12.1,20.9 21,20.2 M12.1,7.3 Q11.8,12 12,16.6 M9.3,9.7 L12,7.1 L14.8,9.7 M9.4,14.5 L12,17 L14.7,14.4"),
        [Glyph.Bolt] = Path("M14.4,2.4 Q10.2,6.7 5.3,13.1 Q8.3,13.5 11.6,13.4 L9.8,21.5 Q15,16.1 19,10.1 Q15.9,9.9 12.9,10.2 Z"),
        [Glyph.Bars] = Path("M3.2,10.1 Q3,12.2 3.2,14.1 M7.6,6.7 Q7.4,12.2 7.6,17.1 M12,3.1 Q11.7,11.8 12,21 M16.4,6.2 Q16.2,12 16.4,17.5 M20.7,9.7 Q20.6,12 20.8,14.4"),
        [Glyph.Gift] = Path("M3,8 Q12,7.7 21,8 V12 H3 Z M4,12 V20 Q4,21 5,21 H19 Q20,21 20,20 V12 M12,8 V21 M12,8 C3,8 4,2 8,3 Q11,3 12,8 C13,3 16,3 16,3 C21,2 22,8 12,8"),
        [Glyph.Calendar] = Path("M7,5 Q12,4.5 17,5 Q21,5 21,9 L21,17 Q21,21 17,21 H7 Q3,21 3,17 V9 Q3,5 7,5 Z M8,3 V7 M16,3 V7 M3,10 H21 M7,14 H9 V16 H7 Z"),
        [Glyph.Clock] = Path("M12,2.5 C25,2.5 24.2,21.5 12,21.5 C-.7,21.5 -.6,2.5 12,2.5 Z M12,6.5 L11.8,12 L16,14.5"),
        [Glyph.IconSets] = Path("M3,5 Q3,3 5,3 H8 Q10,3 10,5 V8 Q10,10 8,10 H5 Q3,10 3,8 Z M17,2 Q18,6 22,6 Q18,7 17,11 Q16,7 12,6 Q16,6 17,2 Z M3,17 A3.5,3.5 0 1 1 10,17 A3.5,3.5 0 1 1 3,17 M14,16 Q14,14 16,14 H19 Q21,14 21,16 V19 Q21,21 19,21 H16 Q14,21 14,19 Z"),
        [Glyph.Plugins] = Path("M5,6 Q3,6 3,8 V11 C8,10 8,17 3,16 V19 Q3,21 5,21 H9 C8,16 15,16 14,21 H17 Q19,21 19,19 V16 C24,17 24,10 19,11 V8 Q19,6 17,6 H14 C15,1 8,1 9,6 Z"),
        [Glyph.CopyPath] = Path("M5,15 Q2,15 2.6,6 Q3,2 6,2.6 Q15,2 15,5 M8,11 Q8,8 11,8 L18,7.6 Q21,7.5 21,11 V18 Q21,21 18,21 L11,21.5 Q8,21 8,18 Z"),
        [Glyph.Segments] = Path("M4.2,5 Q12,4.2 19.7,4.9 Q21.5,5.1 21.7,7 Q22.1,12.5 21.4,17.3 Q21.1,19.3 19.1,19.4 Q11.3,20.1 4.4,19.4 Q2.4,19 2.4,17 Q2.1,10.8 2.5,7.4 Q2.6,5.4 4.2,5 Z M2.8,14.1 Q11.9,13.8 21.4,14.2 M9,14.1 L9,19.3"),
        [Glyph.Pointer] = Path("M4.1,2.7 Q11.8,7.2 18.7,13.5 Q15.7,14.3 12.9,14.7 L16.1,20 Q14.7,21 13.2,21.5 L10.1,15.8 Q7.8,18 6,19.8 Q5,11.3 4.1,2.7 Z"),
        [Glyph.Record] = Path("M20.7,12.3 C20.6,17.3 17.1,21 12.1,21.1 C7.3,21.3 3.1,17.5 3,12.4 C2.9,7.5 6.5,3.1 11.6,2.9 C16.9,2.7 20.9,6.6 20.7,12.3 Z M15.5,12.1 C15.6,14.3 14.3,15.7 12.1,15.7 C9.8,15.7 8.4,14.2 8.4,12 C8.4,9.9 9.8,8.4 12,8.4 C14.2,8.4 15.4,9.8 15.5,12.1 Z"),
        [Glyph.Bulge] = Path("M9.1,5.3 Q15.6,8.9 21,13.9 Q18.4,14.4 16.2,15 L18.7,19.3 L16.5,20.5 L13.7,16 Q11.9,17.9 10.4,19.1 Z M2.2,7.3 Q4.4,7 6.4,7.5 M1.9,12 Q4.1,11.8 6.8,12.2 M3.4,16.7 L6.8,15.7"),
        [Glyph.Sun] = Path("M17.2,12 C17.2,15.1 15,17.4 12,17.3 C9.1,17.3 6.7,15.3 6.7,12.2 C6.6,9.1 9,6.7 11.9,6.8 C14.9,6.6 17.1,8.9 17.2,12 Z M12,1.7 L11.9,4 M19.3,4.1 L17.6,5.8 M22.3,12 L20.1,12 M19.3,19.6 L17.8,17.9 M12.1,22.4 L12,20 M4.4,19.3 L6.1,17.6 M1.7,12.1 L4,12.1 M4.4,4.4 L6.2,6"),
        [Glyph.Cloud] = Path("M6.2,17.8 C.5,17.4 1.5,9.8 6.4,9.9 C7.6,4 15.2,3.7 17.3,9.3 C23.6,8.7 24.3,17.8 18.3,18 Q12.4,18.3 6.2,17.8 Z"),
        [Glyph.CloudSun] = Path("M6.2,19.7 C1,19.5 .7,12.6 5.9,12 C7.1,6.8 13.5,6.8 15.8,11.5 C21.8,11.3 22.5,19.2 17.3,19.7 Q11.8,20 6.2,19.7 Z M14,6.9 C17.5,4.2 21.3,7.1 20.6,10.8 M17.1,1.7 L17.2,3.5 M22,4.2 L20.8,5.3 M22.4,8.1 L23,8.1"),
        [Glyph.CloudMoon] = Path("M6.2,20 C.8,19.8 .8,12.8 5.8,12.1 C7.1,7 13.5,7 15.6,11.6 C21.7,11.3 22.7,19.6 17.4,19.9 Q12.1,20.3 6.2,20 Z M12.3,6.8 Q13.6,3.7 16.9,2.5 C15.3,7.6 18.6,10.1 22.1,8.5 Q21.5,10.6 19.7,11.6"),
        [Glyph.Rain] = Path("M6,14.7 C1.2,14.6 1.3,8.5 5.8,8 C7.5,2.5 14.8,2.4 16.7,7.8 C21.9,7.4 23.2,14.4 17.8,14.7 Q11.2,15.1 6,14.7 Z M7.9,17.7 L6.3,20.4 M12.6,17.7 L10.8,21.5 M17.4,17.5 L15.9,20.1"),
        [Glyph.Storm] = Path("M5.9,14 C1,13.7 1.4,8 6,7.6 C7.3,2.7 14.5,2.4 16.4,7.4 C21.6,7 23,13.5 18,14.1 M6.2,14.4 L9,14.3 M13.2,12.4 L9.8,17.2 L13,17 L11.7,21.7 L17.1,15.5 L13.5,15.6 L15.2,12.4"),
        [Glyph.Fog] = Path("M5.6,12.5 C1.7,12.2 2.1,7.6 5.8,7 C7.5,2.4 14.1,2.2 16.3,6.8 C21,6.3 22.3,10.9 19,12.3 M3.2,15.7 Q10.9,15.2 20.9,15.6 M5.1,19.1 Q12,18.7 18.8,19"),
        [Glyph.Location] = Path("M3,11.6 Q12.5,6.8 20.6,3.4 Q18,11.7 13,20.8 Q11.9,17.2 10.4,13.5 Q6.9,12.8 3,11.6 Z"),
        [Glyph.PointerText] = Path("M3.6,4.1 Q9.6,3.6 16.3,4.1 Q18.1,4.4 18.2,6.2 L18.1,9.3 M3.5,4.2 Q2.4,5.7 2.7,10.6 Q2.9,12.9 4.3,13.1 L8.7,13.2 M6,7.5 Q9.4,7.3 12.6,7.4 M10.6,9.7 Q16.7,12.4 21.1,16.3 L16.1,16.9 L18.2,20.1 L16.2,21.3 L13.9,17.9 L11.5,20.2 Z"),
        [Glyph.Parting] = Path("M2.2,16 Q4.2,10 6.2,6.7 Q8.3,10.8 10,16.1 M3.8,12.9 L8.7,12.9 M14.5,3.2 Q17,5.2 19.9,3.1 M17.2,4.7 Q17,12.5 17.2,19.1 M14.4,20.8 Q17,18.6 20.2,20.8"),
        [Glyph.Monitor] = Path("M4.3,3.8 Q11.6,3 19.7,3.8 Q21.1,4 21.3,5.6 Q21.7,10.1 21.2,15.1 Q21,16.5 19.6,16.7 Q12,17.2 4.3,16.7 Q2.7,16.4 2.7,14.9 Q2.2,9.8 2.7,5.5 Q2.9,4.1 4.3,3.8 Z M12,17 L12,20.5 M7.8,20.7 Q12.1,20.3 16.4,20.7"),
        [Glyph.DiscordBrand] = Path("M8.4,5 Q6.6,4.6 4.8,5.8 C3,8 1.8,12 1.8,16.2 Q4.1,18.7 7.5,19.1 L8.6,17.5 M15.5,5.1 Q17.5,4.5 19.3,5.7 C21,8.4 22,12 22,16.2 Q19.8,18.8 16.5,19.1 L15.3,17.4 M6.9,7 Q12,4.6 17.2,7 M6.5,16.3 Q12,19.2 17.6,16.2 M9.2,12.7 A.85,1.1 0 1 1 7.5,12.6 A.85,1.1 0 1 1 9.2,12.7 Z M16.6,12.7 A.85,1.1 0 1 1 14.9,12.6 A.85,1.1 0 1 1 16.6,12.7 Z"),
    };
    static Geometry Path(string data) { var g=Geometry.Parse(data); g.Freeze(); return g; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Brush,Pen> Pens = new();
    static Pen OutlinePen(Brush ink)
    {
        var p = new Pen(ink,1.53) { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round, LineJoin=PenLineJoin.Round };
        if (ink.IsFrozen) p.Freeze();
        return p;
    }

    internal static void DrawSource(DrawingContext dc, Brush ink, int shortId)
    {
        if (!Masks.TryGetValue(shortId,out var mask))
        {
            string name="Puffy/100069"+shortId.ToString("D4",CultureInfo.InvariantCulture)+".png";
            using var stream=typeof(PuffyIconArt).Assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException("Missing bundled PuffyPack asset: "+name);
            var image=new BitmapImage(); image.BeginInit(); image.CacheOption=BitmapCacheOption.OnLoad;
            image.StreamSource=stream; image.EndInit(); image.Freeze();
            mask=new ImageBrush(image){Stretch=Stretch.Fill,ViewportUnits=BrushMappingMode.Absolute,Viewport=View};
            mask.Freeze(); Masks.Add(shortId,mask);
        }
        dc.PushOpacityMask(mask); dc.DrawRectangle(ink,null,View); dc.Pop();
    }

    internal static void Draw(DrawingContext dc, Brush ink, Glyph kind)
    {
        if (kind == Glyph.Globe) { LanguageGlobeArt.Draw(dc,ink,0,puffy:true); return; }
        if (Sources.TryGetValue(kind,out var id)) {DrawSource(dc,ink,id); return;}
        if (kind is Glyph.Quiet or Glyph.Mid)
        {
            // Original PNG components occupy x=2..37 (body), 41..45, 48..53, and 54..61.
            // Clip only on the transparent component boundary, never scale the body.
            var clip=kind==Glyph.Quiet?QuietClip:MidClip;
            dc.PushClip(clip); DrawSource(dc,ink,1001); dc.Pop(); return;
        }
        dc.DrawGeometry(null,Pens.GetValue(ink,OutlinePen),Paths[kind]);
    }
    static RectangleGeometry Clip(int px) { var r=new RectangleGeometry(new Rect(0,0,px*24d/64,24)); r.Freeze(); return r; }
    static readonly RectangleGeometry QuietClip=Clip(46),MidClip=Clip(54);
}
