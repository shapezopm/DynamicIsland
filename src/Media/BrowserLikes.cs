using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DynamicIsland;

sealed class BrowserLikes : IDisposable
{
    const int Port = 47616;
    const string Path = "/music/";
    const string SpotifyPath = "/music/spotify-desktop/";
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    readonly CancellationTokenSource _stop = new();
    readonly HttpListener _listener = new();
    readonly byte[] _secret;
    readonly byte[] _spotifySecret;
    readonly ConcurrentDictionary<Guid, Connection> _connections = new();

    internal sealed record Track(string Service, string Key, int Tab, bool? Liked, bool Playing, string? Blocked)
    {
        internal Guid ConnectionId { get; init; }
        public bool Focused { get; init; }
        public string? NavigationError { get; init; }
    }

    sealed class Connection(WebSocket socket, bool spotifyDesktop)
    {
        internal bool SpotifyDesktop { get; } = spotifyDesktop;
        internal WebSocket Socket { get; } = socket;
        internal Guid Id { get; } = Guid.NewGuid();
        internal SemaphoreSlim SendLock { get; } = new(1, 1);
        internal ConcurrentDictionary<string, TaskCompletionSource<Track?>> Requests { get; } = new();
    }

    sealed record Transfer(int Id,string Name,string Started,long Received,long Total,bool Paused);
    static readonly ConcurrentDictionary<Guid,(Connection Owner,LiveTask[] Rows)> Transfers=new();
    internal sealed record BufferSignal(string State, string Title, double Position, double Duration, int Tab, int Frame,
        string Token, long ObservedAt, string Engine, string? Artist);
    internal event Action<Guid,BufferSignal?>? BufferChanged;
    internal event Action<string>? DownloadComplete;
    internal static LiveTask[] Downloads()=>Transfers.Values.SelectMany(t=>t.Rows).ToArray();

    static void SetDownloads(Connection owner,JsonElement items)
    {
        var rows=new List<LiveTask>();
        foreach(var d in items.Deserialize<Transfer[]>(Json) ?? [])
        {
            if(d.Id<0 || string.IsNullOrEmpty(d.Started) || string.IsNullOrWhiteSpace(d.Name) || d.Received<0) continue;
            int? pct=d.Total>0 ? (int)Math.Clamp(100d*d.Received/d.Total,0,99) : null;
            static string Size(long n) {
                var culture=IslandLocale.Culture(); // Binary IEC units have a language-independent symbol.
                return n>=1073741824 ? (n/1073741824d).ToString("0.##",culture)+" GiB" : n>=1048576 ? (n/1048576d).ToString("0.#",culture)+" MiB" : (n/1024).ToString(culture)+" KiB";
            }
            string info=(d.Paused?IslandLocale.T("media.paused", "Пауза"):IslandLocale.T("media.browser", "Браузер"))+" · "+Size(d.Received)+(d.Total>0?" / "+Size(d.Total):"");
            rows.Add(new(d.Name,info,pct.HasValue?$"{pct}%":"",pct,true,d.Paused,Paused:d.Paused,
                Browser:owner.Id,DownloadId:d.Id,Started:d.Started));
        }
        Transfers[owner.Id]=(owner,rows.ToArray());
    }

