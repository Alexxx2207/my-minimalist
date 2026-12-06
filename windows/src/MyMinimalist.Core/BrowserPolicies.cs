namespace MyMinimalist.Core;

public enum PolicyFormat
{
    /// <summary>Chrome's URLBlocklist: "facebook.com" blocks the site and every subdomain.</summary>
    Chromium,

    /// <summary>Firefox's WebsiteFilter: match patterns such as "*://*.facebook.com/*". Read when Firefox starts.</summary>
    Firefox,
}

/// <summary>
/// A browser that reads a block list from machine policy (HKLM\<see cref="KeyPath"/>), as values named 1, 2, 3….
/// </summary>
public sealed record BrowserPolicy(string Name, string KeyPath, PolicyFormat Format, string ExeName);

public static class BrowserPolicies
{
    public static readonly IReadOnlyList<BrowserPolicy> All =
    [
        new("Chrome", @"SOFTWARE\Policies\Google\Chrome\URLBlocklist", PolicyFormat.Chromium, "chrome.exe"),
        new("Edge", @"SOFTWARE\Policies\Microsoft\Edge\URLBlocklist", PolicyFormat.Chromium, "msedge.exe"),
        new("Brave", @"SOFTWARE\Policies\BraveSoftware\Brave\URLBlocklist", PolicyFormat.Chromium, "brave.exe"),
        new("Chromium", @"SOFTWARE\Policies\Chromium\URLBlocklist", PolicyFormat.Chromium, "chromium.exe"),
        new("Firefox", @"SOFTWARE\Policies\Mozilla\Firefox\WebsiteFilter\Block", PolicyFormat.Firefox, "firefox.exe"),
    ];

    /// <summary>
    /// The block-list entries that block <paramref name="domains"/> and all their subdomains in
    /// <paramref name="browser"/>, and YouTube's Shorts pages if <paramref name="shorts"/>.
    /// </summary>
    /// <remarks>
    /// Browsers check these lists when a page loads. Moving to Shorts from inside YouTube doesn't load a page, so
    /// that is left to the tab guard; these catch Shorts links that are opened or reloaded.
    /// </remarks>
    public static IReadOnlyList<string> Entries(BrowserPolicy browser, IEnumerable<string> domains, bool shorts = false)
    {
        var entries = browser.Format switch
        {
            PolicyFormat.Firefox => domains.Select(d => Domains.IsIpv4(d) ? $"*://{d}/*" : $"*://*.{d}/*").ToList(),
            _ => domains.ToList(),
        };
        if (shorts) entries.Add(browser.Format == PolicyFormat.Firefox ? "*://*.youtube.com/shorts*" : "youtube.com/shorts");
        return entries;
    }

    /// <summary>
    /// Adds this app's entries to a block list that may also hold entries from someone else (an employer's
    /// group policy, say), which are kept in place. Returns the new list and the entries this app now owns:
    /// only those are ever removed again.
    /// </summary>
    public static (IReadOnlyList<string> List, IReadOnlyList<string> Owned) Merge(
        IReadOnlyList<string> existing,
        IReadOnlyCollection<string> previouslyOwned,
        IReadOnlyList<string> desired)
    {
        var foreign = existing.Where(entry => !previouslyOwned.Contains(entry)).Distinct(StringComparer.Ordinal).ToList();
        var added = desired.Where(entry => !foreign.Contains(entry)).Distinct(StringComparer.Ordinal).ToList();
        return (foreign.Concat(added).ToArray(), added);
    }
}
