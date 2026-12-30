using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland;

public sealed class Goo : FrameworkElement
{
    const double RimWidth = 1;
    const double TearGap = 7.5;
    const double NeckGrip = 0.5;
    const double NeckHandle = 2.4;
    const double Tolerance = 0.02;
    const byte TintedAlpha = 0x8C;
    const double HazeOpacity = 0.14;
    const byte GlassAlpha = 0x99;

    static readonly Color PlainRim = Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF);
    static readonly double[] HazeReach = [2, 3, 4];
    static readonly (double At, double Level)[] FlashFrames = [(0, 0), (0.04, 1), (0.13, 0.3), (0.19, 0.9), (0.5, 0), (1, 0)];

    readonly SolidColorBrush _rim = new(PlainRim), _fill = new(Colors.Black);
    readonly Light _flash = new();
    readonly Pen _edge;

    Rect _pill = Rect.Empty, _bubble = Rect.Empty, _oppositeBubble = Rect.Empty, _clockRail = Rect.Empty;
    double _radius, _bubbleOpacity = 1, _clockRailOpacity = 1;
    bool _bubbleDetached;
    bool _flashing;

    internal bool HolidayRim { get; private set; }
    Geometry? _winterMask;
    internal Rect HolidayBubble=>_bubble;
    internal Rect HolidayVoice=>_oppositeBubble;
    internal Rect HolidayClock=>_clockRail;
    internal void SetHolidayRims(bool all,Geometry? mask)
    {
        if(HolidayRim==all && ReferenceEquals(mask,_winterMask))return;
        HolidayRim=all;_winterMask=mask;
        InvalidateVisual();
    }
    public Goo() => _edge = new Pen(_rim, 2 * RimWidth) { LineJoin = PenLineJoin.Round };

    public void Tint(Color? color, Duration time)
    {
        Color to = color is { } c ? Color.FromArgb(TintedAlpha, c.R, c.G, c.B) : PlainRim;
        _rim.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, time));
    }

    public (Rect Box, double Radius) PillInside => Inside(_pill, _radius);

    public (Rect Box, double Radius) BubbleInside => Inside(_bubble, _bubble.Height / 2);
    public (Rect Box, double Radius) OppositeBubbleInside => Inside(_oppositeBubble, _oppositeBubble.Height / 2);
    public (Rect Box, double Radius) ClockRailInside => Inside(_clockRail, _clockRail.Height / 2);

    public void Thin(bool glass, Duration time, Action thinned)
    {
        var fade = new ColorAnimation(glass && Settings.TransparentGlass ? GlassSession.TransparentColor :
            glass && Settings.LiquidGlass ? Color.FromArgb(154, 12, 13, 16) : Color.FromArgb(glass ? GlassAlpha : byte.MaxValue, 0, 0, 0), time);
        fade.Completed += (_, _) => thinned();
        _fill.BeginAnimation(SolidColorBrush.ColorProperty, fade);
    }

    public void StartFlashing(Color color, TimeSpan round)
    {
        _flashing = true;
        InvalidateVisual();
        _flash.Edge.Color = _flash.Mist.Color = color;
        _flash.Edge.BeginAnimation(Brush.OpacityProperty, Flashes(1));
        _flash.Mist.BeginAnimation(Brush.OpacityProperty, Flashes(HazeOpacity));

        DoubleAnimationUsingKeyFrames Flashes(double share)
        {
            var flashes = new DoubleAnimationUsingKeyFrames { Duration = round, RepeatBehavior = RepeatBehavior.Forever, FillBehavior = FillBehavior.Stop };
            foreach ((double at, double level) in FlashFrames)
                flashes.KeyFrames.Add(new LinearDoubleKeyFrame(level * share, KeyTime.FromPercent(at)));
            return flashes;
        }
    }

    public void StopFlashing()
    {
        if (!_flashing) return;
        _flashing = false;
        _flash.Edge.BeginAnimation(Brush.OpacityProperty, null);
        _flash.Mist.BeginAnimation(Brush.OpacityProperty, null);
        InvalidateVisual();
    }

    Geometry? _outerPill;
    public void SetShape(Rect pill, double radius, Rect bubble, Rect oppositeBubble, double bubbleOpacity, bool bubbleDetached,
        Rect clockRail, double clockRailOpacity, Geometry? outerPill = null)
    {
        bool sameContour = outerPill == _outerPill && pill == _pill && radius == _radius && bubble == _bubble
            && oppositeBubble == _oppositeBubble && bubbleDetached == _bubbleDetached && clockRail == _clockRail;
        if (sameContour && bubbleOpacity == _bubbleOpacity && clockRailOpacity == _clockRailOpacity) return;
        if (!sameContour) _contoursDirty = true;
        _outerPill = outerPill;
        _pill = pill;
        _radius = radius;
        _bubble = bubble;
        _oppositeBubble = oppositeBubble;
        _bubbleOpacity = bubbleOpacity;
        _bubbleDetached = bubbleDetached;
        _clockRail = clockRail;
        _clockRailOpacity = clockRailOpacity;
        InvalidateVisual();
    }

    // Cache only the current contours, never a history of spring positions. Glass samples,
    // detached-rail opacity and a holiday rim switch can repaint an unchanged silhouette.
    struct Contour
    {
        internal Geometry? Body;
        internal GeometryGroup? Rim;
        internal Contour(Geometry body) { Body = body; Rim = null; }
    }
    bool _contoursDirty = true;
    Contour _mainContour, _clockContour, _bubbleContour, _oppositeContour;
    Geometry? _mainOuter;

    protected override void OnRender(DrawingContext dc)
    {
        GlassSession.BeginFrame(this);
        if (_pill.IsEmpty) return;
        if (_contoursDirty)
        {
            Geometry body = Outline(_pill, _radius);
            _clockContour = _clockRail.IsEmpty ? default : new(Outline(_clockRail, _clockRail.Height / 2));
            _bubbleContour = _oppositeContour = default;
            if (_bubbleDetached)
            {
                if (!_bubble.IsEmpty) _bubbleContour = new(Outline(_bubble, _bubble.Height / 2));
            }
            else body = AddBubble(body, _bubble, ref _bubbleContour);
            body = AddBubble(body, _oppositeBubble, ref _oppositeContour);
            _mainContour = new(body);
            _mainOuter = (_bubbleDetached || _bubble.IsEmpty) && _oppositeBubble.IsEmpty ? _outerPill : null;
            _contoursDirty = false;
        }
        DrawDetachedBubble(dc, ref _clockContour, _clockRailOpacity);
        if (_bubbleDetached) DrawDetachedBubble(dc, ref _bubbleContour, _bubbleOpacity);
        else DrawBody(dc, ref _bubbleContour);
        DrawBody(dc, ref _oppositeContour);
        DrawBody(dc, ref _mainContour, _mainOuter);
    }

    void DrawDetachedBubble(DrawingContext dc, ref Contour contour, double opacity)
    {
        if (contour.Body is null) return;
        dc.PushOpacity(opacity);
        DrawBody(dc, ref contour);
        dc.Pop();
    }

    Geometry AddBubble(Geometry body, Rect box, ref Contour separate)
    {
        if (box.IsEmpty) return body;
        Geometry bubble = Outline(box, box.Height / 2);
        Geometry? neck = CreateNeck(box);
        if (neck == null && !_pill.IntersectsWith(box))
        {
            separate = new(bubble);
            return body;
        }

        body = Union(body, bubble);
        return neck != null ? Union(body, neck) : body;
    }

    public static Geometry Union(Geometry a, Geometry b) =>
        Geometry.Combine(a, b, GeometryCombineMode.Union, null, Tolerance, ToleranceType.Absolute);

    readonly Pen _innerLight = new(new LinearGradientBrush(Color.FromArgb(30,255,255,255),Color.FromArgb(10,255,245,230),75),5);
    readonly Pen _rimLight = new(new LinearGradientBrush(new GradientStopCollection {
        new(Color.FromArgb(96,255,255,255),0), new(Color.FromArgb(18,240,250,255),.38),
        new(Color.FromArgb(8,255,255,255),.68), new(Color.FromArgb(68,240,249,255),1)},64),1.6);
    internal void Refract(Color color)
    {
        var edge=(LinearGradientBrush)_rimLight.Brush;
        edge.GradientStops[2].Color=Color.FromArgb(32,color.R,color.G,color.B);
    }

    void DrawRim(DrawingContext dc,Brush? brush,Pen? pen,Geometry shape)
    {
        if(HolidayRim)return;
        if(_winterMask!=null)dc.PushClip(_winterMask);
        dc.DrawGeometry(brush,pen,shape);
        if(_winterMask!=null)dc.Pop();
    }

    void DrawBody(DrawingContext dc, ref Contour contour, Geometry? outer = null)
    {
        if (contour.Body is not {} body) return;
        // With full tinsel and no flash, not a single draw uses the normal rim.
        if (!HolidayRim || _flashing)
        {
            if (contour.Rim is not {} rim)
            {
                rim = new GeometryGroup { FillRule = FillRule.EvenOdd };
                Geometry ringOuter;
                if (outer is not null) ringOuter = outer;
                else
                {
                    Rect around = body.Bounds;
                    around.Inflate(2 * RimWidth, 2 * RimWidth);
                    ringOuter = new RectangleGeometry(around);
                }
                rim.Children.Add(ringOuter);
                rim.Children.Add(body);
                contour.Rim = rim;
            }
            if (outer is not null)
            {
                DrawRim(dc,_rim,null,rim);
                if (_flashing) dc.DrawGeometry(_flash.Edge,null,rim);
            }
            else
            {
                dc.PushClip(rim);
                DrawRim(dc,null,_edge,body);
                if (_flashing) dc.DrawGeometry(null,_flash.Line,body);
                dc.Pop();
            }
        }
        if (GlassSession.Draw(dc, body, this)) return;
        dc.DrawGeometry(_fill, null, body);
        if (Settings.GlassEnabled && Settings.LiquidGlass)
        {
            dc.PushClip(body);
            dc.DrawGeometry(null, _innerLight, body);
            dc.DrawGeometry(null, _rimLight, body);
            dc.Pop();
        }
        if (_flashing)
            foreach (Pen mist in _flash.Mists) dc.DrawGeometry(null, mist, body);
    }

    sealed class Light
    {
        public readonly SolidColorBrush Edge = new(Colors.White) { Opacity = 0 }, Mist = new(Colors.White) { Opacity = 0 };
        public readonly Pen Line;
        public readonly Pen[] Mists;

        public Light()
        {
            Line = new Pen(Edge, 2 * RimWidth) { LineJoin = PenLineJoin.Round };
            Mists = HazeReach.Select(reach => new Pen(Mist, 2 * reach) { LineJoin = PenLineJoin.Round }).ToArray();
        }
    }

    static Geometry Outline(Rect rect, double radius)
    {
        (Rect box, double r) = Inside(rect, radius);
        return Squircle.Of(box, r);
    }

    static (Rect Box, double Radius) Inside(Rect rect, double radius)
    {
        if (rect.IsEmpty) return (rect, 0);
        rect.Inflate(-Math.Min(RimWidth, rect.Width / 2), -Math.Min(RimWidth, rect.Height / 2));
        return (rect, Math.Max(radius - RimWidth, 0));
    }

    Geometry? CreateNeck(Rect bubble)
    {
        bool leading = bubble.Left + bubble.Width / 2 < _pill.Left + _pill.Width / 2;
        double radius = bubble.Height / 2;
        var c1 = new Point(leading ? _pill.Left + _radius : _pill.Right - _radius, _pill.Top + _radius);
        var c2 = new Point(leading ? bubble.Right - radius : bubble.Left + radius, bubble.Top + radius);
        return (leading ? c2.X < c1.X : c2.X > c1.X)
            ? Neck(c1, _radius - RimWidth, c2, radius - RimWidth, TearGap) : null;
    }

    public static Geometry? Neck(Point c1, double r1, Point c2, double r2, double tearGap)
    {
        Vector between = c2 - c1;
        double d = between.Length, gap = d - r1 - r2;
        if (r1 <= 0 || r2 <= 0 || d <= Math.Abs(r1 - r2) || gap >= tearGap) return null;

        double u1 = 0, u2 = 0;
        if (gap < 0)
        {
            u1 = Math.Acos(Math.Clamp((r1 * r1 + d * d - r2 * r2) / (2 * r1 * d), -1, 1));
            u2 = Math.Acos(Math.Clamp((r2 * r2 + d * d - r1 * r1) / (2 * r2 * d), -1, 1));
        }

        double grip = NeckGrip * (1 - Math.Clamp(gap / tearGap, 0, 1));
        double axis = Math.Atan2(between.Y, between.X), wide = Math.Acos((r1 - r2) / d);
        double a1 = axis + u1 + (wide - u1) * grip, a2 = axis - u1 - (wide - u1) * grip;
        double a3 = axis + Math.PI - u2 - (Math.PI - u2 - wide) * grip, a4 = axis - Math.PI + u2 + (Math.PI - u2 - wide) * grip;
        Point p1 = PointOnCircle(c1, a1, r1), p2 = PointOnCircle(c1, a2, r1), p3 = PointOnCircle(c2, a3, r2), p4 = PointOnCircle(c2, a4, r2);

        double reach = Math.Min(grip * NeckHandle, (p1 - p3).Length / (r1 + r2)) * Math.Min(1, 2 * d / (r1 + r2));
        const double Quarter = Math.PI / 2;
        var neck = new StreamGeometry();
        using (StreamGeometryContext g = neck.Open())
        {
            g.BeginFigure(p1, true, true);
            g.BezierTo(PointOnCircle(p1, a1 - Quarter, r1 * reach), PointOnCircle(p3, a3 + Quarter, r2 * reach), p3, true, true);
            g.LineTo(p4, true, true);
            g.BezierTo(PointOnCircle(p4, a4 - Quarter, r2 * reach), PointOnCircle(p2, a2 + Quarter, r1 * reach), p2, true, true);
        }
        return neck;
    }

    static Point PointOnCircle(Point center, double angle, double radius) =>
        new(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
}