    internal async void RefreshDownloadPermissions()
    {
        foreach (var connection in _connections.Values.Where(c => !c.SpotifyDesktop))
        {
            using var timeout = new CancellationTokenSource(3000);
            try
            {
                await connection.SendLock.WaitAsync(timeout.Token);
                try { await SendAsync(connection.Socket, new { completedFiles = Settings.ShelfNotices }, timeout.Token); }
                finally { connection.SendLock.Release(); }
            }
            catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or ObjectDisposedException) { }
        }
    }

    internal static async Task<bool> ChangeDownload(LiveTask t)
    {
        if(!Transfers.TryGetValue(t.Browser,out var source) || !source.Rows.Any(r=>r.DownloadId==t.DownloadId && r.Started==t.Started && r.Waiting==t.Waiting)) return false;
        using var timeout=new CancellationTokenSource(4000);
        var c=source.Owner;
        try
        {
            await c.SendLock.WaitAsync(timeout.Token);
            try { await SendAsync(c.Socket,new {action="download",downloadId=t.DownloadId,started=t.Started,pause=!t.Waiting},timeout.Token); }
            finally { c.SendLock.Release(); }
            while(Transfers.TryGetValue(t.Browser,out var current))
            {
                var row=current.Rows.FirstOrDefault(r=>r.DownloadId==t.DownloadId && r.Started==t.Started);
                if(row==null) return false;
                if(row.Waiting!=t.Waiting) return true;
                await Task.Delay(80,timeout.Token);
            }
        }
        catch(Exception ex) when(ex is OperationCanceledException or WebSocketException or ObjectDisposedException) {}
        return false;
    }

    internal BrowserLikes(string code,int port=Port)
    {
        _secret = Convert.FromHexString(code);
        _spotifySecret = HMACSHA256.HashData(_secret, "spotify-desktop"u8);
        _listener.Prefixes.Add($"http://127.0.0.1:{port}{Path}");
    }

    internal bool Connected => _connections.Values.Any(connection => !connection.SpotifyDesktop);
    internal bool SpotifyConnected => _connections.Values.Any(connection => connection.SpotifyDesktop);
    internal event Action? Changed;

    internal void Start()
    {
        _listener.Start();
        _ = Task.Run(() => ListenAsync(_stop.Token));
    }

    async Task ListenAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException) { return; }
            _ = ServeAsync(context, token);
        }
    }

    async Task ServeAsync(HttpListenerContext context, CancellationToken token)
    {
        string origin = context.Request.Headers["Origin"] ?? "";
        string? path = context.Request.Url?.AbsolutePath;
        bool spotifyDesktop = path == SpotifyPath && origin is "https://xpui.app.spotify.com" or "https://open.spotify.com";
        bool browser = path == Path && (origin.StartsWith("chrome-extension://", StringComparison.Ordinal)
                || origin.StartsWith("moz-extension://", StringComparison.Ordinal));
        if (!context.Request.IsWebSocketRequest || !(spotifyDesktop || browser))
        {
            context.Response.StatusCode = 403;
            context.Response.Close();
            return;
        }

        Connection? connection = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            using var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
            var buffer = new byte[65536];
            string? nonce = await ReceiveAsync(socket, buffer, timeout.Token);
            if (nonce is not { Length: 64 } || !nonce.All(Uri.IsHexDigit)) return;
            string challenge = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            byte[] secret = spotifyDesktop ? _spotifySecret : _secret;
            await SendAsync(socket, new { challenge, proof = Proof(secret, "server", nonce + challenge) }, timeout.Token);
            string expected = Proof(secret, "client", nonce + challenge);
            string? actual = await ReceiveAsync(socket, buffer, timeout.Token);
            if (actual is null || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(actual)))
                return;

            var candidate = new Connection(socket, spotifyDesktop);
            await candidate.SendLock.WaitAsync(timeout.Token);
            try
            {
                connection = candidate;
                await SendAsync(socket, new { ready = true, completedFiles = Settings.ShelfNotices && !spotifyDesktop }, timeout.Token);
                _connections.TryAdd(candidate.Id, candidate);
            }
            finally { candidate.SendLock.Release(); }
            Changed?.Invoke();

            while (await ReceiveAsync(socket, buffer, token) is { } message)
            {
                if (message == "ping") continue;
                using var result = JsonDocument.Parse(message);
                var root = result.RootElement;
                if (!spotifyDesktop && root.TryGetProperty("bufferState", out var signal))
                {
                    if (signal.Deserialize<BufferSignal>(Json) is { } sample) BufferChanged?.Invoke(connection.Id,sample);
                    continue;
                }
                if (!spotifyDesktop && root.TryGetProperty("completedFile", out var file))
                {
                    if (Settings.ShelfNotices && file.ValueKind == JsonValueKind.String && file.GetString() is { } completedPath)
                        DownloadComplete?.Invoke(completedPath);
                    continue;
                }
                if(!spotifyDesktop && root.TryGetProperty("downloads",out var downloads))
                {
                    SetDownloads(connection,downloads);
                    continue;
                }
                if (root.TryGetProperty("id", out var id) && id.GetString() is { } key
                    && connection.Requests.TryGetValue(key, out var pending))
                {
                    var track = root.TryGetProperty("track", out var data) && data.ValueKind == JsonValueKind.Object
                        ? data.Deserialize<Track>(Json) : null;
                    pending.TrySetResult(track is null ? null : track with { ConnectionId = connection.Id });
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or HttpListenerException
            or IOException or JsonException or InvalidOperationException or ObjectDisposedException) { }
        finally
        {
            if (connection is not null)
            {
                BufferChanged?.Invoke(connection.Id,null);
                Transfers.TryRemove(connection.Id,out _);
                _connections.TryRemove(connection.Id, out _);
                foreach (var request in connection.Requests.Values) request.TrySetResult(null);
                Changed?.Invoke();
            }
        }
    }

    static string Proof(byte[] secret, string role, string nonce) =>
        Convert.ToHexString(HMACSHA256.HashData(secret, Encoding.ASCII.GetBytes($"{role}:{nonce}")));

    internal async Task<Track?> ReadAsync(TrackSnapshot snapshot, bool playing, Track? target, bool? liked, CancellationToken token)
    {
        if (target is not null)
            return _connections.TryGetValue(target.ConnectionId, out var owner)
                ? await RequestAsync(owner, snapshot, playing, target, liked, token) : null;

        bool spotifyDesktop = SourceApp.DesktopMusicService(snapshot.SourceApp) == "Spotify";
        var matches = (await Task.WhenAll(_connections.Values.Where(connection => connection.SpotifyDesktop == spotifyDesktop).Select(connection =>
                RequestAsync(connection, snapshot, playing, null, null, token))))
            .OfType<Track>().ToArray();
        var active = playing ? matches.Where(match => match.Playing).ToArray() : [];
        var matchingPlayback = active.Length > 0 ? active : matches;
        var ready = matchingPlayback.Where(match => match.Blocked is null).ToArray();
        var pool = ready.Length > 0 ? ready : matchingPlayback;
        return pool.Length == 1 ? pool[0] : null;
    }

    internal async Task<bool> FocusMediaTabAsync(TrackSnapshot snapshot, bool playing, Track? known, CancellationToken token)
    {
        if (known is not null && _connections.TryGetValue(known.ConnectionId, out var knownOwner)
            && !knownOwner.SpotifyDesktop)
        {
            var selected = await RequestAsync(knownOwner, snapshot, playing, known, null, token, "focus-tab");
            if (selected is { Focused: true }) return true;
            if (selected is not null)
            {
                App.Log("media navigation: " + (selected.NavigationError ?? "extension did not acknowledge tab activation"));
                if (selected.NavigationError != "tab-or-track-not-matched") return false;
            }
        }

        var candidates = (await Task.WhenAll(_connections.Values.Where(connection => !connection.SpotifyDesktop)
            .Select(connection => RequestAsync(connection, snapshot, playing, null, null, token, "find-tab"))))
            .OfType<Track>().ToArray();
        var active = playing ? candidates.Where(track => track.Playing).ToArray() : [];
        var pool = active.Length > 0 ? active : candidates;
        if (pool.Length != 1 || !_connections.TryGetValue(pool[0].ConnectionId, out var owner)) return false;
        var result = await RequestAsync(owner, snapshot, playing, pool[0], null, token, "focus-tab");
        if (result?.NavigationError is { } error) App.Log("media navigation: " + error);
        return result is { Focused: true };
    }

    internal bool CanReach(Track track) => _connections.ContainsKey(track.ConnectionId);

    async Task<Track?> RequestAsync(Connection connection, TrackSnapshot snapshot, bool playing, Track? target, bool? liked,
        CancellationToken token, string? action = null)
    {
        var pending = new TaskCompletionSource<Track?>(TaskCreationOptions.RunContinuationsAsynchronously);
        string id = Guid.NewGuid().ToString("N");
        connection.Requests[id] = pending;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token, _stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(target is null ? 1.5 : 3.5));
        try
        {
            await connection.SendLock.WaitAsync(timeout.Token);
            try
            {
                await SendAsync(connection.Socket, new
                {
                    id, snapshot.Title, snapshot.Artist, playing,
                    duration = snapshot.Duration.CanMatch ? snapshot.Duration.Value.TotalSeconds : 0,
                    target, liked, action
                }, timeout.Token);
            }
            finally { connection.SendLock.Release(); }
            var result = await pending.Task.WaitAsync(timeout.Token);
            return target is not null && result is not null
                && (target.Service != result.Service || target.Key != result.Key || target.Tab != result.Tab) ? null : result;
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or ObjectDisposedException or InvalidOperationException)
        {
            return null;
        }
        finally { connection.Requests.TryRemove(id, out _); }
    }

    static Task SendAsync(WebSocket socket, object value, CancellationToken token) =>
        socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(value, Json)), WebSocketMessageType.Text, true, token);

    static async Task<string?> ReceiveAsync(WebSocket socket, byte[] buffer, CancellationToken token)
    {
        int length = 0;
        while (length < buffer.Length)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(length), token);
            if (result.MessageType != WebSocketMessageType.Text) return null;
            length += result.Count;
            if (result.EndOfMessage) return Encoding.UTF8.GetString(buffer, 0, length);
        }
        return null;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
    }
}
