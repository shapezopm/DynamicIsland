namespace DynamicIsland;

// One display string, never a history: metadata usually stays unchanged
// across the mini-player's 100 ms lyric ticks. MainWindow drops it on exit.
internal struct CompactTrackCaption
{
    string? _name, _artist, _caption;

    public string Get(string name, string artist)
    {
        if (name.Length == 0) { this = default; return ""; }
        if (_name == name && _artist == artist) return _caption!;
        string title = Clean(name);
        string by = artist.Length != 0 && title.Length != 0 ? Clean(artist) : "";
        _name = name;
        _artist = artist;
        return _caption = by.Length == 0 ? title : $"{by} - {title}";
    }

    static string Clean(string value) =>
        string.Concat(value.Where(c => c is not ('\u00AD' or '\u200B' or '\u2060' or '\uFEFF')
            && !char.IsControl(c))).Trim();
}
