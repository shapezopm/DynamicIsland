using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DynamicIsland;

public partial class MainWindow
{
    static readonly (string Name, string Url, string Icon)[] MusicIntegrations =
    [
        ("Spotify", "https://open.spotify.com/", "Spotify"),
        ("Яндекс Музыка", "https://music.yandex.ru/", "YandexMusic"),
        ("YouTube Music", "https://music.youtube.com/", "YouTubeMusic"),
        ("VK Музыка", "https://vk.com/music", "VkMusic"),
    ];

    readonly Dictionary<string, (Ellipse Dot, TextBlock Detail, Button Row)> _integrationRows = [];
    (string Source, string Title, string Artist, bool Playing)? _integrationMedia;
    bool _integrationRefreshing;
    long _integrationCheckedAt;
    string? _integrationBrowserService;
    const string ConnectIntegration = "Ждёт подключения";
    const string InstallBrowserIntegration = "Установить расширение";

    void InitializeIntegrations()
    {
        AddIntegrationRow(IntegrationSetupRows, "Браузер", "BrowserLikes",
            BrowserLikes_Click, InstallBrowserIntegration);
        AddIntegrationRow(IntegrationRows, "SoundCloud", "SoundCloud", SoundCloudLink_Click, ConnectIntegration);
        foreach (var service in MusicIntegrations)
            AddIntegrationRow(IntegrationRows, service.Name, service.Icon, async (sender, e) =>
            {
                var apps = await Task.Run(SourceApp.RunningDesktopMusicApps);
                if (_panel != Panel.Integrations) return;
                if (SourceApp.DesktopMusicService(_media.Source) == service.Name)
                    await SourceApp.BringToFrontAsync(_media.Source, _media.Title, _media.Artist);
                else if (apps.TryGetValue(service.Name, out var app))
                    await SourceApp.BringToFrontAsync(app, "");
                else if (_browserLikes?.Connected != true)
                    BrowserLikes_Click(sender, e);
                else if (_integrationBrowserService == service.Name &&
                    _integrationMedia is { } matched && matched.Source == _media.Source && matched.Title == _media.Title &&
                    matched.Artist == _media.Artist)
                    await SourceApp.BringToFrontAsync(_media.Source, _media.Title, _media.Artist);
                else
                    OpenIntegrationSite(service.Url);
            }, ConnectIntegration);
        AddIntegrationRow(IntegrationRows, "Last.fm", "LastFm", (_, _) => OpenLastFm(), ConnectIntegration);
        SetSoundCloudStatus(signedIn: null);
    }

    void AddIntegrationRow(RowList group, string name, string icon, RoutedEventHandler click, string status)
    {
        var symbol = new Image
        {
            Source = (ImageSource)FindResource(icon + "IntegrationIcon"), Width = 18, Height = 18,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 11, 0),
        };
        var dot = new Ellipse { Width = 7, Height = 7, Fill = BrushResource("Faint"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis };
        var detail = new TextBlock { Text = status, Foreground = BrushResource("Dim"), FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center };
        var state = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
        state.Children.Add(detail);
        state.Children.Add(dot);
        var content = new DockPanel();
        DockPanel.SetDock(state, Dock.Right);
        content.Children.Add(state);
        content.Children.Add(symbol);
        content.Children.Add(label);
        var row = new Button { Style = (Style)FindResource("RowButton"), Content = content, Height = 40 };
        AutomationProperties.SetName(row, name);
        AutomationProperties.SetItemStatus(row, status);
        row.Click += click;
        group.Children.Add(row);
        _integrationRows.Add(name, (dot, detail, row));
    }

    void SetIntegrationStatus(string name, string status, Brush color)
    {
        if (!_integrationRows.TryGetValue(name, out var item)) return;
        var (dot, detail, row) = item;
        dot.Fill = color;
        if (detail.Text == status) return;
        detail.Text = status;
        AutomationProperties.SetItemStatus(row, status);
    }

    void Integrations_Click(object sender, RoutedEventArgs e)
    {
        _integrationMedia = null;
        ShowPanel(Panel.Integrations);
        RefreshIntegrationPlayback();
    }

    void IntegrationsBack_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.Actions);

    async void RefreshIntegrationPlayback()
    {
        if (_panel != Panel.Integrations || _integrationRefreshing) return;
        var current = (_media.Source, _media.Title, _media.Artist, Playing: _media.HasTrack && _media.IsPlaying);
        if (current == _integrationMedia && Stopwatch.GetElapsedTime(_integrationCheckedAt).TotalSeconds < 8) return;
        _integrationMedia = current;
        _integrationCheckedAt = Stopwatch.GetTimestamp();
        _integrationRefreshing = true;
        bool connected = _browserLikes?.Connected == true;
        try
        {
            var appsTask = Task.Run(SourceApp.RunningDesktopMusicApps);
            string? browser = null;
            if (connected && current.Title.Length != 0 && SourceApp.IsBrowserSource(current.Source) &&
                _browserLikes is { } bridge)
            {
                var target = await bridge.ReadAsync(_media.Snapshot, current.Playing, null, null, CancellationToken.None);
                browser = target?.Service;
                if (browser is null)
                    browser = await Task.Run(() => SourceApp.FindMusicIntegration(current.Source, current.Title, current.Artist));
            }
            var apps = await appsTask;
            if (_panel != Panel.Integrations || current != _integrationMedia ||
                current != (_media.Source, _media.Title, _media.Artist, _media.HasTrack && _media.IsPlaying) ||
                connected != (_browserLikes?.Connected == true))
            {
                _integrationMedia = null;
                return;
            }
            _integrationBrowserService = browser;
            string? desktop = SourceApp.DesktopMusicService(current.Source);
            foreach (var service in MusicIntegrations)
            {
                if (desktop == service.Name && current.Playing)
                    SetIntegrationStatus(service.Name, "Играет в приложении", _green);
                else if (desktop == service.Name || apps.ContainsKey(service.Name))
                    SetIntegrationStatus(service.Name, "Приложение открыто", _green);
                else if (browser == service.Name)
                    SetIntegrationStatus(service.Name, current.Playing ? "Играет в браузере" : "Открыто в браузере", _green);
                else
                    SetIntegrationStatus(service.Name, ConnectIntegration, BrushResource("Faint"));
            }
        }
        catch (Exception ex) { App.Log(ex); }
        finally { _integrationRefreshing = false; }
    }

    static void OpenIntegrationSite(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { App.Log(ex); MessageBox.Show("Не удалось открыть браузер.", "DynamicIsland"); }
    }
}
