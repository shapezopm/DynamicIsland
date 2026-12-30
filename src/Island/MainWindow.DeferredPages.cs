using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland;

public partial class MainWindow
{
    // Keep each XAML shell after the first visit. Only the current session's
    // rows, artwork and animations need to be discarded on the way out.
    KaraokeView? _karaokePage;
    MixerView? _mixerPage;
    ActivitiesView? _activitiesPage;
    internal KaraokeView KaraokePage => _karaokePage ??= CreateKaraoke();
    internal MixerView MixerPage => _mixerPage ??= CreateMixer();
    internal ActivitiesView ActivitiesPage => _activitiesPage ??= CreateActivities();

    T AttachPage<T>(T page, View kind, string name) where T : UserControl
    {
        var shape = PillShapes[kind];
        page.Name = name;
        page.Width = shape.Width;
        page.Height = shape.Height;
        page.VerticalAlignment = VerticalAlignment.Top;
        PrepareView(page);
        _views.Add(kind, page);
        Host.Children.Insert(1, page);
        ApplyShellLanguage(page,kind);
        return page;
    }

    KaraokeView CreateKaraoke()
    {
        var page = new KaraokeView();
        page.SetSynchronizedTextColor(Settings.SeekAccent ?? _media.Accent);
        page.Later.Click+=LyricsLater_Click;
        page.Earlier.Click+=LyricsEarlier_Click;
        page.OffsetLabel.Click+=LyricsAdvanceReset_Click;
        page.Back += () => ShowPanel(Panel.Player);
        page.SeekFraction += fraction =>
        {
            if (_media.Seekable && _media.Duration > TimeSpan.Zero) _ = _media.Seek(fraction);
        };
        page.Seek += at =>
        {
            if (_media.Seekable && _media.Duration > TimeSpan.Zero)
                _ = _media.Seek(LyricTiming.MarkerFraction(at, _media.Duration, _lyricAdvanceMs));
        };
        return AttachPage(page, View.Karaoke, nameof(KaraokePage));
    }

    MixerView CreateMixer()
    {
        var page = new MixerView();
        page.SizeChanged += (_, _) => { if (_view == View.Mixer) UpdateTargets(); };
        page.Back += () => ShowPanel(Panel.Menu);
        return AttachPage(page, View.Mixer, nameof(MixerPage));
    }

    ActivitiesView CreateActivities()
    {
        var page = new ActivitiesView();
        page.Back += () => ShowPanel(Panel.Menu);
        page.Rescan += () => { _nextScan = 0; if (Settings.TrackOperations) _ = ScanActivities(); };
        return AttachPage(page, View.Activities, nameof(ActivitiesPage));
    }

    void ReleasePageContent(FrameworkElement view)
    {
        // With animations disabled CollapseView also resets the incoming page.
        if (IsCurrent(view)) return;
        View? seasonalPage=_views.TryGetValue(View.Season,out var season)&&ReferenceEquals(season,view)?View.Season: _views.TryGetValue(View.SeasonCard,out var card)&&ReferenceEquals(card,view)?View.SeasonCard:null;
        if(seasonalPage is { } key)
        {
            // The final fade still owns the page during this call. Detach after
            // the current transition/enumeration so no hidden image tree remains.
            _=Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>{
                if(_view!=key && _views.TryGetValue(key,out var current) &&
                    ReferenceEquals(current,view) && view.Visibility!=Visibility.Visible)
                {
                    Host.Children.Remove(view);_views.Remove(key);
                }
            }));
            return;
        }
        if(_views.TryGetValue(View.Welcome,out var welcome) && ReferenceEquals(welcome,view))
        {
            ReleaseWelcomeContent(view);
            return;
        }
        if (view == HeadsetView) HeadsetGadget.Release();
        else if (view is KaraokeView karaoke) karaoke.ReleaseRows();
        else if (view is MixerView mixer) mixer.ReleaseRows();
        else if (view is ActivitiesView tasks) tasks.ReleaseRows();
        else if (view == MediaBigView && _playerRows.Count > 0) ClearPlayerLyricsRows();
        else if (_layoutIndex >= 0 && view == FlexView) CloseScreenPicker();
    }
}
