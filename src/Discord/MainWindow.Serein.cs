using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;
using Microsoft.Data.Sqlite;
using Windows.UI.Notifications;

namespace DynamicIsland;

public partial class MainWindow
{
    static readonly string SereinRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "serein");
    CancellationTokenSource? _sereinWatch;
    Toggle SereinSwitch => (Toggle)DiscordPluginPage.FindName(nameof(SereinSwitch));
    bool SereinActive => Settings.DiscordEnabled && !_discordDemo && Settings.SereinEnabled;

    void Serein_Click(object sender, RoutedEventArgs e)
    {
        Settings.SereinEnabled = !Settings.SereinEnabled;
        SereinSwitch.Set(Settings.SereinEnabled, true);
        SyncSerein();
    }

    void SyncSerein()
    {
        if (SereinActive == (_sereinWatch != null)) return;
        if (!SereinActive) { StopSerein(); return; }
        Closed += SereinClosed;
        _sereinWatch = new();
        _ = WatchSereinAsync(_sereinWatch.Token);
        _ = WatchSereinToastsAsync(_sereinWatch.Token);
    }

    void SereinClosed(object? sender, EventArgs e) => StopSerein();

    void StopSerein()
    {
        Closed -= SereinClosed;
        _sereinWatch?.Cancel();
        _sereinWatch?.Dispose();
        _sereinWatch = null;
    }

    sealed record SereinEntry(string id, string author, string text);
    sealed record SereinSender(string? Name, BitmapImage? Picture);

    static SereinSender ResolveSerein(string account, string author)
    {
        string? name = null; // No display name: keep identity separate from translated UI.
        string? avatar = null;
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = Path.Combine(SereinRoot, "client.sqlite3"), Mode = SqliteOpenMode.ReadOnly,
                Pooling = false, DefaultTimeout = 1
            }.ToString());
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                SELECT name, avatar FROM messages WHERE account=$account AND author=$author
                UNION ALL
                SELECT r.value ->> '$.name', r.value ->> '$.avatar'
                FROM startup_snapshots s, json_each(cast(s.data as text),'$.channels') c,
                     json_each(c.value,'$.recipients') r
                WHERE s.account=$account AND cast(r.value ->> '$.id' as text)=$author
                LIMIT 1
                """;
            cmd.Parameters.AddWithValue("$account", account);
            cmd.Parameters.AddWithValue("$author", author);
            using var row = cmd.ExecuteReader();
            if (row.Read())
            {
                if (!row.IsDBNull(0)) name = row.GetString(0);
                if (!row.IsDBNull(1)) avatar = row.GetString(1);
            }
        }
        catch (SqliteException) { }

        var dir = new DirectoryInfo(Path.Combine(SereinRoot, "avatars", account));
        var file = dir.EnumerateFiles(author + "-*.png")
            .OrderByDescending(f => f.Name == $"{author}-{avatar}.png")
            .ThenByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
        return new(name, ReadSereinPicture(file));
    }

    static BitmapImage? ReadSereinPicture(FileInfo? file)
    {
        if (file is { Exists: true, Length: > 0 and < 4194304 })
        {
            try
            {
                using var stream = file.OpenRead();
                BitmapImage picture = new();
                picture.BeginInit();
                picture.CacheOption = BitmapCacheOption.OnLoad;
                picture.DecodePixelWidth = 128;
                picture.StreamSource = stream;
                picture.EndInit();
                picture.Freeze();
                return picture;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or FormatException) { }
        }
        return null;
    }

    sealed record SereinToast(string Title, string Text, string Image);

    static List<SereinToast> SereinHistory()
    {
        List<SereinToast> items = [];
        foreach (var toast in ToastNotificationManager.History.GetHistory("cz.viceverse.serein").Reverse())
        {
            var xml = toast.Content;
            var text = xml.GetElementsByTagName("text");
            if (text.Count == 0) continue;
            var image = xml.GetElementsByTagName("image").FirstOrDefault();
            items.Add(new(text[0].InnerText, text.Count > 1 ? text[1].InnerText : "",
                image?.Attributes?.GetNamedItem("src")?.InnerText ?? ""));
        }
        return items;
    }

    static BitmapImage? SereinToastPicture(string source)
    {
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || !uri.IsFile || uri.IsUnc) return null;
        var file = new FileInfo(uri.LocalPath);
        if (!file.FullName.StartsWith(Path.Combine(SereinRoot, "avatars") + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase) || !file.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase))
            return null;
        return ReadSereinPicture(file);
    }

    // The extension only gets events for the selected conversation.
    async Task WatchSereinToastsAsync(CancellationToken token)
    {
        Dictionary<SereinToast, int>? previous = null;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(650));
        bool failed = false;
        try
        {
            do
            {
                try
                {
                    var entries = await Task.Run(SereinHistory, token);
                    Dictionary<SereinToast, int> counts = [];
                    foreach (var entry in entries)
                    {
                        int count = counts[entry] = counts.GetValueOrDefault(entry) + 1;
                        if (previous == null || count <= previous.GetValueOrDefault(entry)) continue;
                        var picture = await Task.Run(() => SereinToastPicture(entry.Image), token);
                        token.ThrowIfCancellationRequested();
                        ShowSerein(entry.Title, entry.Text, picture, Guid.NewGuid().ToString(), true);
                    }
                    previous = counts;
                    failed = false;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    if (!failed) App.Log(ex);
                    failed = true;
                }
            } while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    async Task WatchSereinAsync(CancellationToken token)
    {
        string avatars = Path.Combine(SereinRoot, "avatars");
        Dictionary<string, DateTime> stamps = [];
        Dictionary<string, HashSet<string>> seen = [];
        DateTime started = DateTime.UtcNow;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        try
        {
            await Task.Run(async () =>
            {
                do
                {
                    try
                    {
                        if (!Directory.Exists(avatars)) continue;
                        foreach (var dir in new DirectoryInfo(avatars).EnumerateDirectories())
                        {
                            string account = dir.Name;
                            if (!ulong.TryParse(account, out _)) continue;
                            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(account))).ToLowerInvariant();
                            var file = new FileInfo(Path.Combine(SereinRoot, "extensions", "accounts", key, "island-bridge", "data.json"));
                            if (!file.Exists) { seen.Remove(account); stamps.Remove(account); continue; }
                            if (file.Length > 262144 || file.LastWriteTimeUtc == stamps.GetValueOrDefault(account)) continue;
                            var items = JsonSerializer.Deserialize<SereinEntry[]>(File.ReadAllBytes(file.FullName)) ?? [];
                            stamps[account] = file.LastWriteTimeUtc;
                            seen.TryGetValue(account, out var previous);
                            seen[account] = items.Select(m => m.id).ToHashSet();
                            if (file.LastWriteTimeUtc < started) continue;
                            foreach (var item in items)
                            {
                                if (previous?.Contains(item.id) == true || item.author == account) continue;
                                bool test = item.author == "test";
                                if (!test && !ulong.TryParse(item.author, out _)) continue;
                                var sender = ResolveSerein(account, test ? account : item.author);
                                token.ThrowIfCancellationRequested();
                                await Dispatcher.InvokeAsync(() => {
                                    if (!token.IsCancellationRequested)
                                        ShowSerein(test ? "DynamicIsland" : sender.Name ?? IslandLocale.F("system.user","Пользователь {0}",item.author), item.text, sender.Picture, item.id, unknownName: !test && sender.Name is null);
                                });
                            }
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
                } while (await timer.WaitForNextTickAsync(token));
            }, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    readonly List<(long Time, bool Toast, string Text, string Title, bool UnknownName)> _recentSerein = [];

    void ShowSerein(string title, string body, BitmapImage? picture, string id, bool toast = false, bool unknownName = false)
    {
        bool Allowed() => SereinActive && _doNotDisturb != true && Settings.Alerts && !Settings.GameMode;
        if (!Allowed()) return;
        long now = Environment.TickCount64;
        _recentSerein.RemoveAll(m => now - m.Time > 3500);
        int match = _recentSerein.FindIndex(m => m.Toast != toast && m.Text == body &&
            (m.Title == title || unknownName || m.UnknownName));
        if (match >= 0) { _recentSerein.RemoveAt(match); return; }
        _recentSerein.Add((now, toast, body, title, unknownName));
        EnqueueNotification(View.Message, Settings.DiscordMessageSeconds, () =>
        {
            MessageMark.Data = DiscordChatMark;
            MessageAvatar.ShowLocal(picture);
            MessageAvatar.Label = MessageAuthor.Text = title.Length > 0 ? title : "Serein";
            MessageWhere.Text = title == "Serein" ? "" : "Serein";
            MessageText.Text = Settings.DiscordPreview && body.Length > 0 ? body : IslandLocale.T("system.newMessage","Новое сообщение");
            _messageOpen = FocusSerein;
        }, "serein:" + id, Allowed);
    }

    static void FocusSerein()
    {
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(nint hwnd, int command);
        [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
        foreach (var process in Process.GetProcessesByName("serein"))
        using (process)
        {
            try
            {
                var hwnd = process.MainWindowHandle;
                if (hwnd == 0) continue;
                if (IsIconic(hwnd)) ShowWindowAsync(hwnd, 9);
                SetForegroundWindow(hwnd);
            }
            catch (InvalidOperationException) { }
        }
    }
}
