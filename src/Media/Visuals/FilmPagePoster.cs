using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace DynamicIsland;

static partial class FilmPagePoster
{
    const string Site = "filmlord.tv";
    const string Images = "img.filmlord.tv";
    const int MaxPageBytes = 512 * 1024;
    static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(4) };

    internal readonly record struct Result(bool Matched, ImageSource? Art = null, Color[]? Palette = null);

    internal static bool MayBeFilm(string title, string artist) =>
        string.IsNullOrWhiteSpace(artist) && (Year().IsMatch(title)
            || title.StartsWith("Смотреть фильм ", StringComparison.OrdinalIgnoreCase));

    internal static bool IsPage(Uri page) => OnHost(page, Site) &&
        page.AbsolutePath.EndsWith(".html", StringComparison.OrdinalIgnoreCase);

    internal static bool MatchesTitle(string pageTitle, string title)
    {
        string page = Fold(pageTitle), media = Fold(title);
        return media.Length > 0 && (" " + page + " ").Contains(" " + media + " ", StringComparison.OrdinalIgnoreCase);
    }

    internal static async Task<Result> FindAsync(string source, string title, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(4));
        CancellationToken ct = limit.Token;
        bool matched = false;
        try
        {
            Uri? page = await Task.Run(() => SourceApp.FindFilmPage(source, title, ct), ct).WaitAsync(ct).ConfigureAwait(false);
            if (page is null) return default;
            matched = true;
            using var request = new HttpRequestMessage(HttpMethod.Get, page);
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0");
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxPageBytes) return new(matched);
            await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var html = new MemoryStream();
            await CoverFallback.CopyLimitedAsync(body, html, MaxPageBytes, ct).ConfigureAwait(false);
            string markup = System.Text.Encoding.UTF8.GetString(html.GetBuffer(), 0, (int)html.Length);
            if (PosterUri(markup, page) is not { } poster) return new(matched);

            using var image = await CoverFallback.DownloadAsync(poster.AbsoluteUri, ct, page).ConfigureAwait(false);
            if (image is null) return new(matched);
            var (art, palette) = CoverPalette.Decode(image);
            return new(matched, art, palette);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException
            or NotSupportedException or FileFormatException)
        {
            return new(matched);
        }
    }

    internal static Uri? PosterUri(string markup, Uri page)
    {
        foreach (Match tag in MetaTag().Matches(markup))
        {
            string? property = null, content = null;
            foreach (Match attr in MetaAttribute().Matches(tag.Value))
            {
                string name = attr.Groups[1].Value;
                string value = WebUtility.HtmlDecode(attr.Groups[3].Value);
                if (name.Equals("property", StringComparison.OrdinalIgnoreCase)) property = value;
                else if (name.Equals("content", StringComparison.OrdinalIgnoreCase)) content = value;
            }
            if (!string.Equals(property, "og:image", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(content) || !Uri.TryCreate(page, content.Trim(), out Uri? uri)
                || !(OnHost(uri, Site) || OnHost(uri, Images))) continue;
            const string posters = "/static/posters/";
            if (!uri.AbsolutePath.StartsWith(posters, StringComparison.Ordinal)) continue;
            return OnHost(uri, Site)
                ? new Uri($"https://{Images}{posters}w250/{Path.GetFileName(uri.AbsolutePath)}")
                : uri;
        }
        return null;
    }

    static bool OnHost(Uri uri, string host) => uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase);

    static string Fold(string value) => Separators().Replace(value, " ").Trim();

    [GeneratedRegex(@"\b(?:19|20)[0-9]{2}\b", RegexOptions.CultureInvariant)]
    private static partial Regex Year();
    [GeneratedRegex(@"[^\p{L}\p{Nd}]+", RegexOptions.CultureInvariant)]
    private static partial Regex Separators();
    [GeneratedRegex(@"<meta\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MetaTag();
    [GeneratedRegex("""\b(property|content)\s*=\s*(["'])(.*?)\2""", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex MetaAttribute();
}
