using System.IO;
using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace DynamicIsland;

sealed class SteamDownloads
{
    static readonly Regex Field = new("\"([^\"]+)\"\\s*\"([^\"]*)\"", RegexOptions.CultureInvariant);
    readonly Dictionary<string,(DateTime Time, LiveTask? Task)> _cache = new(StringComparer.OrdinalIgnoreCase);
    DateTime _next;
    int _revision;
    string? _cachedLocale;
    long _logLength;
    DateTime _logStamp;
    string _tail="";
    LiveTask[] _tasks = [];

    internal LiveTask[] Read(DateTime now)
    {
        var tag = Settings.UiLanguage;
        if (_cachedLocale != tag) { _cachedLocale = tag; _cache.Clear(); _next = default; }
        if (now < _next && _revision==SteamControl.Revision) return _tasks;
        _revision=SteamControl.Revision;
        _next = now.AddSeconds(3);
        var tasks = new List<LiveTask>();
        try
        {
            using var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            using var active = steam?.OpenSubKey("ActiveProcess");
            if (steam?.GetValue("SteamPath") is not string root || active?.GetValue("pid") is not int pid || pid <= 0)
                return _tasks = [];
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            if (!process.ProcessName.Equals("steam",StringComparison.OrdinalIgnoreCase)) return _tasks = [];
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(root) };
            string config = Path.Combine(root,"steamapps","libraryfolders.vdf");
            if (File.Exists(config))
                foreach (Match m in Field.Matches(File.ReadAllText(config)))
                    if (m.Groups[1].Value == "path") paths.Add(m.Groups[2].Value.Replace(@"\\",@"\"));
            foreach (var library in paths)
            {
                var folder = new DirectoryInfo(Path.Combine(library,"steamapps"));
                if (!folder.Exists) continue;
                foreach (var file in folder.EnumerateFiles("appmanifest_*.acf"))
                {
                    if (file.Length > 2_000_000) continue;
                    if (!_cache.TryGetValue(file.FullName,out var row) || row.Time != file.LastWriteTimeUtc)
                    {
                        try { _cache[file.FullName] = row = (file.LastWriteTimeUtc, Parse(File.ReadAllText(file.FullName))); }
                        catch (IOException) { continue; }
                    }
                    if (row.Task != null) tasks.Add(row.Task with { SteamRoot=root });
                }
            }
            if(tasks.Count>0)
            {
                var logInfo=new FileInfo(Path.Combine(root,"logs","content_log.txt"));
                if(logInfo.LastWriteTimeUtc!=_logStamp || logInfo.Length!=_logLength)
                {
                    using var log=new FileStream(logInfo.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                    log.Position=Math.Max(0,log.Length-65536);
                    using var reader=new StreamReader(log);
                    _tail=reader.ReadToEnd();
                    _logStamp=logInfo.LastWriteTimeUtc;
                    _logLength=logInfo.Length;
                }
                string tail=_tail;
                for(int j=0;j<tasks.Count;j++)
                {
                    var t=tasks[j];
                    string key=$" AppID {t.AppId} ";
                    int start=tail.LastIndexOf(key+"App update changed : Running Update,",StringComparison.Ordinal);
                    int stop=Math.Max(tail.LastIndexOf(key+"update canceled",StringComparison.Ordinal),tail.LastIndexOf(key+"App update changed : None",StringComparison.Ordinal));
                    if(start<0 || start<=stop || !t.Waiting) continue;
                    tasks[j]=t with {Waiting=false, Subtitle=t.RunningSubtitle ?? t.Subtitle};
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return _tasks = tasks.OrderBy(t => t.Waiting).ToArray();
    }

    internal static LiveTask? Parse(string manifest)
    {
        var fields = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Field.Matches(manifest)) fields.TryAdd(m.Groups[1].Value,m.Groups[2].Value);
        long Number(string key) => long.TryParse(fields.GetValueOrDefault(key),out long n) ? n : 0;
        long total = Number("BytesToDownload"), done = Number("BytesDownloaded"), flags = Number("StateFlags");
        if (total <= 0 || done < 0 || done >= total || !fields.TryGetValue("name",out var name)) return null;
        bool running = (flags & (256 | 1048576)) != 0;
        if (!running && (flags & 1024) == 0) return null;
        int percent = (int)Math.Clamp(Math.Ceiling(100d * done / total),0,99);
        string Size(long bytes) => bytes >= 1073741824 ? IslandLocale.F("system.gb","{0} ГБ",(bytes/1073741824d).ToString("0.##",IslandLocale.Culture())) : IslandLocale.F("system.mb","{0} МБ",(bytes/1048576d).ToString("0.#",IslandLocale.Culture()));
        var sizes = Size(done) + " / " + Size(total);
        var active = "Steam · " + IslandLocale.T("system.down","Загрузка") + " · " + sizes;
        var subtitle = running ? active : "Steam · " + IslandLocale.T("system.pause","Пауза") + " · " + sizes;
        return new LiveTask(name,subtitle,$"{percent}%",percent,true,!running,Steam:true,AppId:Number("appid")) { RunningSubtitle = active };
    }
}
