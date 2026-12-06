using System.Globalization;

namespace MyMinimalist.Core;

/// <summary>A web address as a browser shows it, reduced to what rules look at.</summary>
public readonly record struct WebAddress(string Host, string Path);

public static class Domains
{
    /// <summary>True if <paramref name="host"/> is <paramref name="domain"/> itself or any subdomain of it (m.facebook.com matches facebook.com).</summary>
    public static bool Matches(string host, string domain) =>
        host == domain || host.EndsWith("." + domain, StringComparison.Ordinal);

    /// <summary>
    /// Extracts the host from what a browser shows in its address bar, e.g. "facebook.com",
    /// "m.facebook.com/home.php", "https://www.instagram.com/x?y". Returns null for search terms,
    /// internal pages (chrome://, about:) and anything else that is not a web address.
    /// </summary>
    public static string? HostOf(string? raw) => Parse(raw)?.Host;

    /// <summary>
    /// Like <see cref="HostOf"/>, but keeps the path too: "m.youtube.com/shorts/abc?x=1" → (m.youtube.com, /shorts/abc).
    /// Both are lower case, and internationalised hosts are in their ASCII (punycode) form. The path is "/" when
    /// the browser shows only the host.
    /// </summary>
    public static WebAddress? Parse(string? raw)
    {
        if (raw is null) return null;
        var s = raw.Trim().TrimEnd('…').ToLowerInvariant();
        if (s.Length is 0 or > 4096) return null;
        if (s.Any(char.IsWhiteSpace)) return null;
        if (s.StartsWith("view-source:", StringComparison.Ordinal)) s = s["view-source:".Length..];
        var schemeEnd = s.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd >= 0)
        {
            var scheme = s[..schemeEnd];
            if (scheme != "http" && scheme != "https") return null;
            s = s[(schemeEnd + 3)..];
        }
        var authority = Before(Before(Before(s, '/'), '?'), '#');
        var host = ToAscii(Before(AfterLast(authority, '@'), ':').TrimEnd('.'));
        if (host is null || !IsValidHost(host)) return null;
        var path = Before(Before(s[authority.Length..], '?'), '#');
        return new WebAddress(host, path.Length == 0 ? "/" : path);
    }

    /// <summary>
    /// Normalises a site typed by the user ("https://www.Facebook.com/foo" → "facebook.com").
    /// A leading "www." is dropped so the entry covers the whole site.
    /// </summary>
    public static string? NormalizeEntry(string input)
    {
        var host = HostOf(input.Trim());
        if (host is null) return null;
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        return IsValidHost(host) ? host : null;
    }

    public static bool IsIpv4(string host)
    {
        var labels = host.Split('.');
        return labels.Length == 4 && labels.All(label =>
            label.Length is > 0 and <= 3 &&
            label.All(char.IsAsciiDigit) &&
            int.Parse(label, CultureInfo.InvariantCulture) <= 255);
    }

    private static bool IsValidHost(string host)
    {
        if (host.Length is < 3 or > 253) return false;
        var labels = host.Split('.');
        if (labels.Length < 2) return false;
        foreach (var label in labels)
        {
            if (label.Length is 0 or > 63) return false;
            if (!label.All(c => char.IsLetterOrDigit(c) || c == '-')) return false;
        }
        if (IsIpv4(host)) return true;
        var tld = labels[^1];
        return tld.Length >= 2 && tld.Any(c => char.IsLetter(c) || c == '-');
    }

    /// <summary>"bücher.de" → "xn--bcher-kva.de". Null if it can't be converted.</summary>
    private static string? ToAscii(string host)
    {
        if (host.All(char.IsAscii)) return host;
        try
        {
            return new IdnMapping().GetAscii(host).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string Before(string s, char c)
    {
        var i = s.IndexOf(c);
        return i < 0 ? s : s[..i];
    }

    private static string AfterLast(string s, char c)
    {
        var i = s.LastIndexOf(c);
        return i < 0 ? s : s[(i + 1)..];
    }
}
