using System.Globalization;
using System.Windows;
using Microsoft.Win32;

namespace DynamicIsland;

internal enum DisplayRotation { Default, Counterclockwise90, Inverted, Counterclockwise270 }

static partial class Settings
{
    internal static int Dock(string id) => Math.Clamp(Read("Dock."+id,0),0,3);
    internal static void Dock(string id,int value) => Write("Dock."+id,value);
    // Actual island orientation, separate from the diagram-only monitor preview.
    internal static bool DockInverted(string id) => ReadSwitch("DockInverted."+id,false);
    internal static void DockInverted(string id,bool value) => Write("DockInverted."+id,value);
    internal static int Inches(string id) => Read("Inches."+id,0);
    internal static void Inches(string id,int value) => Write("Inches."+id,value);
    internal static DisplayRotation? DiagramRotation(string id) =>
        Read("DiagramRotation." + id, -1) is >= 0 and <= 3 and var angle ? (DisplayRotation)angle : null;

    internal static void DiagramRotation(string id, DisplayRotation? angle) =>
        Write("DiagramRotation." + id, angle.HasValue ? (int)angle.Value : -1);

    internal static Vector DiagramOffset(string id)
    {
        string[] pair = Read("DiagramOffset." + id, "").Split(';');
        return pair.Length == 2 &&
               int.TryParse(pair[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) &&
               int.TryParse(pair[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y) &&
               x is >= -65536 and <= 65536 && y is >= -65536 and <= 65536 ? new(x, y) : default;
    }

    internal static void DiagramOffset(string id, Vector value) =>
        Write("DiagramOffset." + id, FormattableString.Invariant($"{Math.Round(value.X)};{Math.Round(value.Y)}"),
            RegistryValueKind.String);
}

// Diagram coordinates are never used to place native windows.
internal static class DisplayDiagram
{
    internal static Rect Bounds(DisplayInfo display, DisplayRotation? rotation, Vector offset)
    {
        Rect rect = display.Bounds;
        if (rotation is { } manual)
        {
            // The Windows rectangle has already been rotated. For unknown modes, its aspect ratio
            // tells us only portrait/landscape, never the physical direction.
            bool wasQuarterTurn = display.Rotation is { } system ? IsQuarterTurn(system) : rect.Height > rect.Width;
            if (IsQuarterTurn(manual) != wasQuarterTurn)
                rect = new Rect(rect.TopLeft, new Size(rect.Height, rect.Width));
        }
        rect.Offset(offset);
        return rect;
    }

    static bool IsQuarterTurn(DisplayRotation rotation) => rotation is DisplayRotation.Counterclockwise90 or DisplayRotation.Counterclockwise270;

    internal const double Width = 304, Height = 128;
    const double OuterInset = 2;

    internal static double Scale(Rect area) =>
        Math.Min((Width - 2*OuterInset) / area.Width, (Height - 2*OuterInset) / area.Height);

    internal static Rect[] Project(Rect[] screens)
    {
        if (screens.Length == 0) return [];
        var area = screens.Aggregate(Rect.Union);
        double scale = Scale(area);
        var center = new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
        // Keep the entire arrangement centered using one coordinate scale. Give each
        // bezel a little clearance without subtracting from width and height independently:
        // that would distort portrait or small displays. A lone card uses the whole fit.
        double seam = screens.Length switch { 1 => 0, 2 => 4, _ => 3 };
        Rect[] fitted = screens.Select(rect =>
        {
            double w = rect.Width * scale, h = rect.Height * scale;
            double bezel = 1 - Math.Min(.15, seam / Math.Min(w, h));
            double x = Width / 2 + (rect.Left + rect.Width / 2 - center.X) * scale;
            double y = Height / 2 + (rect.Top + rect.Height / 2 - center.Y) * scale;
            return new Rect(x - w*bezel/2, y - h*bezel/2, w*bezel, h*bezel);
        }).ToArray();
        if (screens.Length is >= 2 and <= 6 && fitted.Any(r => r.Width < 42 || r.Height < 32))
        {
            // In a dense arrangement, give a small monitor enough room for a number
            // and a hit target before spending the rest on exact proportions. Every
            // pair separated on either Windows axis remains separate on that axis.
            var x = FitDenseAxis(screens, fitted, Width, true);
            var y = FitDenseAxis(screens, fitted, Height, false);
            return fitted.Select((_, i) => new Rect(x[i].Start,y[i].Start,x[i].Size,y[i].Size)).ToArray();
        }
        return fitted;
    }

    static (double Start, double Size)[] FitDenseAxis(Rect[] screens,Rect[] fitted,double extent,bool horizontal)
    {
        const double gap = 2.5;
        double Start(Rect r) => horizontal ? r.Left : r.Top;
        double End(Rect r) => horizontal ? r.Right : r.Bottom;
        double Size(Rect r) => horizontal ? r.Width : r.Height;
        int n=screens.Length;
        var order=Enumerable.Range(0,n).OrderBy(i=>Start(screens[i])).ToArray();
        var before=Enumerable.Range(0,n).Select(i=>order.Where(j=>End(screens[j])<=Start(screens[i])).ToArray()).ToArray();
        double edge=extent-OuterInset;
        var minimum=screens.Select(r=>horizontal ? (r.Width>=r.Height ? 46d : 38d) :
            (r.Height>r.Width ? 46d : 32d)).ToArray();
        var preferred=fitted.Select(r=>Size(r)*Math.Max(1,Math.Max(24/r.Width,22/r.Height))).ToArray();
        var sizes=new double[n];
        var latest=new double[n];

        bool Fits(double minimumShare,double stretch)
        {
            foreach (int i in order)
                sizes[i]=minimumShare*minimum[i]+stretch*Math.Max(0,preferred[i]-minimum[i]);
            var ends=new double[n];
            foreach (int i in order)
                ends[i]=before[i].Select(j=>ends[j]+gap).DefaultIfEmpty(OuterInset).Max()+sizes[i];
            return ends.Max()<=edge;
        }

        // Six vertically stacked cards cannot all be 22 DIP tall in a 128 DIP
        // canvas. Only in that case, reduce the minimum just enough to keep all six.
        double low=0, high=1;
        bool minimumFits=Fits(1,0);
        for (int step=0;step<18;step++)
        {
            double mid=(low+high)/2;
            if (minimumFits ? Fits(1,mid) : Fits(mid,0)) low=mid;
            else high=mid;
        }
        if (minimumFits) Fits(1,low);
        else Fits(low,0);

        Array.Fill(latest,edge);
        foreach (int i in order.Reverse())
        {
            latest[i]-=sizes[i];
            foreach (int j in before[i])
                latest[j]=Math.Min(latest[j],latest[i]-gap);
        }

        var positions=new double[n];
        foreach (int i in order)
        {
            double earliest=before[i].Select(j=>positions[j]+sizes[j]+gap).DefaultIfEmpty(OuterInset).Max();
            double ideal=Start(fitted[i])+(Size(fitted[i])-sizes[i])/2;
            positions[i]=Math.Clamp(ideal,earliest,Math.Max(earliest,latest[i]));
        }

        double center=(extent-positions.Min()-positions.Select((start,i)=>start+sizes[i]).Max())/2;
        return positions.Select((start,i)=>(start+center,sizes[i])).ToArray();
    }

    static bool Overlaps(Rect a, Rect b) => a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top;

    // Project the requested position to the closest free slot when it collides.
    // The nearest free rectangle must leave the starting location or meet the edge of a neighbor on each axis.
    internal static Rect Place(Rect desired, IEnumerable<Rect> neighbors, double snap)
    {
        Rect[] other = neighbors.ToArray();
        if (other.Length == 0) return desired;
        Rect area = other.Aggregate(Rect.Union);
        double reach = Math.Max(area.Width, area.Height);
        desired.X = Math.Round(Math.Clamp(desired.X, area.Left - reach - desired.Width, area.Right + reach));
        desired.Y = Math.Round(Math.Clamp(desired.Y, area.Top - reach - desired.Height, area.Bottom + reach));
        bool Free(Rect r) => other.All(b => !Overlaps(r, b));
        if (Free(desired))
        {
            var adjacent = other.SelectMany(b => new Rect[] {
                new(b.Left - desired.Width, desired.Y, desired.Width, desired.Height),
                new(b.Right, desired.Y, desired.Width, desired.Height),
                new(desired.X, b.Top - desired.Height, desired.Width, desired.Height),
                new(desired.X, b.Bottom, desired.Width, desired.Height) })
                .Where(r => (r.TopLeft - desired.TopLeft).Length <= snap && Free(r) &&
                    other.Any(b => (r.Left == b.Right || r.Right == b.Left) && r.Bottom > b.Top && r.Top < b.Bottom ||
                                   (r.Top == b.Bottom || r.Bottom == b.Top) && r.Right > b.Left && r.Left < b.Right))
                .OrderBy(r => (r.TopLeft - desired.TopLeft).LengthSquared).ToArray();
            return adjacent.Length > 0 ? adjacent[0] : desired;
        }

        var xs = other.SelectMany(b => new[] { b.Left - desired.Width, b.Right }).Prepend(desired.X);
        var ys = other.SelectMany(b => new[] { b.Top - desired.Height, b.Bottom }).Prepend(desired.Y);
        return (from x in xs
                from y in ys
                let r = new Rect(x, y, desired.Width, desired.Height)
                where Free(r)
                orderby (r.TopLeft - desired.TopLeft).LengthSquared
                select r).First();
    }
}
