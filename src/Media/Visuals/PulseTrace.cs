using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

sealed class PulseTrace
{
    const double HistorySeconds = 25, AheadSeconds = .45;
    readonly record struct Beat(double At, Point[] Shape)
    {
        internal double Start => At + Shape[0].X;
        internal double End => At + Shape[^1].X;
    }

    readonly List<Beat> _beats = [];
    readonly PulsePreset _preset;
    uint _seed;
    double _time = .44;
    double _nextBeat = -HistorySeconds;

    internal PulseTrace()
    {
        _preset = PulsePreset.Active;
        _seed = _preset.Seed;
        Advance(0);
    }

    internal void Advance(double dt)
    {
        _time += dt;
        while (_nextBeat <= _time + AheadSeconds)
        {
            _beats.Add(new Beat(_nextBeat, CreateBeat()));
            double interval = 60 / _preset.Bpm * (1 + (Next() * 2 - 1) * _preset.Jitter / 100);
            _nextBeat += Math.Max(.21, interval * (Next() < _preset.Doubles / 100 ? .57 : 1));
        }
        while (_beats.Count > 1 && _beats[0].End < _time - HistorySeconds)
            _beats.RemoveAt(0);
    }

    // Same seeded sequence as the browser studio, including its 32-bit wraparound.
    double Next()
    {
        unchecked
        {
            _seed += 0x6d2b79f5;
            uint x = (_seed ^ (_seed >> 15)) * (1 | _seed);
            x ^= x + (x ^ (x >> 7)) * (61 | x);
            return (x ^ (x >> 14)) / 4294967296.0;
        }
    }

    Point[] CreateBeat()
    {
        double Vary(double range) => 1 + (Next() * 2 - 1) * range * (_preset.Variety / 100);
        double large = Next() < _preset.Accent / 100 ? 1.23 : 1;
        double width = _preset.Span / 100 * Vary(.30);
        double height = _preset.Height * large * Vary(.36);
        double tail = _preset.Tail / 100 * Vary(.26);
        double pEnd = -.081 * width - .025;
        double p = _preset.P / 100 * Vary(.52);
        double s = _preset.S / 100 * Vary(.42);
        double t = _preset.T / 100 * Vary(.46);
        double q = _preset.Q / 100 * Vary(.35);
        double sEnd = .102 * width;
        return
        [
            new(pEnd - .18, 0), new(pEnd - .13, -.24 * p * height),
            new(pEnd - .088, -p * height), new(pEnd - .044, -.23 * p * height), new(pEnd, 0),
            new(-.081 * width, 0), new(-.043 * width, q * height), new(0, -_preset.Peak / 100 * height),
            new(.051 * width, s * height), new(sEnd, 0), new(sEnd + .04 * tail, -.12 * t * height),
            new(sEnd + (.119 + .061 * _preset.Skew / 100) * tail, -t * height),
            new(sEnd + .185 * tail, -.48 * t * height), new(sEnd + .27 * tail, 0),
        ];
    }

    static double Sample(Beat beat, double time)
    {
        double offset = time - beat.At;
        Point[] points = beat.Shape;
        int next = 1;
        while (next < points.Length - 1 && offset > points[next].X) next++;
        Point a = points[next - 1], b = points[next];
        double blend = (offset - a.X) / (b.X - a.X);
        if (next is <= 4 or >= 10) blend = blend * blend * (3 - 2 * blend);
        return a.Y + (b.Y - a.Y) * blend;
    }

