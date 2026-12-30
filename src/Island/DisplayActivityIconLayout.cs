using System;

namespace DynamicIsland;

// Pure geometry for the decorative, non-interactive activity marks in a monitor.
// Callers reserve the number and island marker before giving us the remaining area.
internal readonly record struct DisplayActivityIconLayout(int Columns, int Rows, double CellSize)
{
    internal const double PreferredMinimumCell = 14;
    internal const double AbsoluteMinimumCell = 10.5;
    internal bool IsVisible => Columns > 0;
    internal double GlyphSize => CellSize * .74;
    internal double Width => Columns * CellSize;
    internal double Height => Rows * CellSize;

    internal static DisplayActivityIconLayout Plan(double availableWidth,double availableHeight,int count,bool solo)
    {
        if (count is <= 0 or > 64 || !double.IsFinite(availableWidth) || !double.IsFinite(availableHeight)
            || availableWidth <= 0 || availableHeight <= 0) return default;
        double maxCell = solo ? 23 : 18;
        DisplayActivityIconLayout best = default;
        // Six marks use 6×1, 3×2, 2×3, or 1×6. Exact divisors guarantee
        // balanced rows, so no lone icon wraps into a second row.
        // Prefer a complete readable horizontal row, then the fewest
        // readable equal rows. If none meets the preferred size, pick
        // the biggest possible square grid above the absolute legibility floor.
        for (int columns = count; columns >= 1; columns--)
        {
            if (count % columns != 0) continue;
            int rows = count / columns;
            double cell = Math.Min(maxCell, Math.Min(availableWidth / columns,availableHeight / rows));
            // Round down to stabilize fractional WPF measure and never exceed the viewport.
            cell = Math.Floor(cell * 4) / 4;
            if (cell >= PreferredMinimumCell) return new(columns,rows,cell);
            if (cell >= AbsoluteMinimumCell && cell > best.CellSize) best = new(columns,rows,cell);
        }
        // Tiny monitor diagrams keep their number/marker; the full card list
        // underneath still exposes all six activities instead of clipping glyphs.
        return best;
    }
}

