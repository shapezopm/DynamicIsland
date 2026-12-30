using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    const double PageSlideDistance = 56;
    const double FadeOutScale = 0.9, FadeInScale = 0.86;
    const double FadeInGrowMs = 380, RootMenuExtraMs = 25;
    static readonly IEasingFunction SlideEase = new QuarticEase { EasingMode = EasingMode.EaseOut };
    static readonly TimeSpan RowStagger = TimeSpan.FromMilliseconds(28);
    static readonly TimeSpan FadeInDelay = TimeSpan.FromMilliseconds(70);
    static readonly double RootMenuMorphSeconds = FadeInDelay.TotalSeconds + (FadeInGrowMs + RootMenuExtraMs) / 1000;
    readonly record struct RowSlide(UIElement Row, Transform? Original, Transform Display, TranslateTransform Shift);
    readonly Dictionary<FrameworkElement, List<RowSlide>> _rowSlides = new();
    int _viewTransitionVersion;
    double _rootMenuMorphElapsed = RootMenuMorphSeconds;

    static TransformGroup CreateViewTransforms() => new() { Children = { new ScaleTransform(1, 1), new ScaleTransform(1, 1), new TranslateTransform() } };

    static ScaleTransform FadeScaleOf(FrameworkElement view) => (ScaleTransform)((TransformGroup)view.RenderTransform).Children[0];

    static ScaleTransform FitScaleOf(FrameworkElement view) => (ScaleTransform)((TransformGroup)view.RenderTransform).Children[1];

    static TranslateTransform OffsetOf(FrameworkElement view) => (TranslateTransform)((TransformGroup)view.RenderTransform).Children[2];

    static bool IsHidden(FrameworkElement view) => view.Visibility != Visibility.Visible || view.Opacity < BarelyVisible;
    static UIElementCollection? RowsOf(FrameworkElement view) => view is Grid { Children: [StackPanel list] } ? list.Children : null;

    bool IsCurrent(FrameworkElement view) => view == Shared ? MediaSpots.ContainsKey(_view) : _views[_view] == view;

    void SwitchView(View previous, View target, double extraMs)
    {
        FrameworkElement outgoing = _views[previous], incoming = _views[target];
        PageIconEntrance.Leave(outgoing);
        SwitchViewAnimation(previous, target, extraMs, outgoing, incoming);
        PageIconEntrance.Present(incoming, localPreviews: target == View.IconPacks);
    }

    void SwitchViewAnimation(View previous, View target, double extraMs, FrameworkElement outgoing, FrameworkElement incoming)
    {
        _viewTransitionVersion++;
        foreach (FrameworkElement view in _views.Values)
        {
            if (view != incoming && view != outgoing && view.Visibility == Visibility.Visible)
                CollapseView(view);
        }
        if(previous==View.Season && target==View.Welcome && _seasonHandoffSwitch)
        {
            _seasonHandoffSwitch=false;
            // Do not scale/fade the already-drawn Hello: both surfaces share its exact
            // path and baseline. Only the real setup header/footer reveal over 600 ms.
            CollapseView(outgoing);
            CollapseView(incoming);
            incoming.Opacity=1;incoming.Visibility=Visibility.Visible;incoming.IsHitTestVisible=true;
            if(SystemParameters.ClientAreaAnimation)
            {
                if(incoming is Grid grid)
                {
                    var veil=new SolidColorBrush(Colors.Black){Opacity=0};
                    grid.Background=veil;
                    veil.BeginAnimation(Brush.OpacityProperty,new DoubleAnimation(1,0,Ms(600))
                        {EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
                }
                foreach(string name in new[]{"SetupHeader","GuideFooter"})
                    WelcomePart<FrameworkElement>(incoming,name).BeginAnimation(OpacityProperty,
                        new DoubleAnimation(0,1,Ms(600)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
            }
            return;
        }
        if (!SystemParameters.ClientAreaAnimation && (IsLikesOrLyricsPage(previous) || IsLikesOrLyricsPage(target)
            || previous == View.ClockAlarm || target == View.ClockAlarm))
        {
            CollapseView(outgoing);
            CollapseView(incoming);
            incoming.Opacity = 1;
            incoming.Visibility = Visibility.Visible;
            incoming.IsHitTestVisible = true;
            return;
        }
        if (previous == View.Weather || target == View.Weather)
        {
            if (outgoing.Visibility == Visibility.Visible) FadeOutWeather(outgoing);
            FadeInWeather(incoming);
            return;
        }
        int direction = MenuDirection(previous, target);
        bool animateOutgoing = outgoing.Visibility == Visibility.Visible;
        if (direction != 0)
        {
            if (animateOutgoing) SlideOut(outgoing, direction);
            SlideIn(incoming, direction);
            return;
        }
        if (animateOutgoing) FadeOut(outgoing, extraMs);
        FadeIn(incoming, extraMs);
    }

    static bool IsLikesOrLyricsPage(View view) =>
        view is View.LyricsSettings or View.Integrations or View.BrowserMusic or View.BrowserMusicGuide
            or View.LyricsSources or View.LyricsManual or View.LyricsDiagnostics or View.Lyrics;

    void FadeOutWeather(FrameworkElement view)
    {
        view.IsHitTestVisible = false;
        view.Effect = null;
        if (!SystemParameters.ClientAreaAnimation || view.Opacity <= 0)
        {
            CollapseView(view);
            return;
        }
        ScaleTransform scale = FadeScaleOf(view);
        scale.AnimateScale(WeatherAnimation(scale.ScaleX, 0.985, 170));
        HideWhenFaded(view, Ms(170), WeatherEase);
    }

    void FadeInWeather(FrameworkElement view)
    {
        bool fresh = view.Visibility != Visibility.Visible;
        ScaleTransform scale = FadeScaleOf(view);
        TranslateTransform offset = OffsetOf(view);
        double fromOpacity = fresh ? 0 : view.Opacity;
        double fromScale = fresh ? 0.975 : scale.ScaleX;
        double fromX = fresh ? 0 : offset.X;
        view.Visibility = Visibility.Visible;
        view.IsHitTestVisible = true;
        view.Effect = null;
        scale.ScaleX = scale.ScaleY = 1;
        offset.X = 0;
        view.Opacity = 1;
        if (!SystemParameters.ClientAreaAnimation)
        {
            scale.AnimateScale(null);
            offset.BeginAnimation(TranslateTransform.XProperty, null);
            view.BeginAnimation(OpacityProperty, null);
            return;
        }
        scale.AnimateScale(WeatherAnimation(fromScale, 1, 190));
        offset.BeginAnimation(TranslateTransform.XProperty, fromX == 0 ? null : WeatherAnimation(fromX, 0, 190));
        view.BeginAnimation(OpacityProperty, WeatherAnimation(fromOpacity, 1, 160));
    }

    static DoubleAnimation WeatherAnimation(double from, double to, double milliseconds) => new(from, to, Ms(milliseconds))
    {
        EasingFunction = WeatherEase,
        FillBehavior = FillBehavior.Stop,
    };

    internal static void SwitchSubpage(FrameworkElement incoming, FrameworkElement outgoing,
        bool forward, Action finished, bool animate = true)
    {
        bool fresh = !incoming.IsVisible;
        bool play = animate && outgoing.IsVisible && SystemParameters.ClientAreaAnimation;
        double direction = forward ? 1 : -1;
        double start = fresh ? direction * 12 : (incoming.RenderTransform as TranslateTransform)?.X ?? 0;
        double exit = (outgoing.RenderTransform as TranslateTransform)?.X ?? 0;
        double opacity = fresh ? 0 : incoming.Opacity;
        incoming.IsHitTestVisible = true;
        outgoing.IsHitTestVisible = false;
        incoming.SetVisible(true);
        incoming.BeginAnimation(OpacityProperty, null);
        incoming.RenderTransform = Transform.Identity;
        void Finish()
        {
            outgoing.SetVisible(false);
            outgoing.BeginAnimation(OpacityProperty, null);
            outgoing.RenderTransform = Transform.Identity;
            finished();
        }
        PageIconEntrance.MarkManaged(incoming);
        PageIconEntrance.Leave(outgoing);
        if (!play) { Finish(); PageIconEntrance.Present(incoming); return; }
        var enter = new TranslateTransform();
        var leave = new TranslateTransform();
        incoming.RenderTransform = enter;
        outgoing.RenderTransform = leave;
        // Do not crossfade two sets of labels. Give the expanding pill room for the last row.
        var delay = TimeSpan.FromMilliseconds(opacity > 0 ? 0 : forward ? 150 : 100);
        enter.BeginAnimation(TranslateTransform.XProperty, Delayed(start, 0, delay, TimeSpan.FromMilliseconds(295), SlideEase));
        incoming.BeginAnimation(OpacityProperty, Delayed(opacity, 1, delay, TimeSpan.FromMilliseconds(150)));
        PageIconEntrance.Present(incoming);
        leave.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(exit, -direction * 6, Ms(100))
            { EasingFunction = new SineEase { EasingMode = EasingMode.EaseIn } });
        var fade = new DoubleAnimation(outgoing.Opacity, 0, Ms(forward ? 150 : 100));
        fade.Completed += (_, _) => { if (ReferenceEquals(outgoing.RenderTransform, leave)) Finish(); };
        outgoing.BeginAnimation(OpacityProperty, fade);
    }

    // The monitor picker is a nested Settings page. Only its content bands
    // slide; the Back/title region changes in-place, without sliding off-screen.
    sealed record MonitorBand(Transform? Original, Transform Display, TranslateTransform Shift);
    readonly Dictionary<UIElement, MonitorBand> _monitorBands = new();
    int _monitorTransitionVersion;

    static (UIElement Element, bool Header)[] MonitorParts(FrameworkElement view) => view switch
    {
        StackPanel list => list.Children.Cast<UIElement>().Select((element, index) => (element, index == 0)).ToArray(),
        Grid grid => grid.Children.Cast<UIElement>().Select(element => (element, Grid.GetRow(element) == 0)).ToArray(),
        _ => [],
    };

    internal void SwitchMonitorSubpage(FrameworkElement incoming, FrameworkElement outgoing,
        bool forward, Action finished, bool? animate = null)
    {
        int version = ++_monitorTransitionVersion;
        bool fresh = incoming.Visibility != Visibility.Visible;
        bool play = (animate ?? SystemParameters.ClientAreaAnimation) && outgoing.IsVisible;
        int direction = forward ? 1 : -1;
        var entering = MonitorParts(incoming);
        var leaving = MonitorParts(outgoing);

        // Hit testing follows intent now, not a delayed animation completion.
        incoming.IsHitTestVisible = true;
        outgoing.IsHitTestVisible = false;
        incoming.SetVisible(true);
        System.Windows.Controls.Panel.SetZIndex(incoming, 1);
        System.Windows.Controls.Panel.SetZIndex(outgoing, 0);
        PageIconEntrance.MarkManaged(incoming);
        PageIconEntrance.Leave(outgoing);

        void ResetParts((UIElement Element, bool Header)[] parts)
        {
            foreach (var (element, _) in parts)
            {
                element.BeginAnimation(OpacityProperty, null);
                if (!_monitorBands.Remove(element, out var band)) continue;
                band.Shift.BeginAnimation(TranslateTransform.XProperty, null);
                if (ReferenceEquals(element.RenderTransform, band.Display))
                    element.SetCurrentValue(RenderTransformProperty, band.Original);
            }
        }

        void EndOutgoing()
        {
            if (version != _monitorTransitionVersion) return;
            outgoing.SetVisible(false);
            ResetParts(leaving);
            finished();
        }

        void EndIncoming()
        {
            if (version != _monitorTransitionVersion) return;
            ResetParts(entering);
            System.Windows.Controls.Panel.SetZIndex(incoming, 0);
        }

        if (!play || entering.Length == 0 || leaving.Length == 0)
        {
            EndOutgoing();
            EndIncoming();
            PageIconEntrance.Present(incoming);
            return;
        }

        TranslateTransform ShiftFor(UIElement element)
        {
            if (_monitorBands.TryGetValue(element, out var assigned)) return assigned.Shift;
            Transform? original = element.RenderTransform;
            var shift = new TranslateTransform();
            Transform combined = original is null || original == Transform.Identity ? shift : new TransformGroup { Children = { original, shift } };
            element.SetCurrentValue(RenderTransformProperty, combined);
            _monitorBands.Add(element, new MonitorBand(original, combined, shift));
            return shift;
        }

        int lastLeaving = Array.FindLastIndex(leaving, part => !part.Header);
        if (lastLeaving < 0) lastLeaving = leaving.Length - 1;
        int lastEntering = Array.FindLastIndex(entering, part => !part.Header);
        if (lastEntering < 0) lastEntering = entering.Length - 1;
        int bandIndex = 0;
        for (int i = 0; i < entering.Length; i++)
        {
            var (element, header) = entering[i];
            double shown = fresh ? 0 : element.Opacity;
            double target = (double)element.GetAnimationBaseValue(OpacityProperty);
            // Do not draw both captions on top of each other at the crossover.
            double lead = header ? (shown > .01 ? 0 : 95) : (fresh ? 50 + Math.Min(bandIndex++, 3) * 10 : 0);
            TimeSpan delay = TimeSpan.FromMilliseconds(lead);
            var fade = Delayed(shown, target, delay, TimeSpan.FromMilliseconds(header ? 145 : 180));
            if (header && i == lastEntering) fade.Completed += (_, _) => EndIncoming();
            element.BeginAnimation(OpacityProperty, fade);
            if (header) continue;

            var shift = ShiftFor(element);
            var slide = Delayed(fresh ? direction * PageSlideDistance : shift.X, 0, delay,
                TimeSpan.FromMilliseconds(330), SlideEase);
            if (i == lastEntering) slide.Completed += (_, _) => EndIncoming();
            shift.BeginAnimation(TranslateTransform.XProperty, slide);
        }

        for (int i = 0; i < leaving.Length; i++)
        {
            var (element, header) = leaving[i];
            var fade = new DoubleAnimation(element.Opacity, 0, Ms(header ? 95 : 145));
            if (header && i == lastLeaving) fade.Completed += (_, _) => EndOutgoing();
            element.BeginAnimation(OpacityProperty, fade);
            if (header) continue;

            var shift = ShiftFor(element);
            var slide = new DoubleAnimation(shift.X, -direction * 22, Ms(190))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseIn },
            };
            if (i == lastLeaving) slide.Completed += (_, _) => EndOutgoing();
            shift.BeginAnimation(TranslateTransform.XProperty, slide);
        }
        PageIconEntrance.Present(incoming);
    }

    void SlideOut(FrameworkElement view, int direction, Func<bool>? isCurrent = null)
    {
        view.IsHitTestVisible = false;
        view.Effect = null;
        TranslateTransform offset = OffsetOf(view);
        offset.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(offset.X, -direction * PageSlideDistance, Ms(190))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseIn },
        });
        HideWhenFaded(view, Ms(150), isCurrent: isCurrent);
    }

    void SlideIn(FrameworkElement view, int direction)
    {
        bool fresh = view.Visibility != Visibility.Visible;
        ScaleTransform scale = FadeScaleOf(view);
        TranslateTransform offset = OffsetOf(view);
        double fromScale = scale.ScaleX;
        double fromX = offset.X;
        double fromOpacity = view.Opacity;
        view.Visibility = Visibility.Visible;
        view.IsHitTestVisible = true;
        view.Effect = null;

        // Resume an interrupted slide from the frame already on screen.
        if (!fresh)
        {
            scale.AnimateScale(new DoubleAnimation(fromScale, 1, Ms(380)) { EasingFunction = SlideEase });
            offset.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(fromX, 0, Ms(420)) { EasingFunction = SlideEase });
            view.BeginAnimation(OpacityProperty, new DoubleAnimation(fromOpacity, 1, Ms(200)));
            return;
        }

        scale.AnimateScale(null);
        double shift = direction * PageSlideDistance;
        TimeSpan wait = TimeSpan.FromMilliseconds(50), run = TimeSpan.FromMilliseconds(420), show = TimeSpan.FromMilliseconds(200);
        if (RowsOf(view) is not { Count: > 0 } rows)
        {
            offset.BeginAnimation(TranslateTransform.XProperty, Delayed(shift, 0, wait, run, SlideEase));
            view.BeginAnimation(OpacityProperty, Delayed(0, 1, wait, show));
            return;
        }

        offset.BeginAnimation(TranslateTransform.XProperty, null);
        view.BeginAnimation(OpacityProperty, new DoubleAnimation(1, Ms(100)));
        SlideRows(view, rows, shift);
    }

    void SlideRows(FrameworkElement view, UIElementCollection rows, double shift)
    {
        _rowSlides.TryGetValue(view, out var previous);
        var active = new List<RowSlide>(rows.Count);
        _rowSlides[view] = active;
        var lead = TimeSpan.FromMilliseconds(50);
        var travel = TimeSpan.FromMilliseconds(420);
        var fade = TimeSpan.FromMilliseconds(200);
        for (int i = 0; i < rows.Count; i++)
        {
            UIElement row = rows[i];
            bool resume = previous is not null;
            RowSlide current;
            if (previous is not null) current = previous[i];
            else
            {
                Transform? original = row.RenderTransform;
                var move = new TranslateTransform();
                Transform display = original is null || original == Transform.Identity ? move : new TransformGroup { Children = { original, move } };
                current = new RowSlide(row, original, display, move);
                row.SetCurrentValue(RenderTransformProperty, display);
            }
            active.Add(current);

            TimeSpan wait = lead + i * RowStagger;
            double fromX = resume ? current.Shift.X : shift;
            var slide = Delayed(fromX, 0, wait, travel, SlideEase);
            if (i == rows.Count - 1)
                slide.Completed += (_, _) =>
                {
                    if (ReferenceEquals(_rowSlides.GetValueOrDefault(view), active)) ClearRowSlides(view);
                };
            current.Shift.BeginAnimation(TranslateTransform.XProperty, slide);
            double baseOpacity = (double)row.GetAnimationBaseValue(OpacityProperty);
            double fromOpacity = resume ? row.Opacity : 0;
            row.BeginAnimation(OpacityProperty, Delayed(fromOpacity, baseOpacity, wait, fade));
        }
    }

    void ClearRowSlides(FrameworkElement view)
    {
        if (!_rowSlides.Remove(view, out var active)) return;
        foreach (RowSlide slide in active)
        {
            slide.Shift.BeginAnimation(TranslateTransform.XProperty, null);
            slide.Row.BeginAnimation(OpacityProperty, null);
            if (ReferenceEquals(slide.Row.RenderTransform, slide.Display))
                slide.Row.SetCurrentValue(RenderTransformProperty, slide.Original);
        }
    }

    void FadeOut(FrameworkElement view, double extraMs)
    {
        view.IsHitTestVisible = false;
        FadeScaleOf(view).AnimateScale(new DoubleAnimation(FadeOutScale, Ms(170 + extraMs)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
        HideWhenFaded(view, Ms(140 + extraMs));
    }

    void FadeIn(FrameworkElement view, double extraMs = 0)
    {
        bool fresh = view.Visibility != Visibility.Visible;
        ScaleTransform scale = FadeScaleOf(view);
        TranslateTransform offset = OffsetOf(view);
        double fromScale = fresh ? FadeInScale : scale.ScaleX;
        double fromOpacity = fresh ? 0 : view.Opacity;
        double fromX = fresh ? 0 : offset.X;
        view.Visibility = Visibility.Visible;
        view.IsHitTestVisible = true;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        TimeSpan grow = TimeSpan.FromMilliseconds(FadeInGrowMs + extraMs);
        scale.AnimateScale(Delayed(fromScale, 1, FadeInDelay, grow, ease));
        offset.BeginAnimation(TranslateTransform.XProperty, fromX == 0 ? null : Delayed(fromX, 0, FadeInDelay, grow, ease));
        view.BeginAnimation(OpacityProperty, Delayed(fromOpacity, 1, FadeInDelay, TimeSpan.FromMilliseconds(240 + extraMs)));
    }


    void HideWhenFaded(FrameworkElement view, Duration time, IEasingFunction? ease = null, Func<bool>? isCurrent = null)
    {
        int version = _viewTransitionVersion;
        var fade = new DoubleAnimation(view.Opacity, 0, time) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if ((isCurrent?.Invoke() ?? IsCurrent(view)) || view != Shared && version != _viewTransitionVersion) return;
            CollapseView(view);
        };
        view.BeginAnimation(OpacityProperty, fade);
    }

    void CollapseView(FrameworkElement view)
    {
        view.IsHitTestVisible = false;
        view.Visibility = Visibility.Collapsed;
        ClearRowSlides(view);
        ReleasePageContent(view);
        view.BeginAnimation(OpacityProperty, null);
        view.Opacity = 0;
        ScaleTransform scale = FadeScaleOf(view);
        scale.AnimateScale(null);
        scale.ScaleX = scale.ScaleY = 1;
        TranslateTransform offset = OffsetOf(view);
        offset.BeginAnimation(TranslateTransform.XProperty, null);
        offset.X = 0;
        view.Effect = null;
    }
}
