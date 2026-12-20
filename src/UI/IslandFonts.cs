using System.Windows.Media;

namespace DynamicIsland;

// IncludeAllContentForSelfExtract places Fonts beside the managed assembly.
// A file URI lets DirectWrite reuse the font instead of opening WPF package streams.
public static class IslandFonts
{
    // TEMP can contain an 8.3 alias. DirectWrite needs the canonical long path.
    internal static readonly Uri Base = new(System.IO.Path.GetFullPath(AppContext.BaseDirectory), UriKind.Absolute);
    public static FontFamily Text { get; } = new(Base, "./Fonts/#SF Pro Text, SF Pro Text, Segoe UI Variable Display, Segoe UI");
    public static FontFamily Display { get; } = new(Base, "./Fonts/#SF Pro Display, SF Pro Display, Segoe UI Variable Display, Segoe UI");
}
