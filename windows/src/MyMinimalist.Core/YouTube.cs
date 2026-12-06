using System.Text;
using System.Text.RegularExpressions;

namespace MyMinimalist.Core;

/// <summary>
/// What rules block on YouTube besides whole sites: Shorts, and channels. A channel is kept the way the user wrote it
/// ("Rick Astley", "@RickAstleyYT") and compared by <see cref="Key"/>, so "@MrBeast", "Mr Beast" and "mrbeast" are
/// the same channel. Same rules as the Android app.
/// </summary>
public static class YouTube
{
    public const int MaxLength = 100;

    private static readonly Regex HandleLink = new(@"youtube\.com/(@[^/?#\s]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex NameLink = new(@"youtube\.com/(?:c|user)/([^/?#\s]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Spaces = new(@"\s+");

    /// <summary>
    /// Comparable form of a channel name or handle: letters and digits only, lower case, accents removed.
    /// Null if fewer than two remain.
    /// </summary>
    public static string? Key(string? raw)
    {
        if (raw is null) return null;
        var decomposed = raw.Normalize(NormalizationForm.FormD);
        var key = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (char.IsLetterOrDigit(c)) key.Append(char.ToLowerInvariant(c));
        }
        return key.Length >= 2 ? key.ToString() : null;
    }

    public static bool Same(string a, string b) => Key(a) is { } key && key == Key(b);

    /// <summary>
    /// Cleans what the user typed: a channel name, an @handle, or a link to a channel ("youtube.com/@handle/videos"
    /// → "@handle"). Null if it can't name a channel, e.g. a video link or a youtube.com/channel/UC… id.
    /// </summary>
    public static string? ParseInput(string? input)
    {
        if (input is null) return null;
        var s = input.Trim();
        var link = HandleLink.Match(s);
        if (!link.Success) link = NameLink.Match(s);
        if (link.Success) s = Unescape(link.Groups[1].Value);
        if (s.Contains("youtube.com/", StringComparison.OrdinalIgnoreCase) || s.Contains("youtu.be/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        s = Spaces.Replace(s, " ");
        return s.Length <= MaxLength && Key(s) is not null ? s : null;
    }

    /// <summary>
    /// True for YouTube's Shorts player: youtube.com/shorts/… (one Short) and youtube.com/shorts (a random one).
    /// </summary>
    public static bool IsShorts(WebAddress address) =>
        Domains.Matches(address.Host, "youtube.com") &&
        (address.Path.TrimEnd('/') == "/shorts" || address.Path.StartsWith("/shorts/", StringComparison.Ordinal));

    /// <summary>
    /// The channel whose page <paramref name="address"/> is: youtube.com/@handle, /c/name or /user/name, and any of
    /// their tabs (/videos, /shorts…). Null for every other address.
    /// </summary>
    public static string? OnPage(WebAddress address)
    {
        if (!Domains.Matches(address.Host, "youtube.com")) return null;
        var segments = address.Path.Trim('/').Split('/');
        var first = segments[0];
        if (first.StartsWith('@') && first.Length > 1) return Unescape(first);
        if (first is "c" or "user" && segments.Length > 1 && segments[1].Length > 0) return Unescape(segments[1]);
        return null;
    }

    /// <summary>
    /// The id of the YouTube video an address bar shows: youtube.com/watch?v=…, /shorts/…, /live/…, /embed/…, and
    /// youtu.be/…. Null for anything else. Video ids are case-sensitive, so this reads the address as shown.
    /// </summary>
    public static string? VideoId(string? shown)
    {
        if (Domains.Parse(shown) is not { } address) return null;
        var shortLink = Domains.Matches(address.Host, "youtu.be");
        if (!shortLink && !Domains.Matches(address.Host, "youtube.com") && !Domains.Matches(address.Host, "youtube-nocookie.com"))
        {
            return null;
        }
        var (path, query) = PathAndQuery(shown!);
        var segments = path.Trim('/').Split('/');
        string? id = shortLink ? segments[0] : segments[0].ToLowerInvariant() switch
        {
            "watch" => QueryValue(query, "v"),
            "shorts" or "live" or "embed" or "v" when segments.Length > 1 => segments[1],
            _ => null,
        };
        return id is not null && IsVideoId(id) ? id : null;
    }

    private static bool IsVideoId(string id) =>
        id.Length == 11 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>"https://www.youtube.com/watch?v=Ab1&amp;t=5#x" → ("/watch", "v=Ab1&amp;t=5"), keeping the case.</summary>
    private static (string Path, string Query) PathAndQuery(string shown)
    {
        var s = shown.Trim().TrimEnd('…');
        if (s.StartsWith("view-source:", StringComparison.OrdinalIgnoreCase)) s = s["view-source:".Length..];
        var schemeEnd = s.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd >= 0) s = s[(schemeEnd + 3)..];
        var fragment = s.IndexOf('#');
        if (fragment >= 0) s = s[..fragment];
        var query = "";
        var queryStart = s.IndexOf('?');
        if (queryStart >= 0)
        {
            query = s[(queryStart + 1)..];
            s = s[..queryStart];
        }
        var pathStart = s.IndexOf('/');
        return (pathStart >= 0 ? s[pathStart..] : "/", query);
    }

    private static string? QueryValue(string query, string name)
    {
        foreach (var pair in query.Split('&'))
        {
            if (pair.StartsWith(name + "=", StringComparison.Ordinal)) return pair[(name.Length + 1)..];
        }
        return null;
    }

    private static string Unescape(string s)
    {
        try
        {
            return Uri.UnescapeDataString(s);
        }
        catch (Exception)
        {
            return s;
        }
    }
}
