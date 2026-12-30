using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DynamicIsland;

// Screen pages are often Visible before their opacity and clipped rows are
// presented. Give each navigation a fresh, short-lived frame observer.
internal static class PageIconEntrance
{
    internal static readonly DependencyProperty IsManagedProperty = DependencyProperty.RegisterAttached(
        "IsManaged", typeof(bool), typeof(PageIconEntrance),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    static readonly ConditionalWeakTable<FrameworkElement, Cue> Cues = new();

    internal static void MarkManaged(FrameworkElement view) => view.SetValue(IsManagedProperty, true);
    internal static bool IsManaged(DependencyObject node) => (bool)node.GetValue(IsManagedProperty);

    internal static void Present(FrameworkElement page, bool localPreviews = false)
    {
        if ((!localPreviews && IconPackTheme.GetPack(page) != IslandIconPack.Animated) || !SystemParameters.ClientAreaAnimation) return;
        Cues.GetValue(page, static p => new Cue(p)).Start(localPreviews);
    }

    internal static void Leave(FrameworkElement page)
    {
        bool managed = Cues.TryGetValue(page, out var cue);
        cue?.Cancel();
        if (!managed && IconPackTheme.GetPack(page) != IslandIconPack.Animated) return;
        foreach (var icon in IconsIn(page)) icon.StopNavigationMotion();
    }

    // Inner tab toggles and conditional rows can become visible without a
    // window-level navigation. Enqueue just the revealed icon on its active view.
    internal static void Request(Icon icon)
    {
        if (!icon.CanEnterAnimatedPage || !SystemParameters.ClientAreaAnimation) return;
        for (DependencyObject? node=icon; node is Visual visual; node=VisualTreeHelper.GetParent(visual))
        {
            if (node is not FrameworkElement group || group.ReadLocalValue(IsManagedProperty) is not true) continue;
            if (Cues.TryGetValue(group,out var cue) && cue.IsActive) cue.Request(icon);
            return;
        }
    }

    static IEnumerable<Icon> IconsIn(DependencyObject group)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(group); i++)
        {
            var child = VisualTreeHelper.GetChild(group, i);
            if (child is Icon icon) yield return icon;
            else foreach (var descendant in IconsIn(child)) yield return descendant;
        }
    }

    internal static bool IsPresented(Icon icon)
    {
        if (!icon.IsVisible || !icon.IsLoaded || icon.ActualWidth <= 0 || icon.ActualHeight <= 0) return false;
        double alpha = 1;
        Rect area = new(new Point(0, 0), icon.RenderSize);
        DependencyObject? item = icon;
        while (item is Visual current)
        {
            if (current is UIElement element)
            {
                alpha *= element.Opacity;
                if (alpha < .28) return false;

                if (element.Clip != null || element is ScrollContentPresenter)
                {
                    Rect bounds = current == icon ? area : icon.TransformToAncestor(current).TransformBounds(area);
                    if (element.Clip is { } mask && !mask.Bounds.IntersectsWith(bounds)) return false;
                    if (element is ScrollContentPresenter scroller &&
                        !new Rect(new Point(0, 0), scroller.RenderSize).IntersectsWith(bounds)) return false;
                }
            }
            item = VisualTreeHelper.GetParent(current);
        }
        return true;
    }

    sealed class Cue
    {
        readonly FrameworkElement _page;
        readonly FrameLoop _loop;
        readonly HashSet<Icon> _seen = [];
        readonly HashSet<Icon> _requested = [];
        long _start;
        bool _wholePage, _localPreviews;
        internal bool IsActive { get; private set; }

        internal Cue(FrameworkElement page)
        {
            _page = page;
            _loop = new FrameLoop(Tick, shortestStep: .028);
        }

        internal void Start(bool localPreviews)
        {
            IsActive = true;
            _localPreviews = localPreviews;
            _wholePage = true;
            _seen.Clear();
            _requested.Clear();
            _start = System.Diagnostics.Stopwatch.GetTimestamp();
            _loop.Start();
        }

        internal void Request(Icon icon)
        {
            if (_wholePage && _loop.Running) return;
            if (!_loop.Running)
            {
                _seen.Clear();
                _start = System.Diagnostics.Stopwatch.GetTimestamp();
            }
            _requested.Add(icon);
            _loop.Start();
        }

        internal void Cancel()
        {
            IsActive = false;
            _loop.Stop();
            _seen.Clear();
            _requested.Clear();
        }

        bool Finish()
        {
            _seen.Clear();
            _requested.Clear();
            _wholePage = false;
            return false;
        }

        bool Tick(double dt)
        {
            double age = System.Diagnostics.Stopwatch.GetElapsedTime(_start).TotalSeconds;
            if (!IsActive || !SystemParameters.ClientAreaAnimation || age>.95 ||
                !_localPreviews && IconPackTheme.GetPack(_page) != IslandIconPack.Animated)
                return Finish();
            if (!_page.IsVisible || !_page.IsLoaded) return true;

            bool waiting = false;
            foreach(var icon in _wholePage ? IconsIn(_page) : _requested)
            {
                if (_seen.Contains(icon) || !icon.CanEnterAnimatedPage) continue;
                if (IsPresented(icon))
                {
                    icon.EnterAnimatedPage();
                    _seen.Add(icon);
                }
                else if (icon.IsVisible) waiting = true;
            }
            return age < .20 || waiting || Finish();
        }
    }
}
