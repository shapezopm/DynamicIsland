using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

// These are roles of individual controls, not overrides for a globally reused Glyph.
public enum PuffyRole
{
    None, DiscordCall, DiscordMoves, DiscordMention, Serein, Operations, KaraokeProgress, IconSets,
    KaraokeBar, ColorRim, MiniProgress, TextEffects, OutlineColor, DiscordJoined, DiscordLeft,
}

public static class PuffyGlyphRole
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.RegisterAttached(
        "Kind", typeof(PuffyRole), typeof(PuffyGlyphRole),
        new FrameworkPropertyMetadata(PuffyRole.None, FrameworkPropertyMetadataOptions.AffectsRender));

    public static PuffyRole GetKind(DependencyObject target) => (PuffyRole)target.GetValue(KindProperty);
    public static void SetKind(DependencyObject target, PuffyRole value) => target.SetValue(KindProperty, value);

    const double LineWeight = 1.65;
    static readonly ConditionalWeakTable<Brush, Pen> Pens = new();
    static Pen MakePen(Brush ink)
    {
        var pen = new Pen(ink, LineWeight) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        if (ink.IsFrozen) pen.Freeze();
        return pen;
    }

    static Geometry Path(string data)
    {
        var path = Geometry.Parse(data);
        path.Freeze();
        return path;
    }

    static readonly Geometry
        Moves = Path("M9,7.7 H20.1 M17.4,4.7 L20.6,7.7 L17.4,10.7 M15,16.3 H3.9 M6.6,13.3 L3.4,16.3 L6.6,19.3"),
        At = Path("M15,10.5 C15,8.5 13.6,7.1 11.6,7.1 C9.3,7.1 8,9.1 8,11.4 C8,13.7 9.5,15.2 11.4,15.2 C13.4,15.2 14.7,13.5 15,10.5 M15.3,8.2 L15,12.9 C15,14.4 15.9,15.3 17.2,15.3 C20.1,15.3 20.7,11.9 20.2,9.6 C19.4,5.6 16.3,3.8 12,3.8 C6.9,3.8 3.4,7.4 3.4,12.2 C3.4,17.1 6.9,20.3 12,20.3 C13.8,20.3 15.3,20 16.7,19.3"),
        Serein = Path("M7.4,6.2 V3.1 M12.1,6.2 V3.1 M4.4,6.4 H15.2 V8.5 C15.2,11.6 12.9,13.2 9.8,13.2 C6.7,13.2 4.4,11.6 4.4,8.5 Z M9.8,13.3 V16 Q9.8,20.1 14,20.1 H16.4 C18.6,20.1 20.1,18.6 20.1,16.5 V14.8 M18,12.7 H22.1"),
        Operations = Path("M4.6,4.7 Q10.8,4.3 18.8,4.7 Q20.8,4.9 20.8,7.1 L20.8,16.8 Q20.8,19.1 18.7,19.3 Q11,19.7 4.5,19.2 Q3.3,19.1 3.2,17.1 L3.2,7 Q3.2,5 4.6,4.7 Z M7.2,9.2 H7.3 M10.5,9.2 H16.6 M7.2,14.8 H7.3 M10.5,14.8 H14.4"),
        KaraokeProgress = Path("M4.1,5.5 Q11.7,5.1 19.9,5.5 M4.1,10 Q9,9.6 14.2,10 M4.1,16.5 H6.5 M12.1,16.5 H19.9 M12.1,16.5 A2.8,2.7 0 1 1 6.5,16.5 A2.8,2.7 0 1 1 12.1,16.5 Z"),
        Icons = Path("M6.7,19.2 H5.4 Q3.1,19.2 3.1,16.8 V7 Q3.1,4.5 5.5,4.5 H15.2 M10.5,7.3 Q14.6,7 18.6,7.3 Q20.8,7.5 20.9,9.8 V18.4 Q20.8,20.8 18.5,20.8 H10.6 Q8.1,20.8 8.1,18.6 V9.8 Q8.1,7.5 10.5,7.3 Z M14.5,10.6 Q15,13.1 18,14 Q15.1,14.8 14.5,17.5 Q13.8,14.9 11.1,14 Q13.8,13.1 14.5,10.6 Z"),
        KaraokeBar = Path("M4.1,7.4 H7.5 M10.5,7.4 H13.7 M16.7,7.4 H19.9 M5.9,12.4 Q12,12 18.1,12.4 C22.1,12.5 22.1,18.4 18.1,18.6 Q12,18.9 5.9,18.6 C1.9,18.4 1.9,12.5 5.9,12.4 Z M7.2,15.5 H13.4"),
        Rim = Path("M7.1,5.5 Q12.1,5 16.9,5.5 C24.2,5.9 24.2,18.1 16.9,18.5 Q12,19 7.1,18.5 C-.2,18.1 -.2,5.9 7.1,5.5 Z M7.3,8.7 H16.7 C20.4,8.7 20.4,15.3 16.7,15.3 H7.3 C3.6,15.3 3.6,8.7 7.3,8.7 Z"),
        MiniProgress = Path("M6.7,6.2 Q12.1,5.8 17.3,6.2 C23.1,6.5 23.1,17.7 17.3,18 Q12,18.5 6.7,18 C.9,17.7 .9,6.5 6.7,6.2 Z M6.8,13.7 H17.5 M6.8,10.4 H10.2 M12.9,10.4 H14.4"),
        TextEffects = Path("M3.3,19.3 H8.1 M5.7,18.6 V7.5 M2.3,8.8 V6.8 H11.2 V8.8 M16.7,4 Q17.2,7.2 20.7,8 Q17.3,8.7 16.7,12 Q15.9,8.7 12.7,8 Q15.9,7.2 16.7,4 Z M17.5,17.2 H20.9 M19.2,15.5 V18.9"),
        Join = Path("M10,5.1 A3.1,3.1 0 1 1 3.8,5.1 A3.1,3.1 0 1 1 10,5.1 Z M2.7,18.9 V16.8 C2.7,13.9 4.3,12.1 7,12.1 C9.7,12.1 11.4,14 11.4,16.8 V18.9 M21.5,14.8 H14.8 M17.8,11.8 L14.5,14.8 L17.8,17.8"),
        Leave = Path("M10,5.1 A3.1,3.1 0 1 1 3.8,5.1 A3.1,3.1 0 1 1 10,5.1 Z M2.7,18.9 V16.8 C2.7,13.9 4.3,12.1 7,12.1 C9.7,12.1 11.4,14 11.4,16.8 V18.9 M14.6,14.8 H21.3 M18.3,11.8 L21.6,14.8 L18.3,17.8");

    // Notification title Paths use Fill, so widen the stable join/leave ink once.
    static readonly Geometry FilledJoin = Filled(Join), FilledLeave = Filled(Leave);
    static Geometry Filled(Geometry centerline)
    {
        var filled = centerline.GetWidenedPathGeometry(new Pen(Brushes.White, 2.45)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        filled.Freeze();
        return filled;
    }

    internal static Geometry? NoticeMark(PuffyRole role) => role switch
    {
        PuffyRole.DiscordJoined => FilledJoin,
        PuffyRole.DiscordLeft => FilledLeave,
        _ => null,
    };
    internal static Geometry MentionMark => At;

    internal static bool TryDraw(DrawingContext dc, Brush ink, PuffyRole role)
    {
        // Original Puffy 1.1 art only where its label and silhouette match exactly.
        if (role == PuffyRole.DiscordCall) { PuffyIconArt.DrawSource(dc, ink, 1044); return true; }
        if (role == PuffyRole.OutlineColor) { PuffyIconArt.DrawSource(dc, ink, 978); return true; }
        Geometry? art = role switch
        {
            PuffyRole.DiscordMoves => Moves, PuffyRole.DiscordMention => At, PuffyRole.Serein => Serein,
            PuffyRole.Operations => Operations, PuffyRole.KaraokeProgress => KaraokeProgress, PuffyRole.IconSets => Icons,
            PuffyRole.KaraokeBar => KaraokeBar, PuffyRole.ColorRim => Rim, PuffyRole.MiniProgress => MiniProgress,
            PuffyRole.TextEffects => TextEffects, PuffyRole.DiscordJoined => Join, PuffyRole.DiscordLeft => Leave,
            _ => null,
        };
        if (art is null) return false;
        dc.DrawGeometry(null, Pens.GetValue(ink, MakePen), art);
        return true;
    }
}
