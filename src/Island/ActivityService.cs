using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace DynamicIsland;

sealed record LiveTask(string Name, string Subtitle, string Value, int? Percent, bool IsDownload = false, bool Waiting = false,
    IntPtr Window = default, uint Owner = 0, bool Steam = false, bool? Paused = null, long AppId=0, string? SteamRoot=null, Guid Browser=default, int DownloadId=-1, string? Started=null)
{
    public double Fraction => (Percent??0)/100d;
    public bool CanControl => Steam || Paused.HasValue;
    public string CommandLabel => (Steam ? Waiting : Paused==true) ? IslandLocale.T("welcome.continue","Продолжить") : IslandLocale.T("system.cmdPause","Приостановить");
    internal string? RunningSubtitle { get; init; }
    internal string? IdentityName { get; init; }
    public object Identity => (Browser, DownloadId, Started, AppId, Window, Owner, IdentityName ?? Name);
}

sealed class ActivityService : IDisposable
{
    static readonly Regex Progress = new(@"(?<![\d.,])(100|[0-9]{1,2})(?:[.,]\d+)?\s*%", RegexOptions.CultureInvariant);
    static readonly Guid DownloadsId = new("374DE290-123F-4565-9164-39C4925E467B");
    static readonly TimeSpan Recent = TimeSpan.FromSeconds(30);

