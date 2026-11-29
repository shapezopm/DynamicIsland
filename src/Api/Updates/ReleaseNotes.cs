using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DynamicIsland;

static class ReleaseNotes
{
    static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);
    static readonly Regex Description = new(@"<div\b[^>]*\bdata-test-selector=[""']body-content[""'][^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout);
    static readonly Regex Tags = new(@"<!--[\s\S]*?-->|<(?<end>/)?(?<name>[a-z][a-z0-9-]*)\b(?:[^'""<>]|""[^""]*""|'[^']*')*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout);
    static readonly Regex Whitespace = new(@"\s+", RegexOptions.CultureInvariant, MatchTimeout);

    public static string? ExtractDescription(string page)
    {
        Match start = Description.Match(page);
        if (!start.Success) return null;

        int first = start.Index + start.Length;
        int depth = 1;
        for (Match tag = Tags.Match(page, first); tag.Success; tag = tag.NextMatch())
        {
            if (!tag.Groups["name"].Value.Equals("div", StringComparison.OrdinalIgnoreCase)) continue;
            depth += tag.Groups["end"].Success ? -1 : 1;
            if (depth == 0) return page[first..tag.Index];
        }
        return null;
    }

    public static string Read(JsonElement release)
    {
        if (release.TryGetProperty("body_html", out JsonElement html) && html.ValueKind == JsonValueKind.String)
            return FromHtml(html.GetString()!);

        if (release.TryGetProperty("body", out JsonElement markdown) && markdown.ValueKind == JsonValueKind.String)
            return Lines(markdown.GetString()!);

        return "";
    }

    static string FromHtml(string html)
    {
        string text = Tags.Replace(Whitespace.Replace(html, " "), tag => tag.Groups["name"].Value.ToLowerInvariant() switch
        {
            "li" when !tag.Groups["end"].Success => "\n•  ",
            "li" or "p" or "div" or "br" or "blockquote" or "hr" or "pre" or "tr"
                or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" => "\n",
            "td" or "th" when tag.Groups["end"].Success => " ",
            _ => "",
        });
        return Lines(WebUtility.HtmlDecode(text));
    }

    static string Lines(string text) => string.Join('\n',
        text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
}
