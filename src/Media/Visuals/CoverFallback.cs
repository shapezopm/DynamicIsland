using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DynamicIsland;

// Last resort when the media session gives no usable thumbnail (some Spotify tracks, video clips, local files).
// Uses the public Deezer catalogue — the same host the lyrics search already talks to, no key, no account.
// Query only the artist and title after the local player sources have failed.
static partial class CoverFallback
{
    const int MaxJsonBytes = 256 * 1024, MaxImageBytes = 4 * 1024 * 1024;
    const string SearchUrl = "https://api.deezer.com/search?limit=12&q=";

    static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(6) };

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]")]
    private static partial Regex Brackets();

    internal static async Task<MemoryStream?> FindAsync(string title,string artist,CancellationToken token=default,double duration=0)
    {
        if(title.Length is 0 or >200 || artist.Length is 0 or >200) return null;
        var song=LyricsNormalizer.Normalize(title,artist);
        if(song.Title.Length==0 || song.Artist.Length==0 || LyricsNormalizer.IsPlaceholderArtist(song.Artist)) return null;
        var queries=new[]{ $"{Clean(artist)} {Clean(title)}", $"{song.Artist} {song.Title}", $"{song.Artist} {song.BaseTitle}" };
        foreach(string query in queries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            string? url=await FindCoverUrlAsync(query,song,duration,token).ConfigureAwait(false);
            if(url==null) continue;
            var image=await DownloadAsync(url,token).ConfigureAwait(false);
            if(image!=null) return image;
        }
        return null;
    }

    internal static bool Matches(NormalizedLyricsMetadata song,string title,string artist,double seconds,double duration)
    {
        if(seconds>0 && duration>0 && Math.Abs(seconds-duration)>Math.Max(5,duration*.035)) return false;
        var hit=LyricsNormalizer.Normalize(title,artist);
        return Fold(song.BaseTitle)==Fold(hit.BaseTitle) && Fold(hit.BaseTitle).Length>0 &&
            song.VersionTags.SequenceEqual(hit.VersionTags,StringComparer.OrdinalIgnoreCase) &&
            (Fold(song.Artist)==Fold(hit.Artist) ||
                song.Artist.Split([","," & "," feat. "],StringSplitOptions.TrimEntries).Any(a=>Fold(a)==Fold(hit.Artist) && Fold(a).Length>0));
    }

    static async Task<string?> FindCoverUrlAsync(string query,NormalizedLyricsMetadata song,double duration,CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, SearchUrl + Uri.EscapeDataString(query));
        request.Headers.UserAgent.ParseAdd(AppVersion.Product);
        using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxJsonBytes) return null;

        await using Stream body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var limited = new MemoryStream();
        await CopyLimitedAsync(body, limited, MaxJsonBytes, token).ConfigureAwait(false);
        if (limited.Length == 0) return null;
        limited.Position = 0;

        using JsonDocument json = await JsonDocument.ParseAsync(limited, cancellationToken: token).ConfigureAwait(false);
        if (!json.RootElement.TryGetProperty("data", out JsonElement hits) || hits.ValueKind != JsonValueKind.Array) return null;
        foreach (JsonElement hit in hits.EnumerateArray())
        {
            string? name = Text(hit, "artist", "name"), found = Text(hit, "title");
            double seconds=hit.TryGetProperty("duration",out var time) && time.ValueKind==JsonValueKind.Number ? time.GetDouble() : 0;
            if(name==null || found==null || !Matches(song,found,name,seconds,duration)) continue;
            foreach (string size in new[] { "cover_big", "cover_medium", "cover_xl" })
            {
                string? cover = Text(hit, "album", size);
                if (cover is not null && Uri.TryCreate(cover, UriKind.Absolute, out Uri? uri)
                    && uri.Scheme == Uri.UriSchemeHttps && uri.Host.EndsWith(".dzcdn.net", StringComparison.OrdinalIgnoreCase))
                    return uri.AbsoluteUri;
            }
        }
        return null;
    }

    internal static async Task<MemoryStream?> DownloadAsync(string url, CancellationToken token, Uri? referrer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd(referrer is null ? AppVersion.Product : "Mozilla/5.0");
        request.Headers.Referrer = referrer;
        if (referrer is not null) request.Headers.Accept.ParseAdd("image/webp,image/*;q=0.8");
        using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxImageBytes) return null;
        if (response.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true) return null;

        await using Stream body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var image = new MemoryStream((int)(response.Content.Headers.ContentLength ?? 0));
        await CopyLimitedAsync(body, image, MaxImageBytes, token).ConfigureAwait(false);
        if (image.Length == 0) return null;
        image.Position = 0;
        return image;
    }

    internal static async Task CopyLimitedAsync(Stream from, Stream to, int limit, CancellationToken token)
    {
        byte[] buffer = new byte[8192];
        int read;
        while ((read = await from.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            if (to.Length + read > limit) throw new IOException("PayloadTooLarge");
            to.Write(buffer, 0, read);
        }
    }

    static string? Text(JsonElement element, params string[] path)
    {
        foreach (string step in path)
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(step, out element)) return null;
        return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
    }

    static string Fold(string value) => new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    // Quotes break the search syntax; "(feat. …)" and "[Remastered]" only make exact matches fail.
    static string Clean(string value) => Brackets().Replace(value.Replace('"', ' '), "").Trim();
}
