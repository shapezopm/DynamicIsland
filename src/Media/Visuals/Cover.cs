using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland;

public sealed class Cover : Grid
{
    static readonly DoubleAnimation CoverSettle = MakeCoverSettle();

    public Cover() => RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

    public double Radius { get; set; }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        Clip = Squircle.Of(new Rect(info.NewSize), Radius);
    }

    public void Show(ImageSource? art)
    {
        if (art is null)
        {
            Background = null;
            return;
        }

        var image = new ImageBrush(art) { Stretch = Stretch.UniformToFill };
        if (IsVisible && SystemParameters.ClientAreaAnimation)
        {
            var shift = new TranslateTransform();
            image.RelativeTransform = shift;
            image.TileMode = TileMode.FlipX;
            shift.BeginAnimation(TranslateTransform.XProperty, CoverSettle);
        }
        Background = image;
    }

    static DoubleAnimation MakeCoverSettle()
    {
        var settle = new DoubleAnimation(0.08, 0, Motion.Ms(230))
        {
            EasingFunction = new OutBackEase(),
            FillBehavior = FillBehavior.Stop,
        };
        settle.Freeze();
        return settle;
    }

    sealed class OutBackEase : EasingFunctionBase
    {
        protected override double EaseInCore(double progress)
        {
            // Anime.js outBack uses Robert Penner's back easing with 1.7 overshoot.
            double remaining = 1 - progress;
            return 1 - remaining * remaining * (2.7 * remaining - 1.7);
        }

        protected override Freezable CreateInstanceCore() => new OutBackEase();
    }
}