    delegate bool WindowCallback(IntPtr hwnd, IntPtr state);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, IntPtr state);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int length);
    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token,
        [MarshalAs(UnmanagedType.LPWStr)] out string path);

    // A file held open by a browser can grow without its last-write timestamp changing.
    readonly Dictionary<string, (long Size, DateTime Seen)> _downloads = new(StringComparer.OrdinalIgnoreCase);
    FileSystemWatcher? _watcher;
    string _folder = "";
    DateTime _nextCheck;
    int _dirty = 1;
    volatile bool _disposed;

    public event Action<string>? Completed;

    internal void WatchCompletions()
    {
        if (SHGetKnownFolderPath(in DownloadsId, 0x4000, IntPtr.Zero, out var folder) == 0) Watch(folder);
    }

    internal static bool IsCompletedRename(string oldName, string newName)
    {
        static bool Partial(string name) => Path.GetExtension(name).ToLowerInvariant() is ".crdownload" or ".part" or ".download";
        return Partial(oldName) && !Partial(newName) && !newName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
    }

    public bool DownloadsChanged => Volatile.Read(ref _dirty) != 0;

    public void Dispose()
    {
        _disposed = true;
        Interlocked.Exchange(ref _watcher, null)?.Dispose();
    }

    void Watch(string folder)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName };
            watcher.Filters.Add("*.crdownload");
            watcher.Filters.Add("*.part");
            watcher.Filters.Add("*.download");
            watcher.Created += Changed;
            watcher.Deleted += Changed;
            watcher.Renamed += (sender, e) =>
            {
                Changed(sender, e);
                if (!_disposed && IsCompletedRename(e.OldFullPath, e.FullPath)) Completed?.Invoke(e.FullPath);
            };
            watcher.Error += (_, _) =>
            {
                if (Interlocked.CompareExchange(ref _watcher, null, watcher) == watcher) watcher.Dispose();
                Interlocked.Exchange(ref _dirty, 1);
            };
            watcher.EnableRaisingEvents = true;
            Interlocked.Exchange(ref _watcher, watcher)?.Dispose();
            // The UI can turn off monitoring while the worker is opening the folder.
            if (_disposed) Interlocked.Exchange(ref _watcher, null)?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            watcher?.Dispose();
        }
    }

    void Changed(object sender, FileSystemEventArgs e) => Interlocked.Exchange(ref _dirty, 1);

    readonly SteamDownloads _steam = new();
    public LiveTask[] Read()
    {
        var tasks = new List<LiveTask>();
        var caption = new StringBuilder(512);
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || GetClassName(hwnd, caption, caption.Capacity) == 0) return true;
            string kind = caption.ToString();
            if (kind is not ("OperationStatusWindow" or "#32770" or "WinRAR")) return true;
            if (GetWindowText(hwnd, caption, caption.Capacity) == 0 || !caption.ToString().Contains('%')) return true;
            GetWindowThreadProcessId(hwnd, out uint id);
            try
            {
                using var owner = Process.GetProcessById((int)id);
                if (FromCaption(kind=="OperationStatusWindow" ? "explorer" : owner.ProcessName, caption.ToString()) is { } task)
                    tasks.Add(task with { Window=hwnd, Owner=id });
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            return true;
        }, IntPtr.Zero);

        try
        {
            DateTime now = DateTime.UtcNow;
            tasks.AddRange(_steam.Read(now));
            string folder = _folder;
            if (now >= _nextCheck && SHGetKnownFolderPath(in DownloadsId, 0x4000, IntPtr.Zero, out var current) == 0)
                folder = current;
            var remote=BrowserLikes.Downloads();
            tasks.AddRange(remote);
            if (folder.Length > 0)
                tasks.AddRange(Downloads(folder, now).Where(local=>!remote.Any(d=>SameFile(local.Name,d.Name))));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        for(int i=0;i<tasks.Count;i++)
        {
            var task=tasks[i];
            if(task.Window==IntPtr.Zero) continue;
            bool? paused=OperationControl.State(task);
            if(paused.HasValue) tasks[i]=task with { Paused=paused, Waiting=paused.Value };
        }
        return tasks.OrderBy(t=>t.Waiting).ToArray();
    }

    internal static LiveTask? FromCaption(string process, string caption)
    {
        string app = process.ToLowerInvariant();
        string? title = app switch
        {
            "explorer" => IslandLocale.T("system.files","Файлы"),
            "7zg" or "7zfm" => "7-Zip",
            "winrar" => "WinRAR",
            "idman" or "fdm" => IslandLocale.T("system.down","Загрузка"),
            _ => null,
        };
        Match match = Progress.Match(caption);
        if (title == null || !match.Success) return null;
        int progress = int.Parse(match.Groups[1].Value);
        return new LiveTask(title, caption, progress + "%", progress, IsDownload: app is "idman" or "fdm") { IdentityName = app };
    }

    static bool SameFile(string part,string name)
    {
        if(part.Equals(name,StringComparison.OrdinalIgnoreCase)) return true;
        // Firefox inserts a random suffix before the original extension.
        string stem=Path.GetFileNameWithoutExtension(name);
        return part.StartsWith(stem+".",StringComparison.OrdinalIgnoreCase)
            && part.EndsWith(Path.GetExtension(name),StringComparison.OrdinalIgnoreCase)
            && part.Length==name.Length+9;
    }

    readonly HashSet<string> _observed=new(StringComparer.OrdinalIgnoreCase);
    internal IEnumerable<LiveTask> Downloads(string folder, DateTime now)
    {
        bool dirty = Interlocked.Exchange(ref _dirty, 0) != 0;
        if (_folder != folder)
        {
            Interlocked.Exchange(ref _watcher, null)?.Dispose();
            _folder = folder;
            _downloads.Clear();
            _observed.Clear();
            _nextCheck = default;
        }
        if (_watcher == null && (now >= _nextCheck || dirty)) Watch(folder);
        if (_watcher == null || now >= _nextCheck || dirty)
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
            {
                if (file.Extension.ToLowerInvariant() is ".crdownload" or ".part" or ".download")
                    _downloads.TryAdd(file.Name, (file.Length, file.LastWriteTimeUtc));
            }
            if (now >= _nextCheck) _nextCheck = now + Recent;
        }
        foreach (string name in _downloads.Keys.ToArray())
        {
            var file = new FileInfo(Path.Combine(folder, name));
            if (!file.Exists)
            {
                _downloads.Remove(name);
                _observed.Remove(name);
                continue;
            }
            var previous = _downloads[name];
            DateTime changed = previous.Size != file.Length ? now : file.LastWriteTimeUtc;
            if (previous.Seen > changed) changed = previous.Seen;
            _downloads[file.Name] = (file.Length, changed);
            if(now-changed<=TimeSpan.FromHours(24)) _observed.Add(name);
            else if(!_observed.Contains(name)) continue;
            double megabytes = file.Length / 1048576d;
            string size = megabytes < 1 ? IslandLocale.F("system.kb","{0} КБ",file.Length / 1024) :
                megabytes < 1024 ? IslandLocale.F("system.mb","{0} МБ",megabytes.ToString("0.#",IslandLocale.Culture())) : IslandLocale.F("system.gb","{0} ГБ",(megabytes / 1024).ToString("0.#",IslandLocale.Culture()));
            bool waiting = now - changed > TimeSpan.FromSeconds(5);
            yield return new(Path.GetFileNameWithoutExtension(file.Name), waiting ? IslandLocale.T("system.waitPause","Пауза или ожидание") : IslandLocale.T("system.down","Загрузка"),
                size, null, IsDownload: true, Waiting: waiting);
        }
    }
}
