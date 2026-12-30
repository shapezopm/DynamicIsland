using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    const double RecordNoticeSeconds = 5;
    const double RecordBeatLow = 0.35;
    const double PauseDiscAlpha = 0.18, ResumeDiscAlpha = 0.25;
    const double Gigabyte = 1 << 30, Megabyte = 1 << 20;
    static readonly TimeSpan RecordBeat = TimeSpan.FromMilliseconds(900);

    readonly ObsService _obs = new();
    readonly SolidColorBrush _recordTint, _recordPauseDisc = new(Colors.White.WithAlpha(PauseDiscAlpha));
    bool _recordPauseShown;
    int _shownRecordSeconds = -1;

    void ApplyRecordTint()
    {
        RecordDot.Fill = BubbleRecordDot.Fill = RecordBigIcon.Fill = _recordTint;
        RecordText.Foreground = BubbleRecordText.Foreground = _recordTint;
        if (LoadedPage(View.Menu)) MenuRecord.Foreground = BubbleRecordText.Foreground;
        RecordPauseDisc.Fill = _recordPauseDisc;
        foreach (FrameworkElement icon in new FrameworkElement[] { RecordPauseIcon, RecordResumeIcon })
        {
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            icon.RenderTransform = new ScaleTransform(1, 1);
        }
    }

    void OnObsChanged()
    {
        SyncPrivacy();
        SyncRecord();
        UpdateView();
        UpdateTargets();
    }

    void SyncRecord()
    {
        bool paused = _obs.Recording && _obs.Paused;
        if (paused != _recordPauseShown)
        {
            _recordPauseShown = paused;
            SwapIcons(paused ? RecordPauseIcon : RecordResumeIcon, paused ? RecordResumeIcon : RecordPauseIcon, RecordBigView.IsVisible);
            _recordTint.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation((paused ? _orange : _red).Color, Ms(300)));
            Puddle.SetTint(RecordPauseButton, paused ? _orange.Color : Colors.White);
            Color disc = paused ? _orange.Color.WithAlpha(ResumeDiscAlpha) : Colors.White.WithAlpha(PauseDiscAlpha);
            _recordPauseDisc.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(disc, Ms(300)));
        }
        RecordBigLabel.Text = paused ? "OBS · " + IslandLocale.T("system.pause","Пауза") : "OBS · " + IslandLocale.T("system.recording","Запись");
        RecordBigLabel.Foreground = paused ? _orange : Brushes.White;
        RecordText.Opacity = BubbleRecordText.Opacity = RecordBigTime.Opacity = paused ? PausedOpacity : 1;
        RecordInfo.Text = DescribeRecording();
        if (LoadedPage(View.Menu)) SyncMenuRecordInk(_obs.Recording);
        SyncRecordSetPage();
        _shownRecordSeconds = -1;
        UpdateRecord();
    }

    void SyncMenuRecordInk(bool recording)
    {
        if (recording) MenuRecordIcon.Fill = _recordTint;
        else MenuRecordIcon.ClearValue(DynamicIsland.Icon.FillProperty);
    }

    void SyncRecordSetPage()
    {
        if (!LoadedPage(View.RecordSet)) return;
        (string caption, string title) = _obs.State switch
        {
            ObsService.Link.Ready => (_obs.Scene.Length > 0 ? IslandLocale.F("system.scene","OBS · Сцена «{0}»",_obs.Scene) : "OBS", _obs.Busy ? IslandLocale.T("system.starting","Запускается…") : IslandLocale.T("system.recReady","Готов к записи")),
            ObsService.Link.Disabled => (IslandLocale.T("system.wsMenu","Инструменты → Настройки сервера WebSocket"), IslandLocale.T("system.enableOBS","Включите сервер в OBS")),
            ObsService.Link.Refused => (IslandLocale.T("system.wsPass","Пароль сервера WebSocket не подошёл"), IslandLocale.T("system.noObs","Нет доступа к OBS")),
            _ => ("", IslandLocale.T("system.obsNotRun","OBS не запущен")),
        };
        RecordSetCaption.Text = caption;
        RecordSetCaption.SetVisible(caption.Length > 0);
        RecordSetStatus.Margin = new Thickness(22, 0, 20, caption.Length == 0 ? 14 : 0);
        RecordSetTitle.Text = title;
        bool ready = _obs.IsReady;
        RecordSetIcon.Fill = ready ? _red : _dim;
        RecordStart.SetVisible(ready);
        RecordStart.IsEnabled = !_obs.Busy;
        RecordStart.Opacity = _obs.Busy ? PausedOpacity : 1;
    }

    string DescribeRecording()
    {
        string size = _obs.Bytes >= Gigabyte ? IslandLocale.F("system.gb","{0} ГБ",(_obs.Bytes / Gigabyte).ToString("0.0",IslandLocale.Culture()))
            : _obs.Bytes > 0 ? IslandLocale.F("system.mb","{0} МБ",Math.Round(_obs.Bytes / Megabyte)) : "";
        string scene = _obs.Scene.Length > 0 ? $"«{_obs.Scene}»" : "";
        return string.Join(" · ", new[] { size, scene }.Where(part => part.Length > 0));
    }

    void UpdateRecord()
    {
        if (!_obs.Recording)
        {
            if (LoadedPage(View.Menu)) MenuRecord.Text = "";
            return;
        }
        int seconds = (int)_obs.Elapsed.TotalSeconds;
        if (seconds == _shownRecordSeconds) return;
        _shownRecordSeconds = seconds;
        RecordText.Text = BubbleRecordText.Text = RecordBigTime.Text = DescribeElapsed(TimeSpan.FromSeconds(seconds));
        if (LoadedPage(View.Menu)) MenuRecord.Text = RecordBigTime.Text;
        RecordInfo.Text = DescribeRecording();
        if (!_obs.Paused) BeatRecordDots();
    }

    static string DescribeElapsed(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";

    void BeatRecordDots()
    {
        var beat = new DoubleAnimationUsingKeyFrames { Duration = RecordBeat };
        beat.KeyFrames.Add(new EasingDoubleKeyFrame(RecordBeatLow, KeyTime.FromPercent(0.45), new SineEase { EasingMode = EasingMode.EaseInOut }));
        beat.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), new SineEase { EasingMode = EasingMode.EaseInOut }));
        foreach (UIElement indicator in new UIElement[] { RecordDot, BubbleRecordDot, RecordBigIcon })
            if (indicator.IsVisible) indicator.BeginAnimation(OpacityProperty, beat);
    }

    void OnRecordingSaved(string path, TimeSpan length)
    {
        if (_panel is Panel.Record) _panel = Panel.None;
        Notify(Glyph.Folder, _red, IslandLocale.F("system.savedRecording","Запись сохранена · {0}",DescribeElapsed(length)), Path.GetFileName(path), RecordNoticeSeconds,
            open: () => ShowInFolder(path), category: "Recording");
    }

    static void ShowInFolder(string path)
    {
        if (!ObsService.IsLocalRecordingPath(path)) return;
        string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        try { Process.Start(new ProcessStartInfo(explorer, $"/select,\"{path}\"") { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { App.Log(ex); }
    }

    void RecordRow_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.Record);

    void RecordStart_Click(object sender, RoutedEventArgs e) => _ = _obs.StartRecordAsync();

    void RecordStop_Click(object sender, RoutedEventArgs e) => _ = _obs.StopRecordAsync();

    void RecordPause_Click(object sender, RoutedEventArgs e) => _ = _obs.TogglePauseAsync();
}
