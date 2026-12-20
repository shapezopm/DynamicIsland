using System.Text.RegularExpressions;
using System.IO;

namespace DynamicIsland;

static class ReleaseNotes
{
    // Only plain text reaches the UI. Never resolve embedded images or links.
    internal static string Plain(string text)
    {
        if (text.Length > 65536) return "";
        var lines = new List<string>();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length > 2048 || line.StartsWith('<') || line.StartsWith("Скачать с GitHub")) continue;
            line = Regex.Replace(line, @"!\[[^\]]*\](?:\([^)]*\)|\[[^\]]*\])|<[^>]*>", "");
            line = Regex.Replace(line, @"\[([^\]]*)\]\([^)]*\)", "$1");
            line = Regex.Replace(line, @"https?://\S+", "").TrimStart('#',' ').Replace("**","").Replace("&#39;","'").Trim();
            if (line == "Что нового" || line.Length == 0 && (lines.Count == 0 || lines[^1] == "")) continue;
            lines.Add(line.StartsWith("- ") ? "• " + line[2..] : line);
        }
        return string.Join("\n", lines).Trim();
    }

    public static string Read(Version version)
    {
        using Stream? resource = typeof(ReleaseNotes).Assembly.GetManifestResourceStream($"UpdateNotes/{version}.txt");
        if (resource is null) return "";
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd().Trim();
    }
}
