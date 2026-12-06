using System.Text;

namespace MyMinimalist.Core;

/// <summary>
/// The section this app keeps in the Windows hosts file. Pure text in, text out, so it can be tested anywhere.
/// </summary>
/// <remarks>
/// The section goes at the top of the file, because the first entry for a name wins. Other entries that would send
/// a blocked name somewhere real are commented out with <see cref="OffPrefix"/> while the block lasts, and restored
/// when it ends. Everything else in the file is left as it is.
/// </remarks>
public static class HostsFile
{
    public const string Begin = "# >>> my minimalist: blocked sites. Edits inside this section are undone. >>>";
    public const string End = "# <<< my minimalist <<<";
    public const string OffPrefix = "#[my minimalist: off while blocked] ";
    private const string Newline = "\r\n";

    /// <summary>
    /// Hosts files can't say "and every subdomain", so each blocked site is also listed with the subdomains
    /// people actually type or get sent to. Browser policies cover the rest in the browsers that support them.
    /// </summary>
    public static readonly IReadOnlyList<string> CommonSubdomains =
        ["www", "m", "mobile", "web", "touch", "app", "beta", "new", "old", "en"];

    /// <summary>Every host name to send nowhere while <paramref name="blockedDomains"/> are blocked, sorted.</summary>
    public static IReadOnlyList<string> HostnamesFor(IEnumerable<string> blockedDomains)
    {
        var domains = blockedDomains.Where(d => !Domains.IsIpv4(d)).ToList();
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var domain in domains)
        {
            names.Add(domain);
            foreach (var sub in CommonSubdomains) AddIfValid(names, sub + "." + domain);
        }
        foreach (var preset in Presets.All)
        {
            if (!preset.Domains.Any(domains.Contains)) continue;
            foreach (var host in preset.Hosts) AddIfValid(names, host);
        }
        return names.ToArray();
    }

    /// <summary>
    /// Returns <paramref name="existing"/> with this app's section replaced by one for <paramref name="hostnames"/>
    /// (or removed when there are none), and other entries for blocked names switched off or back on.
    /// Applying it twice gives the same text as applying it once.
    /// </summary>
    public static string Merge(string existing, IReadOnlyCollection<string> hostnames, IReadOnlyCollection<string> blockedDomains)
    {
        if (hostnames.Count == 0 &&
            !existing.Contains(Begin, StringComparison.Ordinal) &&
            !existing.Contains(OffPrefix, StringComparison.Ordinal))
        {
            return existing; // nothing of ours in there: don't touch the file at all
        }

        var kept = new List<string>();
        var inside = false;
        foreach (var line in SplitLines(existing))
        {
            var trimmed = line.Trim();
            if (trimmed == Begin)
            {
                inside = true;
                continue;
            }
            if (trimmed == End)
            {
                inside = false;
                continue;
            }
            // Inside our section only our own entries are dropped; anything else someone added is kept.
            if (inside && (trimmed.Length == 0 || IsOwnEntry(trimmed))) continue;
            kept.Add(line);
        }
        while (kept.Count > 0 && kept[^1].Trim().Length == 0) kept.RemoveAt(kept.Count - 1);

        for (var i = 0; i < kept.Count; i++)
        {
            var line = kept[i];
            if (line.StartsWith(OffPrefix, StringComparison.Ordinal))
            {
                var original = line[OffPrefix.Length..];
                if (!Overrides(original, blockedDomains)) kept[i] = original;
            }
            else if (Overrides(line, blockedDomains))
            {
                kept[i] = OffPrefix + line;
            }
        }

        var text = new StringBuilder();
        if (hostnames.Count > 0)
        {
            text.Append(Begin).Append(Newline);
            foreach (var host in hostnames)
            {
                text.Append("0.0.0.0 ").Append(host).Append(Newline);
                text.Append(":: ").Append(host).Append(Newline);
            }
            text.Append(End).Append(Newline);
        }
        foreach (var line in kept) text.Append(line).Append(Newline);
        return text.ToString();
    }

    /// <summary>True if <paramref name="line"/> is an entry that sends a blocked name to a real address.</summary>
    private static bool Overrides(string line, IReadOnlyCollection<string> blockedDomains)
    {
        if (blockedDomains.Count == 0) return false;
        var hash = line.IndexOf('#');
        var entry = hash >= 0 ? line[..hash] : line;
        var parts = entry.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || IsBlackhole(parts[0])) return false;
        return parts.Skip(1).Any(name =>
        {
            var host = name.ToLowerInvariant().TrimEnd('.');
            return blockedDomains.Any(domain => Domains.Matches(host, domain));
        });
    }

    private static bool IsBlackhole(string address) =>
        address is "0.0.0.0" or "::" or "::1" || address.StartsWith("127.", StringComparison.Ordinal);

    private static bool IsOwnEntry(string trimmed) =>
        trimmed.StartsWith("0.0.0.0 ", StringComparison.Ordinal) || trimmed.StartsWith(":: ", StringComparison.Ordinal);

    private static void AddIfValid(SortedSet<string> names, string host)
    {
        if (host.Length <= 253) names.Add(host);
    }

    private static string[] SplitLines(string text) =>
        text.Length == 0 ? [] : text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
}
