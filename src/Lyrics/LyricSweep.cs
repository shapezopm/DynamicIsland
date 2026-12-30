using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

// Only the current line and the outgoing fade need an opacity mask.
// Measuring a song must not allocate four gradient stops per visual row.
internal sealed class LyricSweep
{
    internal const double Edge = 26;
    const double RowSlack = 0.5;
    readonly double _width, _distance;
    internal double[] Widths { get; }
    internal LinearGradientBrush[] Masks { get; }

    internal LyricSweep(FormattedText text, int rows, bool karaoke)
    {
        _width = text.MaxTextWidth;
        Widths = MeasureWidths(text, rows, karaoke);
        _distance = Widths.Sum() + Edge * rows;
        Masks = new LinearGradientBrush[rows];
        for (int i = 0; i < rows; i++)
        {
            Masks[i] = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                EndPoint = new Point(_width, 0),
                GradientStops =
                {
                    new GradientStop(Colors.Black, 0), new GradientStop(Colors.Black, 0),
                    new GradientStop(Colors.Black, 1), new GradientStop(Colors.Black, 1)
                }
            };
        }
    }

    internal static double[] MeasureWidths(FormattedText text, int rows, bool karaoke)
    {
        if (karaoke && rows == 1) return [text.Width];
        var widths = new double[rows];
        if (text.BuildHighlightGeometry(new Point()) is not { } layout) return widths;
        if (karaoke)
        {
            // Adjacent wrapped lines can share one outline. Sample their midpoints.
            for (int i = 0; i < rows; i++)
            {
                var strip = new RectangleGeometry(new Rect(0, (i + 0.5) * text.LineHeight, text.MaxTextWidth, 1));
                var bounds = Geometry.Combine(layout, strip, GeometryCombineMode.Intersect, null).Bounds;
                widths[i] = bounds.IsEmpty ? text.Width : bounds.Right;
            }
        }
        else
        {
            Rect bounds = layout.Bounds;
            foreach (var figure in layout.GetFlattenedPathGeometry().Figures)
            foreach (Point point in figure.Points())
            {
                if (point.Y < bounds.Top + RowSlack) widths[0] = Math.Max(widths[0], point.X);
                if (point.Y > bounds.Bottom - RowSlack) widths[^1] = Math.Max(widths[^1], point.X);
            }
        }
        return widths;
    }

    internal void Update(double progress, double unsung, Color? sungColor = null)
    {
        double remainingOpacity = Math.Clamp(unsung, 0, 1);
        Color baseInk = sungColor.HasValue ? Colors.White : Colors.Black;
        Color rest = baseInk.WithAlpha(remainingOpacity);
        Color sung = sungColor.HasValue
            ? LyricFxPaint.LetterColor(sungColor.Value, Math.Clamp((1 - remainingOpacity) / (1 - KaraokeLyric.ActiveUnsungOpacity), 0, 1))
            : baseInk;
        double at = Math.Clamp(progress, 0, 1) * _distance;
        for (int i = 0; i < Masks.Length; i++)
        {
            double span = Widths[i] + Edge;
            double from = Math.Clamp(at, 0, span) - Edge;
            // Keep wrapped rows before/after the front entirely sung/unsung, including glyph overhang.
            Color leading = sungColor.HasValue && at <= 0 ? rest : sung;
            Color trailing = sungColor.HasValue && (at >= span - 1e-6 || progress >= 1) ? sung : rest;
            at -= span;
            var stops = Masks[i].GradientStops;
            double left = Math.Clamp(from / _width, 0, 1);
            double right = Math.Clamp((from + Edge) / _width, 0, 1);
            if (stops[1].Offset != left) stops[1].Offset = left;
            if (stops[2].Offset != right) stops[2].Offset = right;
            if (stops[0].Color != leading) stops[0].Color = stops[1].Color = leading;
            if (stops[2].Color != trailing) stops[2].Color = stops[3].Color = trailing;
        }
    }
}
