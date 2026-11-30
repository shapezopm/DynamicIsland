using System.IO;

namespace DynamicIsland;

static class ReleaseNotes
{
    public static string Read(Version version)
    {
        using Stream? resource = typeof(ReleaseNotes).Assembly.GetManifestResourceStream($"UpdateNotes/{version}.txt");
        if (resource is null) return "";
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd().Trim();
    }
}
