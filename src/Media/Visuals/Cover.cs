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
        var settle = new DoubleAnimation(0.035, 0, Motion.Ms(480))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop,
        };
        settle.Freeze();
        return settle;
    }

}
