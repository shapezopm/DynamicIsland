namespace DynamicIsland;

// Tiny navigation and selection glyphs have contextual cues, never page-wide
// entrance choreography. The caller chooses the hover/selection source.
internal readonly partial struct OriginalIconArt
{
    internal static bool HasMarkerMotion(Glyph kind) => kind is Glyph.Back or Glyph.Chevron or Glyph.Check;

    bool DrawMarker(Glyph kind)
    {
        if (kind == Glyph.Check)
        {
            // Preserve the recognizable complete check at rest. A newly
            // selected control quickly redraws its two joined legs in order.
            double start = Accent(.015,.07,.52);
            double rise = Travel(.12,.49);
            double first = 1 - start*(1-Travel(.035,.18));
            double second = 1 - start*(1-rise);
            Stroke(4.9,12.2,4.9+4.8*first,12.2+4.8*first,2.55);
            Stroke(9.7,17,9.7+9.65*second,17-9.65*second,2.55);
            return true;
        }
        if (kind is not (Glyph.Back or Glyph.Chevron)) return false;

        // A very small indication of the actual navigation direction.
        double sign = kind == Glyph.Back ? -1 : 1;
        double onset = Accent(.035,.23,.54) - .32*Accent(.40,.63,.97);
        double step = sign*1.6*onset;
        double tail=12-sign*2.65+step, head=12+sign*2.65+step;
        Stroke(tail,6.4,head,12,2.50);
        Stroke(head,12,tail,17.6,2.50);
        return true;
    }
}
