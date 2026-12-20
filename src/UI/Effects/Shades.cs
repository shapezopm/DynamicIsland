using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

sealed class Shades
{
    const int Levels = 255;

    static readonly Shades Whites = new();

    Brush?[]? _brushes;
    Pen?[]? _pens;
    Color _color = Colors.White;

    public static Brush White(double opacity) => Whites.Of(Colors.White, opacity);

    public Brush Of(Color color, double opacity)
    {
        if (color != _color)
        {
            _color = color;
            if (_brushes != null) Array.Clear(_brushes);
            if (_pens != null) Array.Clear(_pens);
        }
        int level = Level(opacity);
        _brushes ??= new Brush?[Levels + 1];
        return _brushes[level] ??= Frozen(new SolidColorBrush(Color.FromArgb((byte)(color.A * level / Levels), color.R, color.G, color.B)));
    }

    static int Level(double opacity) => (int)Math.Round(Math.Clamp(opacity, 0, 1) * Levels);

    public Pen Stroke(Color color, double opacity, double thickness)
    {
        var brush = Of(color, opacity);
        _pens ??= new Pen?[Levels + 1];
        int level = Level(opacity);
        var pen = _pens[level];
        return pen != null && pen.Thickness == thickness
            ? pen : _pens[level] = Frozen(new Pen(brush, thickness));
    }

    public static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
