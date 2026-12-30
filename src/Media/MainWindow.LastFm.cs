using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland;

public partial class MainWindow
{
    static readonly HttpClient LastFmClient = new() { Timeout = TimeSpan.FromSeconds(10) };
    const string LastFmEndpoint = "https://ws.audioscrobbler.com/2.0/";
    string _lastFmUser = "", _lastFmKey = "";
    (string User, string Key, string Secret, string Session)? _lastFmAccount;

    void OpenLastFm()
    {
        var form = new StackPanel { Margin = new Thickness(16) };
        var user = new TextBox { Text = _lastFmUser, MaxLength = 100, Margin = new Thickness(0, 4, 0, 10) };
        var key = new PasswordBox { Password = _lastFmKey, MaxLength = 128, Margin = new Thickness(0, 4, 0, 6) };
        AutomationProperties.SetName(user, ("Last.fm") + " · " + IslandLocale.T("media.username", "Имя пользователя"));
        AutomationProperties.SetName(key, ("Last.fm") + " · " + IslandLocale.T("media.apiKey", "Ключ API"));
        var api = new Button { Content = IslandLocale.T("media.getKey", "Получить ключ API") + " · " + ("Last.fm"), Margin = new Thickness(0, 0, 0, 10) };
        var secret = new PasswordBox { MaxLength = 128, Margin = new Thickness(0, 4, 0, 6) };
        var connect = new Button { Content = _lastFmAccount is null ? IslandLocale.T("media.connectLikes", "Разрешить доступ к лайкам") : IslandLocale.T("media.changeAccount", "Сменить аккаунт для лайков"),
            Margin = new Thickness(0, 0, 0, 6) };
        var love = new Button { Content = IslandLocale.T("media.likeAdd", "Добавить текущий трек в понравившиеся"), IsEnabled = _lastFmAccount is not null,
            Margin = new Thickness(0, 0, 0, 4) };
        var unlove = new Button { Content = IslandLocale.T("media.likeRemove", "Убрать текущий трек из понравившихся"), IsEnabled = _lastFmAccount is not null };
        var accountStatus = new TextBlock { Text = _lastFmAccount?.User ?? "", Margin = new Thickness(0, 4, 0, 10),
            TextWrapping = TextWrapping.Wrap };
        var load = new Button { Content = IslandLocale.T("media.loadHistory", "Загрузить историю"), IsDefault = true };
        var tracks = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        var title = new DockPanel { Margin = new Thickness(10, 0, 8, 8) };
        var close = new Button { Content = "×", Width = 34, Height = 32 };
        DockPanel.SetDock(close, Dock.Right);
        AutomationProperties.SetName(close, IslandLocale.T("media.close", "Закрыть") + " · " + ("Last.fm"));
        title.Children.Add(close);
        title.Children.Add(new TextBlock { Text = "Last.fm", FontSize = 19, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center });
        form.Children.Add(title);
        AddSection(IslandLocale.T("media.history", "История"), Label(IslandLocale.T("media.username", "Имя пользователя")), user, Label(IslandLocale.T("media.apiKey", "Ключ API") + " · " + IslandLocale.T("media.apiLifetime", "Хранится до закрытия Острова")),
            key, api, load, tracks);
        AddSection(IslandLocale.T("media.favorites", "Понравившиеся"), Label(("Last.fm") + " · " + IslandLocale.T("media.appSecret", "Секрет приложения")), secret, connect, accountStatus, love, unlove);

        foreach (var control in new Control[] { user, key, secret })
        {
            control.Background = Shades.White(.08);
            control.Foreground = Brushes.White;
            control.BorderBrush = Shades.White(.19);
            control.Padding = new Thickness(9, 6, 9, 6);
            control.MinHeight = 32;
        }
        user.CaretBrush = key.CaretBrush = secret.CaretBrush = Brushes.White;
        foreach (var button in new[] { api, load, connect, love, unlove, close })
        {
            button.Style = (Style)FindResource("RowButton");
            button.Focusable = true;
        }
        tracks.Foreground = accountStatus.Foreground = BrushResource("Dim");
        var surface = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(10, 10, 12)),
            BorderBrush = Shades.White(.23), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(26),
            Child = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        };
        var window = new Window
        {
            Title = "Last.fm — DynamicIsland", Owner = this, Width = 372, SizeToContent = SizeToContent.Height,
            MaxHeight = SystemParameters.WorkArea.Height - 24, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = surface, Foreground = Brushes.White, Background = Brushes.Transparent, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None, AllowsTransparency = true, ResizeMode = ResizeMode.NoResize,
        };
        close.Click += (_, _) => window.Close();
        window.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) window.Close(); };
        title.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) window.DragMove(); };

        TextBlock Label(string text) => new() { Text = text, Foreground = BrushResource("Dim"), FontSize = 12 };

        void AddSection(string heading, params UIElement[] children)
        {
            var group = new StackPanel();
            group.Children.Add(new TextBlock { Text = heading, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8) });
            foreach (var child in children) group.Children.Add(child);
            form.Children.Add(new Border { CornerRadius = new CornerRadius(17), Background = Shades.White(.055),
                Padding = new Thickness(12, 10, 12, 8), Margin = new Thickness(0, 0, 0, 8), Child = group });
        }
        using var lifetime = new CancellationTokenSource();
        window.Closed += (_, _) => lifetime.Cancel();
        api.Click += (_, _) => OpenIntegrationSite("https://www.last.fm/api/account/create");
        (string Key, string Secret, string Token)? pending = null;
        connect.Click += async (_, _) =>
        {
            connect.IsEnabled = false;
            try
            {
                if (pending is { } request)
                {
                    var result = await CallLastFmAsync(request.Key, request.Secret, "auth.getSession", false, lifetime.Token,
                        ("token", request.Token));
                    var session = result.GetProperty("session");
                    string account = session.GetProperty("name").GetString() ?? throw new JsonException();
                    string sessionKey = session.GetProperty("key").GetString() ?? throw new JsonException();
                    _lastFmAccount = (account, request.Key, request.Secret, sessionKey);
                    _lastFmKey = request.Key;
                    _lastFmUser = user.Text = account;
                    pending = null;
                    secret.Clear();
                    accountStatus.Text = IslandLocale.T("media.likesConnected", "Лайки подключены") + " · " + account;
                    connect.Content = IslandLocale.T("media.changeAccount", "Сменить аккаунт для лайков");
                    love.IsEnabled = unlove.IsEnabled = true;
                    SetIntegrationStatus("Last.fm", "Лайки подключены", _green);
                }
                else
                {
                    string apiKey = key.Password.Trim(), apiSecret = secret.Password.Trim();
                    if (apiKey.Length != 32 || apiSecret.Length != 32)
                    {
                        accountStatus.Text = IslandLocale.F("media.required","Требуется: {0}",IslandLocale.T("media.apiKey", "Ключ API") + " · " + IslandLocale.T("media.appSecret", "Секрет приложения"));
                        return;
                    }
                    var result = await CallLastFmAsync(apiKey, apiSecret, "auth.getToken", false, lifetime.Token);
                    string token = result.GetProperty("token").GetString() ?? throw new JsonException();
                    pending = (apiKey, apiSecret, token);
                    OpenIntegrationSite($"https://www.last.fm/api/auth/?api_key={Uri.EscapeDataString(apiKey)}&token={Uri.EscapeDataString(token)}");
                    accountStatus.Text = IslandLocale.T("media.browserAuth", "Разрешите доступ в браузере и вернитесь в остров.");
                    connect.Content = IslandLocale.T("media.completeConnection", "Завершить подключение");
                }
            }
            catch (LastFmApiError ex)
            {
                if (ex.Code == 4 || ex.Code == 15) pending = null;
                connect.Content = pending is null ? IslandLocale.T("media.connectLikes", "Разрешить доступ к лайкам") : IslandLocale.T("media.completeConnection", "Завершить подключение");
                accountStatus.Text = pending is null ? ("Last.fm") + " · " + IslandLocale.T("media.rejected", "Запрос отклонён") + " · " + ex.Code.ToString(IslandLocale.Culture())
                    : ("Last.fm") + " · " + IslandLocale.T("media.waiting", "Ждёт подключения") + " · " + IslandLocale.T("media.browserAuth", "Разрешите доступ в браузере и вернитесь в Остров.");
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException or OperationCanceledException)
            {
                if (!lifetime.IsCancellationRequested) accountStatus.Text = ("Last.fm") + " · " + IslandLocale.T("media.unavailable", "Подключение недоступно");
            }
            finally { connect.IsEnabled = true; }
        };
        love.Click += async (_, _) => await ChangeLastFmLoveAsync(liked: true);
        unlove.Click += async (_, _) => await ChangeLastFmLoveAsync(liked: false);

        async Task ChangeLastFmLoveAsync(bool liked)
        {
            if (_lastFmAccount is not { } account) return;
            TrackSnapshot track = _media.Snapshot;
            if (!_media.HasTrack || string.IsNullOrWhiteSpace(track.Artist) || string.IsNullOrWhiteSpace(track.Title))
            {
                accountStatus.Text = IslandLocale.T("media.playNamed", "Запустите трек с названием и исполнителем.");
                return;
            }
            connect.IsEnabled = love.IsEnabled = unlove.IsEnabled = false;
            accountStatus.Text = IslandLocale.T("media.likeUpdating", "Обновляю понравившиеся…");
            try
            {
                await CallLastFmAsync(account.Key, account.Secret, liked ? "track.love" : "track.unlove", true,
                    lifetime.Token, ("sk", account.Session), ("artist", track.Artist), ("track", track.Title));
                accountStatus.Text = liked ? IslandLocale.T("media.added", "Добавлено") + " · " + track.Title : IslandLocale.T("media.removed", "Убрано") + " · " + track.Title;
            }
            catch (LastFmApiError ex)
            {
                if (ex.Code == 9)
                {
                    _lastFmAccount = null;
                    connect.Content = IslandLocale.T("media.connectLikes", "Разрешить доступ к лайкам");
                    SetIntegrationStatus("Last.fm", "Требуется вход", BrushResource("Faint"));
                }
                accountStatus.Text = ex.Code == 9 ? IslandLocale.T("media.reconnect", "Подключить заново") + " · " + ("Last.fm") : ("Last.fm") + " · " + IslandLocale.T("media.rejected", "Запрос отклонён") + " · " + ex.Code.ToString(IslandLocale.Culture());
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
            {
                if (!lifetime.IsCancellationRequested) accountStatus.Text = ("Last.fm") + " · " + IslandLocale.T("media.notConfirmed", "Изменение не подтверждено");
            }
            finally
            {
                connect.IsEnabled = true;
                love.IsEnabled = unlove.IsEnabled = _lastFmAccount is not null;
            }
        }

        load.Click += async (_, _) =>
        {
            string name = user.Text.Trim(), apiKey = key.Password.Trim();
            if (name.Length == 0 || apiKey.Length == 0) { tracks.Text = IslandLocale.F("media.required","Требуется: {0}",IslandLocale.T("media.username", "Имя пользователя") + " · " + IslandLocale.T("media.apiKey", "Ключ API")); return; }
            load.IsEnabled = false;
            tracks.Text = IslandLocale.T("media.loading", "Загрузка…");
            try
            {
                string address = LastFmEndpoint + "?method=user.getrecenttracks&format=json&limit=5"
                    + $"&user={Uri.EscapeDataString(name)}&api_key={Uri.EscapeDataString(apiKey)}";
                using HttpResponseMessage response = await LastFmClient.GetAsync(address, lifetime.Token);
                response.EnsureSuccessStatusCode();
                using JsonDocument result = JsonDocument.Parse(await response.Content.ReadAsStringAsync(lifetime.Token));
                if (lifetime.IsCancellationRequested) return;
                if (!result.RootElement.TryGetProperty("recenttracks", out var history))
                {
                    tracks.Text = ("Last.fm") + " · " + IslandLocale.T("media.rejected", "Запрос отклонён") + " · " + IslandLocale.T("media.username", "Имя пользователя") + " · " + IslandLocale.T("media.apiKey", "Ключ API");
                    return;
                }
                var lines = history.GetProperty("track").EnumerateArray().Take(5).Select(track =>
                {
                    bool playing = track.TryGetProperty("@attr", out var attr)
                        && attr.TryGetProperty("nowplaying", out var state) && state.GetString() == "true";
                    return (playing ? IslandLocale.T("media.nowPlaying", "Сейчас играет") + " · " : "") + track.GetProperty("artist").GetProperty("#text").GetString()
                        + " — " + track.GetProperty("name").GetString();
                }).ToArray();
                _lastFmUser = name;
                _lastFmKey = apiKey;
                tracks.Text = lines.Length == 0 ? IslandLocale.T("media.emptyHistory", "История пока пуста.") : string.Join(Environment.NewLine, lines);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                if (!lifetime.IsCancellationRequested) tracks.Text = IslandLocale.T("media.history", "История") + " · " + IslandLocale.T("media.unavailable", "Подключение недоступно") + ". " + IslandLocale.F("media.required","Требуется: {0}",IslandLocale.T("media.username", "Имя пользователя") + " · " + IslandLocale.T("media.apiKey", "Ключ API"));
            }
            finally { load.IsEnabled = true; }
        };
        window.ShowDialog();
    }

    static async Task<JsonElement> CallLastFmAsync(string key, string secret, string method, bool post, CancellationToken token,
        params (string Name, string Value)[] extra)
    {
        var args = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["api_key"] = key,
            ["method"] = method,
        };
        foreach (var (name, value) in extra) args.Add(name, value);
        string payload = string.Concat(args.Select(pair => pair.Key + pair.Value)) + secret;
        args["api_sig"] = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        args["format"] = "json";
        using var form = new FormUrlEncodedContent(args);
        using var response = post
            ? await LastFmClient.PostAsync(LastFmEndpoint, form, token)
            : await LastFmClient.GetAsync(LastFmEndpoint + "?" + await form.ReadAsStringAsync(token), token);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        if (json.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException();
        if (json.RootElement.TryGetProperty("error", out var error) && error.TryGetInt32(out int code))
            throw new LastFmApiError(code);
        response.EnsureSuccessStatusCode();
        return json.RootElement.Clone();
    }

    sealed class LastFmApiError(int code) : Exception
    {
        public int Code { get; } = code;
    }
}