    internal void DrawUnplayed(DrawingContext dc, PulsePreset.Paint paint, double from, double to,
        double middle, double visibility = 1, double scale = 1)
    {
        double width = to - from;
        if (width <= 0) return;
        var start = new Point(from, middle);
        var finish = new Point(to, middle);
        if (visibility <= 0 || width < 6)
        {
            dc.DrawLine(paint.Idle, start, finish);
            return;
        }

        double speed = _preset.Speed * scale;
        double edgeWidth = _preset.Fade * scale;
        double strength = visibility * Math.Sqrt(scale);
        double limit = Math.Max(0, middle - 2);
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(start, false, false);
            int current = 0;
            void Trace(double left, double right)
            {
                if (right <= left) return;
                if (_preset.ShowsTrace)
                {
                    for (double x = left + .75; x < right; x += .75)
                    {
                        double time = _time + (x - to) / speed;
                        while (current < _beats.Count && _beats[current].End < time) current++;
                        double y = 0;
                        for (int i = current; i < _beats.Count && _beats[i].Start <= time; i++)
                            if (time <= _beats[i].End) y += Sample(_beats[i], time);
                        if (_preset.Drift > 0) y += _preset.Drift / 100 * (1.55 * Math.Sin(time * 2.15) + .43 * Math.Sin(time * 5.7));
                        double edge = edgeWidth > 0 ? Math.Min(1, Math.Min(x - left, right - x) / edgeWidth) : 1;
                        path.LineTo(new Point(x, middle + Math.Clamp(y * strength, -limit, limit) * edge), true, false);
                    }
                }
                path.LineTo(new Point(right, middle), true, false);
            }

            double cursor = from;
            if (_preset.ShowsHearts && _preset.HeartSize > 0 && _preset.HeartSpacing > 0)
            {
                double gap = _preset.HeartSpacing * scale;
                double period = gap / speed;
                int latest = (int)Math.Floor(_time / period);
                for (int i = latest - (int)Math.Ceiling(width / gap) - 1; i <= latest + 1; i++)
                {
                    double spread = _preset.HeartSpread / 100;
                    double center = to + (i * period - _time) * speed + (HeartNoise(i, 0) * 2 - 1) * gap * .22 * spread;
                    double size = Math.Min(gap * .66, _preset.HeartSize * Math.Sqrt(scale) * (1 + (HeartNoise(i, 1) * 2 - 1) * spread * .42));
                    double left = center - size * .72, right = center + size * .72;
                    if (right <= from || left >= to || left < cursor && cursor > from) continue;
                    Trace(cursor, left);
                    double sign = _preset.HeartLane == "center" ? 0 : _preset.HeartLane == "above" || HeartNoise(i, 3) < .5 ? -1 : 1;
                    double offset = sign * _preset.HeartLift + Math.Sin(_time * 1.35 + HeartNoise(i, 4) * Math.Tau) * _preset.HeartFloat;
                    double angle = (HeartNoise(i, 2) * 2 - 1) * _preset.HeartTilt * Math.PI / 180;
                    AddHeart(path, center, middle, size, offset, angle, visibility);
                    cursor = right;
                }
            }
            Trace(cursor, to);
        }
        shape.Freeze();
        dc.PushClip(new RectangleGeometry(new Rect(from, 0, width, middle * 2)));
        if (paint.Glow is { } glow)
        {
            dc.PushOpacity(visibility);
            dc.DrawGeometry(null, glow, shape);
            dc.Pop();
        }
        dc.DrawGeometry(null, paint.Stroke(visibility), shape);
        dc.Pop();
    }

    double HeartNoise(int ordinal, int salt)
    {
        unchecked
        {
            uint x = (uint)(ordinal + 17) * 0x9e3779b1 ^ (uint)(salt + 1) * 0x85ebca6b ^ _preset.Seed;
            x = (x ^ (x >> 16)) * 0x7feb352d;
            x = (x ^ (x >> 15)) * 0x846ca68b;
            return (x ^ (x >> 16)) / 4294967296.0;
        }
    }

    void AddHeart(StreamGeometryContext path, double center, double middle, double size, double offset, double angle, double visibility)
    {
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        Point P(double x, double y) => new(center + size * (x * cos - y * sin),
            middle + (offset + size * (x * sin + y * cos)) * visibility);
        Point left = P(-.5, 0), right = P(.5, 0);
        path.LineTo(left, true, false);
        path.BezierTo(P(-.64, -.26), P(-.47, -.55), P(-.26, -.49), true, false);
        if (_preset.HeartShape == "point")
        {
            path.LineTo(P(0, -.22), true, false);
            path.LineTo(P(.26, -.49), true, false);
        }
        else
        {
            path.BezierTo(P(-.14, -.47), P(-.06, -.39), P(0, -.29), true, false);
            path.BezierTo(P(.06, -.39), P(.14, -.47), P(.26, -.49), true, false);
        }
        path.BezierTo(P(.47, -.55), P(.64, -.26), right, true, false);
        // The contour returns to the left join and follows its lower edge to
        // the right exit, so the trace never crosses the inside of the heart.
        Point tip = P(0, .51);
        path.BezierTo(P(.41, .18), P(.13, .39), tip, true, false);
        path.BezierTo(P(-.13, .39), P(-.41, .18), left, true, false);
        path.BezierTo(P(-.41, .18), P(-.13, .39), tip, true, false);
        path.BezierTo(P(.13, .39), P(.41, .18), right, true, false);
        path.LineTo(new Point(center + size * .72, middle), true, false);
    }
}
