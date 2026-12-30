using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace DynamicIsland;

sealed class ObsService
{
    public enum Link { Closed, Disabled, Refused, Ready }

    enum Op { Hello = 0, Identify = 1, Identified = 2, Event = 5, Request = 6, RequestResponse = 7 }

    const int DefaultPort = 4455;
    const int RpcVersion = 1;
    const int GeneralEvents = 1 << 0, SceneEvents = 1 << 2, OutputEvents = 1 << 6;
    const int AuthenticationFailed = 4009;
    const int ConnectEveryTicks = 3;
    const int ReceiveChunk = 16 * 1024;
    internal const int MaxMessageBytes = 1024 * 1024;
    static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(2);
    static readonly TimeSpan MessageTimeout = TimeSpan.FromSeconds(5);
    static readonly string[] ProcessNames = ["obs64", "obs"];
    static readonly string ConfigPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio", "plugin_config", "obs-websocket", "config.json");
    static readonly JsonSerializerOptions Wire = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    readonly DispatcherTimer _poll = new() { Interval = PollInterval };
    readonly Dictionary<string, TaskCompletionSource<JsonElement?>> _pending = [];
    readonly SemaphoreSlim _sending = new(1, 1);
    readonly Stopwatch _sinceStatus = new();
    ClientWebSocket? _socket;
    string? _refusedPassword, _triedPassword, _recordFile;
    TimeSpan _statusDuration;
    bool _connecting;
    int _ticks, _requests;

    public ObsService()
    {
        _poll.Tick += (_, _) => OnPoll();
    }

    public event Action? Changed;
    public event Action<string, TimeSpan>? Saved;

    public Link State { get; private set; }
    bool _streaming, _starting, _unknownOutput;
    int _streamVersion, _recordVersion;
    public bool Capturing => Recording || _starting || _streaming || _unknownOutput;
    public event Action<string>? CommandFailed;
    public bool Recording { get; private set; }
    public bool Paused { get; private set; }
    public bool Busy { get; private set; }
    public string Scene { get; private set; } = "";
    public long Bytes { get; private set; }

    public bool IsReady => State == Link.Ready;

    public TimeSpan Elapsed => Recording && !Paused ? _statusDuration + _sinceStatus.Elapsed : _statusDuration;

    public void Start()
    {
        _poll.Start();
        _ = ConnectAsync();
    }

    public async Task StartRecordAsync()
    {
        if (Recording || Busy) return;
        SetBusy(true);
        if (await RequestAsync("StartRecord") == null)
        {
            SetBusy(false);
            CommandFailed?.Invoke(IslandLocale.T("system.recStartErr","Не удалось начать запись"));
        }
    }

    public async Task StopRecordAsync()
    {
        if (!Recording || Busy) return;
        SetBusy(true);
        if (await RequestAsync("StopRecord") == null)
        {
            SetBusy(false);
            CommandFailed?.Invoke(IslandLocale.T("system.recStopErr","Не удалось остановить запись"));
        }
    }

    public async Task TogglePauseAsync()
    {
        if (!Recording || Busy) return;
        if (await RequestAsync(Paused ? "ResumeRecord" : "PauseRecord") == null)
            CommandFailed?.Invoke(IslandLocale.T("system.recPauseErr","Не удалось изменить паузу"));
    }

    void OnPoll()
    {
        _ticks++;
        if (IsReady)
        {
            if (Recording) _ = RefreshRecordAsync();
            return;
        }
        if (_ticks % ConnectEveryTicks == 0) _ = ConnectAsync();
    }

    static bool IsObsRunning() => ProcessNames.Any(name =>
    {
        Process[] found = Process.GetProcessesByName(name);
        foreach (Process process in found) process.Dispose();
        return found.Length > 0;
    });

