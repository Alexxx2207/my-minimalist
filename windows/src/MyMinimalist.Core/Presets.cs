namespace MyMinimalist.Core;

/// <summary>
/// A ready-made group of a site's domains. <see cref="Hosts"/> are extra host names written to the hosts file
/// while any of the preset's domains is blocked: the hosts file has no wildcards, so it can't cover every
/// subdomain the way browser policies do.
/// </summary>
public sealed record Preset(string Name, IReadOnlyList<string> Domains, IReadOnlyList<string> Hosts);

public static class Presets
{
    public static readonly IReadOnlyList<Preset> All =
    [
        new("Facebook",
            ["facebook.com", "fb.com", "fb.me", "fb.watch"],
            ["mbasic.facebook.com", "l.facebook.com", "lm.facebook.com", "business.facebook.com",
             "graph.facebook.com", "edge-chat.facebook.com", "upload.facebook.com"]),
        new("Instagram",
            ["instagram.com", "instagr.am", "ig.me"],
            ["i.instagram.com", "l.instagram.com", "graph.instagram.com"]),
        new("Messenger",
            ["messenger.com", "m.me"],
            ["edge-chat.messenger.com"]),
        new("LinkedIn",
            ["linkedin.com", "lnkd.in"],
            []),
        new("X / Twitter",
            ["x.com", "twitter.com", "t.co"],
            ["api.x.com", "api.twitter.com", "pro.x.com", "tweetdeck.twitter.com"]),
        new("TikTok",
            ["tiktok.com"],
            ["vm.tiktok.com", "vt.tiktok.com", "us.tiktok.com"]),
        new("YouTube",
            ["youtube.com", "youtu.be"],
            ["music.youtube.com", "gaming.youtube.com", "studio.youtube.com", "tv.youtube.com"]),
        new("Reddit",
            ["reddit.com", "redd.it"],
            ["np.reddit.com", "i.reddit.com", "sh.reddit.com", "oauth.reddit.com", "gql.reddit.com",
             "gateway.reddit.com", "out.reddit.com", "v.redd.it", "i.redd.it", "preview.redd.it"]),
        new("Threads",
            ["threads.net", "threads.com"],
            []),
        new("Snapchat",
            ["snapchat.com"],
            ["accounts.snapchat.com", "story.snapchat.com"]),
        new("Pinterest",
            ["pinterest.com", "pin.it"],
            PinterestCountries()),
    ];

    private static string[] PinterestCountries() =>
        new[] { "uk", "de", "fr", "es", "it", "nl", "br", "jp", "in", "ca", "au", "at", "ch", "cz", "dk", "fi",
                "ie", "mx", "nz", "pl", "pt", "ru", "se", "ar", "cl", "co", "kr", "ph", "id" }
            .Select(country => country + ".pinterest.com")
            .ToArray();
}
