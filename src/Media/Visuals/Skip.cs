using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public sealed class Skip : FrameworkElement
{
    const double PairWidth = 23, PairHeight = 15;
    const double Spacing = 11;
    const double TailX = 1, TipX = 11;
    const double Vanished = 0.02;
    static readonly Duration StepTime = Ms(420);

    static readonly Geometry Triangle = Frozen(Geometry.Parse("M1,1 L11,7.5 L1,14 Z"));
    static readonly Pen Line = Frozen(new Pen(Brushes.White, 2) { LineJoin = PenLineJoin.Round });
    static readonly Geometry PuffyTriangle = Frozen(Geometry.Parse(
        "M1.45 2.55 C1.46 1.68 2.14 1.32 2.92 1.75 C5.35 3.03 8.11 5.08 10.17 6.63 C10.84 7.13 10.82 7.82 10.16 8.31 C8.12 9.86 5.25 11.92 2.93 13.3 C2.17 13.75 1.43 13.42 1.43 12.56 C1.35 9.67 1.33 5.54 1.45 2.55 Z"));
    static readonly Pen PuffyLine = Frozen(new Pen(Brushes.White, 1.62)
    {
        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round,
    });

    public static readonly DependencyProperty TurnProperty = DependencyProperty.Register(
        nameof(Turn), typeof(double), typeof(Skip),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    int _targetTurn;

    public Skip()
    {
        Width = PairWidth;
        Height = PairHeight;
    }

    public bool Back { get; set; }

    public double Turn
    {
        get => (double)GetValue(TurnProperty);
        set => SetValue(TurnProperty, value);
    }

    public void Play()
    {
        if (!IsVisible) return;
        int goal = ++_targetTurn;
        var run = new DoubleAnimation(goal, StepTime) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        run.Completed += (_, _) =>
        {
            if (goal != _targetTurn) return;
            _targetTurn = 0;
            BeginAnimation(TurnProperty, null);
        };
        BeginAnimation(TurnProperty, run);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IconPackTheme.PackProperty) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double turn = Turn - Math.Floor(Turn);
        var pack = IconPackTheme.GetPack(this);
        bool puffy = pack == IslandIconPack.Puffy;
        if (Back) dc.PushTransform(new ScaleTransform(-1, 1, PairWidth / 2, 0));
        Draw(dc, 0, turn, TailX, puffy);
        Draw(dc, Spacing * turn, 1, TailX, puffy);
        Draw(dc, Spacing, 1 - turn, TipX, puffy);
        if (Back) dc.Pop();
    }

    static void Draw(DrawingContext dc, double x, double size, double pivotX, bool puffy)
    {
        if (size < Vanished) return;
        dc.PushTransform(new TranslateTransform(x, 0));
        dc.PushTransform(new ScaleTransform(size, size, pivotX, PairHeight / 2));
        dc.PushOpacity(Math.Min(size * 2, 1));
        if (puffy) dc.DrawGeometry(null, PuffyLine, PuffyTriangle);
        else dc.DrawGeometry(Brushes.White, Line, Triangle);
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    static T Frozen<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze) freezable.Freeze();
        return freezable;
    }
}