    async Task ConnectAsync()
    {
        if (_connecting || _socket != null) return;
        _connecting = true;
        try
        {
            if (!await Task.Run(IsObsRunning))
            {
                bool refresh = _unknownOutput;
                _unknownOutput = false;
                SetState(Link.Closed, refresh);
                return;
            }
            (bool enabled, int port, string password) = await Task.Run(ReadConfig);
            if (!enabled)
            {
                SetState(Link.Disabled);
                return;
            }
            if (password == _refusedPassword)
            {
                SetState(Link.Refused);
                return;
            }

            var socket = new ClientWebSocket();
            using (var timeout = new CancellationTokenSource(ConnectTimeout))
            {
                try { await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), timeout.Token); }
                catch
                {
                    socket.Dispose();
                    SetState(Link.Closed);
                    return;
                }
            }
            _socket = socket;
            _triedPassword = password;
            _ = ListenAsync(socket, password);
        }
        catch (Exception ex)
        {
            App.Log(ex);
        }
        finally
        {
            _connecting = false;
        }
    }

    static (bool Enabled, int Port, string Password) ReadConfig()
    {
        try
        {
            using JsonDocument config = JsonDocument.Parse(File.ReadAllText(ConfigPath));
            JsonElement root = config.RootElement;
            bool enabled = !root.TryGetProperty("server_enabled", out JsonElement on) || on.ValueKind != JsonValueKind.False;
            int port = root.TryGetProperty("server_port", out JsonElement p) && p.TryGetInt32(out int value) ? value : DefaultPort;
            bool locked = root.TryGetProperty("auth_required", out JsonElement auth) && auth.ValueKind == JsonValueKind.True;
            string password = locked && root.TryGetProperty("server_password", out JsonElement secret) ? secret.GetString() ?? "" : "";
            return (enabled, port, password);
        }
        catch
        {
            return (true, DefaultPort, "");
        }
    }

    async Task ListenAsync(ClientWebSocket socket, string password)
    {
        var buffer = new byte[ReceiveChunk];
        using var message = new MemoryStream();
        using var deadline = new CancellationTokenSource(MessageTimeout);
        bool identifying = false, fragmented = false;
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                WebSocketReceiveResult part = await socket.ReceiveAsync(buffer, deadline.Token);
                if (part.MessageType == WebSocketMessageType.Close) break;
                AppendTextFrame(message, buffer.AsSpan(0, part.Count), part.MessageType);
                if (!part.EndOfMessage)
                {
                    if (IsReady && !fragmented) deadline.CancelAfter(MessageTimeout);
                    fragmented = true;
                    continue;
                }

                JsonElement received;
                using (JsonDocument document = JsonDocument.Parse(message.GetBuffer().AsMemory(0, (int)message.Length)))
                    received = document.RootElement.Clone();
                message.SetLength(0);
                var op = (Op)received.GetProperty("op").GetInt32();
                if (!IsReady && op != (identifying ? Op.Identified : Op.Hello)) break;
                if (IsReady && op is Op.Hello or Op.Identified) break;
                await HandleAsync(socket, op, received, password, deadline.Token);
                if (IsReady && (fragmented || op == Op.Identified)) deadline.CancelAfter(Timeout.InfiniteTimeSpan);
                identifying = true;
                fragmented = false;
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or JsonException or InvalidDataException)
        {
        }
        catch (Exception ex)
        {
            App.Log(ex);
        }
        Drop(socket);
    }

    internal static void AppendTextFrame(MemoryStream message, ReadOnlySpan<byte> data, WebSocketMessageType kind)
    {
        if (kind != WebSocketMessageType.Text || data.Length > MaxMessageBytes - message.Length)
            throw new InvalidDataException("Invalid OBS message type or size.");
        message.Write(data);
    }

    async Task HandleAsync(ClientWebSocket socket, Op op, JsonElement message, string password, CancellationToken token)
    {
        JsonElement data = message.GetProperty("d");
        switch (op)
        {
            case Op.Hello:
                string? proof = data.TryGetProperty("authentication", out JsonElement auth)
                    ? Prove(password, auth.GetProperty("salt").GetString()!, auth.GetProperty("challenge").GetString()!)
                    : null;
                await SendAsync(socket, Op.Identify, new
                {
                    rpcVersion = RpcVersion,
                    authentication = proof,
                    eventSubscriptions = GeneralEvents | SceneEvents | OutputEvents,
                }, token);
                break;
            case Op.Identified:
                _unknownOutput = true;
                SetState(Link.Ready);
                _ = ReadOutputsAsync();
                _ = RefreshSceneAsync();
                break;
            case Op.Event:
                OnEvent(data.GetProperty("eventType").GetString(), data.TryGetProperty("eventData", out JsonElement details) ? details : default);
                break;
            case Op.RequestResponse:
                if (!_pending.Remove(data.GetProperty("requestId").GetString()!, out TaskCompletionSource<JsonElement?>? reply)) break;
                bool done = data.GetProperty("requestStatus").GetProperty("result").GetBoolean();
                reply.SetResult(done && data.TryGetProperty("responseData", out JsonElement response) ? response : done ? default(JsonElement) : null);
                break;
        }
    }

    static string Prove(string password, string salt, string challenge)
    {
        string secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)));
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
    }

    async Task ReadOutputsAsync()
    {
        var socket = _socket;
        int version = _streamVersion;
        await RefreshRecordAsync();
        if (socket != _socket || socket == null) return;
        var stream = await RequestAsync("GetStreamStatus");
        if (socket != _socket) return;
        if (version == _streamVersion && stream is { ValueKind: JsonValueKind.Object } result &&
            result.TryGetProperty("outputActive", out var active)) _streaming = active.GetBoolean();
        _unknownOutput = false;
        Changed?.Invoke();
    }

    void OnEvent(string? type, JsonElement data)
    {
        switch (type)
        {
            case "StreamStateChanged":
                _streamVersion++;
                _streaming = data.GetProperty("outputState").GetString() != "OBS_WEBSOCKET_OUTPUT_STOPPED";
                Changed?.Invoke();
                break;
            case "RecordStateChanged":
                OnRecordState(data.GetProperty("outputState").GetString(), data.TryGetProperty("outputPath", out JsonElement path) ? path.GetString() : null);
                break;
            case "RecordFileChanged":
                _recordFile = data.TryGetProperty("newOutputPath", out JsonElement next) ? next.GetString() : null;
                break;
            case "CurrentProgramSceneChanged":
                Scene = data.GetProperty("sceneName").GetString() ?? "";
                Changed?.Invoke();
                break;
            case "ExitStarted":
                if (_socket is { } socket) Drop(socket);
                break;
        }
    }

    void OnRecordState(string? state, string? path)
    {
        _recordVersion++;
        switch (state)
        {
            case "OBS_WEBSOCKET_OUTPUT_STARTING":
                _starting = Busy = true;
                break;
            case "OBS_WEBSOCKET_OUTPUT_STOPPING":
                Busy = true;
                break;
            case "OBS_WEBSOCKET_OUTPUT_STARTED":
                _starting = Busy = Paused = false;
                Recording = true;
                Bytes = 0;
                _recordFile = path;
                MarkStatus(TimeSpan.Zero);
                break;
            case "OBS_WEBSOCKET_OUTPUT_PAUSED":
                MarkStatus(Elapsed);
                Paused = true;
                break;
            case "OBS_WEBSOCKET_OUTPUT_RESUMED":
                MarkStatus(Elapsed);
                Paused = false;
                break;
            case "OBS_WEBSOCKET_OUTPUT_STOPPED":
                TimeSpan length = Elapsed;
                _starting = Busy = Recording = Paused = false;
                Bytes = 0;
                _recordFile = null;
                MarkStatus(TimeSpan.Zero);
                Changed?.Invoke();
                if (IsLocalRecordingPath(path)) Saved?.Invoke(path!, length);
                return;
        }
        Changed?.Invoke();
        if (Recording) _ = RefreshRecordAsync();
    }

    async Task RefreshRecordAsync()
    {
        int version = _recordVersion;
        if (await RequestAsync("GetRecordStatus") is not { ValueKind: JsonValueKind.Object } status || version != _recordVersion) return;
        Recording = status.GetProperty("outputActive").GetBoolean();
        Paused = Recording && status.TryGetProperty("outputPaused", out JsonElement paused) && paused.GetBoolean();
        MarkStatus(Recording && status.TryGetProperty("outputDuration", out JsonElement ms) && ms.TryGetDouble(out double length)
            ? TimeSpan.FromMilliseconds(length)
            : TimeSpan.Zero);
        if (!Recording) _recordFile = null;
        else if (_recordFile == null && await RequestAsync("GetRecordDirectory") is { ValueKind: JsonValueKind.Object } folder
            && folder.TryGetProperty("recordDirectory", out JsonElement directory) && directory.GetString() is { } path)
            _recordFile = await Task.Run(() => FindNewestFile(path));
        Bytes = Recording && _recordFile is { } file ? await Task.Run(() => MeasureFile(file)) : 0;
        Changed?.Invoke();
    }

    static string? FindNewestFile(string directory)
    {
        if (!IsLocalRecordingPath(directory)) return null;
        try { return new DirectoryInfo(directory).EnumerateFiles().MaxBy(file => file.CreationTimeUtc)?.FullName; }
        catch { return null; }
    }

    static long MeasureFile(string path)
    {
        if (!IsLocalRecordingPath(path)) return 0;
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return RandomAccess.GetLength(handle);
        }
        catch
        {
            return 0;
        }
    }

    internal static bool IsLocalRecordingPath(string? path) => path is { Length: >= 3 }
        && char.IsAsciiLetter(path[0]) && path[1] == ':' && Path.IsPathFullyQualified(path)
        && !path.AsSpan(2).Contains(':') && !path.Contains('"') && !path.Any(char.IsControl);

    async Task RefreshSceneAsync()
    {
        if (await RequestAsync("GetCurrentProgramScene") is not { ValueKind: JsonValueKind.Object } scene) return;
        Scene = (scene.TryGetProperty("sceneName", out JsonElement name) ? name : scene.GetProperty("currentProgramSceneName")).GetString() ?? "";
        Changed?.Invoke();
    }

    void MarkStatus(TimeSpan duration)
    {
        _statusDuration = duration;
        _sinceStatus.Restart();
    }

    void SetBusy(bool busy)
    {
        Busy = busy;
        Changed?.Invoke();
    }

    async Task<JsonElement?> RequestAsync(string type)
    {
        if (_socket is not { State: WebSocketState.Open } socket || !IsReady) return null;
        string id = (++_requests).ToString();
        using var timeout = new CancellationTokenSource(MessageTimeout);
        var reply = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = reply;
        try
        {
            await SendAsync(socket, Op.Request, new { requestType = type, requestId = id }, timeout.Token);
            return await reply.Task.WaitAsync(timeout.Token);
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException) { return null; }
        finally { _pending.Remove(id); }
    }

    async Task SendAsync(ClientWebSocket socket, Op op, object data, CancellationToken token)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new { op = (int)op, d = data }, Wire);
        await _sending.WaitAsync(token);
        try { await socket.SendAsync(bytes, WebSocketMessageType.Text, true, token); }
        finally { _sending.Release(); }
    }

    void Drop(ClientWebSocket socket)
    {
        if (_socket != socket) return;
        _socket = null;
        bool refused = socket.CloseStatus == (WebSocketCloseStatus)AuthenticationFailed;
        _refusedPassword = refused ? _triedPassword : null;
        socket.Abort();
        socket.Dispose();
        foreach (TaskCompletionSource<JsonElement?> reply in _pending.Values) reply.TrySetResult(null);
        _pending.Clear();
        _recordVersion++;
        _unknownOutput = Capturing;
        _starting = _streaming = Recording = Paused = Busy = false;
        Bytes = 0;
        _recordFile = null;
        MarkStatus(TimeSpan.Zero);
        SetState(refused ? Link.Refused : Link.Closed, true);
    }

    void SetState(Link state, bool force = false)
    {
        if (State == state && !force) return;
        State = state;
        Changed?.Invoke();
    }
}
