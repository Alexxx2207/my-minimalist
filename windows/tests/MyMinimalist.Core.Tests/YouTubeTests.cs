using MyMinimalist.Core;

namespace MyMinimalist.Core.Tests;

public class YouTubeTests
{
    [Theory]
    [InlineData("@MrBeast", "mrbeast")]
    [InlineData("Mr Beast", "mrbeast")]
    [InlineData("Café Olé", "cafeole")]
    [InlineData("@x", null)]
    [InlineData("  ", null)]
    public void KeyIgnoresCaseSpacingAndAccents(string raw, string? key)
    {
        Assert.Equal(key, YouTube.Key(raw));
    }

    [Theory]
    [InlineData("@RickAstleyYT", "@RickAstleyYT")]
    [InlineData("  Rick   Astley ", "Rick Astley")]
    [InlineData("https://www.youtube.com/@RickAstleyYT/videos", "@RickAstleyYT")]
    [InlineData("m.youtube.com/@RickAstleyYT", "@RickAstleyYT")]
    [InlineData("https://www.youtube.com/c/SomeName", "SomeName")]
    [InlineData("youtube.com/user/OldName?x=1", "OldName")]
    [InlineData("https://www.youtube.com/@%D0%9A%D0%BE%D1%82", "@Кот")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", null)]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", null)]
    [InlineData("https://www.youtube.com/channel/UCuAXFkgsw1L7xaCfnd5JJOw", null)]
    [InlineData("!", null)]
    public void ParseInputAcceptsNamesHandlesAndChannelLinks(string input, string? expected)
    {
        Assert.Equal(expected, YouTube.ParseInput(input));
    }

    [Fact]
    public void ParseInputIsStableOnItsOwnOutput()
    {
        foreach (var input in new[] { "@RickAstleyYT", "Rick Astley", "youtube.com/c/SomeName" })
        {
            var once = YouTube.ParseInput(input);
            Assert.Equal(once, YouTube.ParseInput(once));
        }
    }

    [Theory]
    [InlineData("youtube.com/@rickastleyyt", "@rickastleyyt")]
    [InlineData("https://www.youtube.com/@RickAstleyYT/videos", "@rickastleyyt")]
    [InlineData("m.youtube.com/c/somename/about", "somename")]
    [InlineData("youtube.com/user/oldname", "oldname")]
    [InlineData("youtube.com/watch?v=dQw4w9WgXcQ", null)]
    [InlineData("youtube.com/", null)]
    [InlineData("youtube.com/c/", null)]
    [InlineData("example.com/@someone", null)]
    public void OnPageFindsChannelPages(string shown, string? expected)
    {
        Assert.Equal(expected, YouTube.OnPage(Domains.Parse(shown)!.Value));
    }

    [Theory]
    [InlineData("youtube.com/shorts/aB3_-x9Zq0w", true)]
    [InlineData("https://www.youtube.com/shorts/aB3_-x9Zq0w?feature=share", true)]
    [InlineData("m.youtube.com/shorts/aB3_-x9Zq0w", true)]
    [InlineData("youtube.com/shorts", true)]
    [InlineData("youtube.com/shorts/", true)]
    [InlineData("youtube.com/shortsfan", false)]
    [InlineData("youtube.com/@RickAstleyYT/shorts", false)]
    [InlineData("youtube.com/watch?v=dQw4w9WgXcQ", false)]
    [InlineData("example.com/shorts/abc", false)]
    public void IsShortsMatchesTheShortsPlayer(string shown, bool expected)
    {
        Assert.Equal(expected, YouTube.IsShorts(Domains.Parse(shown)!.Value));
    }

    [Theory]
    [InlineData("youtube.com/watch?v=dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?list=PL1&v=dQw4w9WgXcQ&t=42s", "dQw4w9WgXcQ")]
    [InlineData("m.youtube.com/watch?v=dQw4w9WgXcQ#comments", "dQw4w9WgXcQ")]
    [InlineData("youtube.com/shorts/aB3_-x9Zq0w", "aB3_-x9Zq0w")]
    [InlineData("youtube.com/live/dQw4w9WgXcQ?si=abc", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("youtu.be/dQw4w9WgXcQ?si=abc", "dQw4w9WgXcQ")]
    [InlineData("music.youtube.com/watch?v=dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("youtube.com/watch?v=tooShort", null)]
    [InlineData("youtube.com/watch?v=dQw4w9WgXc…", null)]
    [InlineData("youtube.com/@RickAstleyYT", null)]
    [InlineData("example.com/watch?v=dQw4w9WgXcQ", null)]
    [InlineData("how to watch youtube", null)]
    public void VideoIdKeepsTheIdsCase(string shown, string? expected)
    {
        Assert.Equal(expected, YouTube.VideoId(shown));
    }

    private static readonly Rule Channels = new(
        id: "yt",
        name: "Channels",
        kind: RuleKind.Lifetime,
        schedule: null,
        domains: [],
        createdAt: 0,
        channels: ["@RickAstleyYT", "Some Channel"]);

    [Fact]
    public void ChannelOnlyRuleIsNotEmpty()
    {
        Assert.False(Channels.IsEmpty);
        Assert.True((Channels with { Channels = [] }).IsEmpty);
    }

    [Fact]
    public void RuleKeepsOneEntryPerChannel()
    {
        var rule = Channels with { Channels = ["Some Channel", "@somechannel", "@RickAstleyYT"] };
        Assert.Equal(2, rule.Channels.Count);
    }

    [Fact]
    public void PolicyMatchesChannelsByNameOrHandle()
    {
        var p = new Policy([Channels], new DateTime(2026, 12, 7, 12, 0, 0), clockTrusted: true);
        Assert.True(p.HasActiveWebRules);
        Assert.Empty(p.BlockedDomains);
        Assert.Equal(2, p.BlockedChannels.Count);
        Assert.Equal(Channels, p.RuleBlockingChannel("@rickastleyyt"));
        Assert.Equal(Channels, p.RuleBlockingChannel("Rick Astley", "@RickAstleyYT"));
        Assert.Equal(Channels, p.RuleBlockingChannel("SOME CHANNEL", null));
        Assert.Null(p.RuleBlockingChannel("Rick Astley", "@SomeoneElse"));
        Assert.Null(p.RuleBlockingChannel(null, null));
        Assert.Null(p.RuleBlockingHost("youtube.com")); // the rest of YouTube keeps working
    }

    [Fact]
    public void ScheduledChannelsBlockOnlyInsideTheirWindow()
    {
        var evenings = new Rule("ev", "Evenings", RuleKind.Schedule, new Schedule(Schedule.EveryDay, 20 * 60, 23 * 60), [], 0, ["@RickAstleyYT"]);
        Assert.Null(new Policy([evenings], new DateTime(2026, 12, 7, 12, 0, 0), true).RuleBlockingChannel("@RickAstleyYT"));
        Assert.Equal(evenings, new Policy([evenings], new DateTime(2026, 12, 7, 21, 0, 0), true).RuleBlockingChannel("@RickAstleyYT"));
    }

    [Fact]
    public void LockedRulesCanGainChannelsButNotLoseThem()
    {
        var p = new Policy([Channels], new DateTime(2026, 12, 7, 12, 0, 0), clockTrusted: true);
        Assert.True(p.CanReplace(Channels, Channels with { Channels = [.. Channels.Channels, "@another"] }));
        Assert.True(p.CanReplace(Channels, Channels with { Channels = ["@rickastleyyt", "somechannel"] })); // same channels, respelled
        Assert.False(p.CanReplace(Channels, Channels with { Channels = ["@RickAstleyYT"] }));
    }

    private static readonly Rule ShortsOnly = new(
        id: "shorts",
        name: "No Shorts",
        kind: RuleKind.Schedule,
        schedule: new Schedule(Schedule.Weekdays, 9 * 60, 17 * 60),
        domains: [],
        createdAt: 0,
        blockShorts: true);

    [Fact]
    public void ShortsBlockOnlyWhileTheRuleIsOn()
    {
        Assert.False(ShortsOnly.IsEmpty);
        var during = new Policy([ShortsOnly], new DateTime(2026, 12, 7, 12, 0, 0), clockTrusted: true);
        Assert.Equal(ShortsOnly, during.RuleBlockingShorts);
        Assert.True(during.HasActiveWebRules);
        Assert.Null(during.RuleBlockingHost("youtube.com"));

        var after = new Policy([ShortsOnly], new DateTime(2026, 12, 7, 19, 0, 0), clockTrusted: true);
        Assert.False(after.BlocksShorts);
        Assert.False(after.HasActiveWebRules);
    }

    [Fact]
    public void LockedRulesCanStartBlockingShortsButNotStop()
    {
        var p = new Policy([ShortsOnly, Channels], new DateTime(2026, 12, 7, 12, 0, 0), clockTrusted: true);
        Assert.False(p.CanReplace(ShortsOnly, ShortsOnly with { BlockShorts = false, Domains = ["x.com"] }));
        Assert.True(p.CanReplace(Channels, Channels with { BlockShorts = true }));

        var evening = new Policy([ShortsOnly], new DateTime(2026, 12, 7, 19, 0, 0), clockTrusted: true);
        Assert.True(evening.CanReplace(ShortsOnly, ShortsOnly with { BlockShorts = false, Domains = ["x.com"] }));
    }

    [Fact]
    public void ShortsSurviveJson()
    {
        Assert.Equal(ShortsOnly, Assert.Single(RuleJson.Decode(RuleJson.Encode([ShortsOnly]))));
        Assert.DoesNotContain("\"shorts\"", RuleJson.Encode([Channels]));
    }

    [Fact]
    public void ChannelsSurviveJson()
    {
        var back = RuleJson.Decode(RuleJson.Encode([Channels]));
        Assert.Equal(Channels, Assert.Single(back));

        var withoutChannels = Channels with { Channels = [], Domains = ["x.com"] };
        Assert.DoesNotContain("\"channels\"", RuleJson.Encode([withoutChannels]));
    }
}
