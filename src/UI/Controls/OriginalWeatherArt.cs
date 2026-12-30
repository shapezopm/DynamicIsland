using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

// Reference behavior: Dynamic Island 1.31.1, MenuArt weather family.
// Geometry is constructed here from native WPF primitives; no assets are imported.
internal static class OriginalWeatherArt
{
    static readonly Geometry Sun = ComposeSun();
    static readonly Geometry Moon = Cut(new EllipseGeometry(new Point(12.2, 12), 10, 10),
        new EllipseGeometry(new Point(20, 5.5), 9.5, 9.5));
    static readonly Geometry Cloud = ComposeCloud();
    static readonly Geometry SkyWindow = ComposeSkyWindow();
    static readonly Geometry Bolt = Polygon((10.1, 15.9), (15.2, 15.9), (13.1, 18.6), (16.1, 18.6),
        (9, 23.1), (10.8, 20), (8, 20));
    static readonly Geometry Gleam = ComposeGleam();

    internal static bool Draw(DrawingContext dc, Brush brush, Glyph kind, double time)
    {
        bool stacked = kind is Glyph.CloudSun or Glyph.CloudMoon;
        if (kind is not (Glyph.Sun or Glyph.Moon or Glyph.Cloud or Glyph.CloudSun or Glyph.CloudMoon
            or Glyph.Fog or Glyph.Rain or Glyph.Snow or Glyph.Storm))
            return false;

        double rise = Beat(time, 0, .55, 1.21);
        if (kind is Glyph.Sun or Glyph.Moon || stacked)
        {
            if (stacked)
            {
                dc.PushTransform(new MatrixTransform(.63, 0, 0, .63, 8.5 + rise, .8 - 1.2 * rise));
                dc.PushClip(SkyWindow);
            }

            if (kind is Glyph.Sun or Glyph.CloudSun)
            {
                dc.PushTransform(new RotateTransform(90 * Smooth(time, 0, 1.12), 12, 12));
                dc.DrawGeometry(brush, null, Sun);
                dc.Pop();
            }
            else
            {
                double tilt = -18 * rise + 7 * Beat(time, .55, 1.0, 1.37);
                dc.PushTransform(new RotateTransform(tilt, 12, 12));
                dc.DrawGeometry(brush, null, Moon);
                dc.Pop();
                if (rise > .001)
                {
                    double size = 4 * rise;
                    dc.PushTransform(new MatrixTransform(size, 0, 0, size, 17, 7));
                    dc.DrawGeometry(brush, null, Gleam);
                    dc.Pop();
                }
            }
            if (!stacked) return true;
            dc.Pop();
            dc.Pop();
        }

        double cloudHeight = stacked ? 3 : kind == Glyph.Cloud ? 0 : -4;
        dc.PushTransform(new TranslateTransform(-rise, cloudHeight - rise));
        dc.DrawGeometry(brush, null, Cloud);
        dc.Pop();

        switch (kind)
        {
            case Glyph.Storm:
                double flash = Beat(time, 0, .28, .6) + Beat(time, .6, .81, 1.16);
                dc.PushTransform(new ScaleTransform(1 + .60 * flash, 1 + .24 * flash, 12, 17));
                dc.DrawGeometry(brush, null, Bolt);
                dc.Pop();
                break;
            case Glyph.Fog:
                dc.DrawRoundedRectangle(brush, null, new Rect(4 + 2 * rise, 16.5, 16, 2), .5, .5);
                dc.DrawRoundedRectangle(brush, null, new Rect(6 - 3 * rise, 20, 12, 2), .5, .5);
                break;
            case Glyph.Rain:
            case Glyph.Snow:
                for (int i = 0; i < 3; i++)
                {
                    double delay = .13 * i;
                    double drop = Beat(time, delay, .37 + delay, .83 + delay);
                    double x = 6 + i * 6, y = 18.5 + 2.7 * drop;
                    if (kind == Glyph.Snow)
                    {
                        dc.DrawEllipse(brush, null, new Point(x - drop, y), 1.65, 1.65);
                    }
                    else
                    {
                        dc.PushTransform(new RotateTransform(18, x, y));
                        dc.DrawRoundedRectangle(brush, null, new Rect(x - 1.2, y - 2, 2.4, 4), 1, 1);
                        dc.Pop();
                    }
                }
                break;
        }
        return true;
    }

    static double Smooth(double time, double first, double last)
    {
        double u = Math.Clamp((time - first) / (last - first), 0, 1);
        return u * u * (3 - 2 * u);
    }

    static double Beat(double time, double first, double crest, double last) =>
        Smooth(time, first, crest) - Smooth(time, crest, last);

    static Geometry ComposeSun()
    {
        var symbol = new GeometryGroup { FillRule = FillRule.Nonzero };
        symbol.Children.Add(new EllipseGeometry(new Point(12, 12), 5.9, 5.9));
        for (int ray = 0; ray < 8; ray++)
        {
            symbol.Children.Add(new RectangleGeometry(new Rect(10.85, 1, 2.3, 3.5), .55, .55,
                new RotateTransform(ray * 45, 12, 12)));
        }
        return Seal(symbol);
    }

    static Geometry ComposeCloud()
    {
        Geometry outline = new GeometryGroup
        {
            FillRule = FillRule.Nonzero,
            Children =
            {
                new EllipseGeometry(new Point(5.8, 14), 4.9, 5),
                new EllipseGeometry(new Point(11.6, 11.3), 7, 6.3),
                new EllipseGeometry(new Point(18, 14.4), 4.65, 4.6),
                new RectangleGeometry(new Rect(5.8, 11.3, 12.2, 7.7)),
            },
        };
        return Seal(outline);
    }

    static Geometry ComposeSkyWindow()
    {
        var clip = new StreamGeometry();
        using (var ctx = clip.Open())
        {
            ctx.BeginFigure(new Point(0, 0), true, true);
            ctx.LineTo(new Point(24, 0), true, false);
            ctx.LineTo(new Point(24, 24), true, false);
            ctx.LineTo(new Point(20.2, 24), true, false);
            ctx.QuadraticBezierTo(new Point(17.7, 15.2), new Point(11.3, 14), true, false);
            ctx.QuadraticBezierTo(new Point(8.3, 8.2), new Point(0, 8), true, false);
        }
        return Seal(clip);
    }

    static Geometry ComposeGleam()
    {
        var star = new StreamGeometry();
        using (var ctx = star.Open())
        {
            ctx.BeginFigure(new Point(0, -1), true, true);
            ctx.QuadraticBezierTo(new Point(.14, -.14), new Point(1, 0), true, false);
            ctx.QuadraticBezierTo(new Point(.14, .14), new Point(0, 1), true, false);
            ctx.QuadraticBezierTo(new Point(-.14, .14), new Point(-1, 0), true, false);
            ctx.QuadraticBezierTo(new Point(-.14, -.14), new Point(0, -1), true, false);
        }
        return Seal(star);
    }

    static Geometry Polygon(params (double X, double Y)[] vertices)
    {
        var shape = new StreamGeometry();
        using (var ctx = shape.Open())
        {
            ctx.BeginFigure(new Point(vertices[0].X, vertices[0].Y), true, true);
            for (int i = 1; i < vertices.Length; i++)
                ctx.LineTo(new Point(vertices[i].X, vertices[i].Y), true, false);
        }
        return Seal(shape);
    }

    static Geometry Cut(Geometry silhouette, Geometry hole) =>
        Seal(new CombinedGeometry(GeometryCombineMode.Exclude, silhouette, hole));

    static Geometry Seal(Geometry shape)
    {
        shape.Freeze();
        return shape;
    }
}
