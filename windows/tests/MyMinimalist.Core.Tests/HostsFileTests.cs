using MyMinimalist.Core;

namespace MyMinimalist.Core.Tests;

public class HostsFileTests
{
    private const string Stock =
        "# Copyright (c) 1993-2009 Microsoft Corp.\r\n" +
        "#\r\n" +
        "# localhost name resolution is handled within DNS itself.\r\n" +
        "#\t127.0.0.1       localhost\r\n" +
        "192.168.1.5 nas.home\r\n";

    private static string Block(string existing, params string[] domains) =>
        HostsFile.Merge(existing, HostsFile.HostnamesFor(domains), domains);

    [Fact]
    public void ListsSitesWithTheirCommonSubdomains()
    {
        var names = HostsFile.HostnamesFor(["reddit.com", "10.0.0.1"]);
        Assert.Contains("reddit.com", names);
        Assert.Contains("www.reddit.com", names);
        Assert.Contains("m.reddit.com", names);
        Assert.Contains("old.reddit.com", names);    // common subdomain
        Assert.Contains("oauth.reddit.com", names);  // from the Reddit preset
        Assert.DoesNotContain("10.0.0.1", names);    // the hosts file can't block an address
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
    }

    [Fact]
    public void PutsItsSectionFirstAndKeepsTheRest()
    {
        var merged = Block(Stock, "facebook.com");
        Assert.StartsWith(HostsFile.Begin + "\r\n0.0.0.0 app.facebook.com\r\n:: app.facebook.com\r\n", merged);
        Assert.Contains("0.0.0.0 www.facebook.com\r\n", merged);
        Assert.EndsWith(HostsFile.End + "\r\n" + Stock, merged);
    }

    [Fact]
    public void IsIdempotent()
    {
        var once = Block(Stock, "facebook.com", "x.com");
        Assert.Equal(once, Block(once, "facebook.com", "x.com"));
    }

    [Fact]
    public void RemovingEveryBlockRestoresTheFile()
    {
        var blocked = Block(Stock, "facebook.com");
        Assert.Equal(Stock, Block(blocked));
    }

    [Fact]
    public void LeavesAFileWithoutBlocksUntouched()
    {
        const string unixEndings = "127.0.0.1 localhost\n";
        Assert.Same(unixEndings, HostsFile.Merge(unixEndings, [], []));
    }

    [Fact]
    public void ReplacesTheSectionWhenBlocksChange()
    {
        var merged = Block(Block(Stock, "facebook.com"), "x.com");
        Assert.DoesNotContain("facebook.com", merged);
        Assert.Contains("0.0.0.0 x.com\r\n", merged);
        Assert.Equal(2, merged.Split(HostsFile.Begin).Length); // exactly one section
    }

    [Fact]
    public void SwitchesOffOtherEntriesForBlockedNamesUntilTheBlockEnds()
    {
        var withOverride = Stock + "157.240.1.35 www.facebook.com # fast\r\n" + "127.0.0.1 m.facebook.com\r\n";
        var blocked = Block(withOverride, "facebook.com");
        Assert.Contains(HostsFile.OffPrefix + "157.240.1.35 www.facebook.com # fast\r\n", blocked);
        Assert.Contains("\r\n127.0.0.1 m.facebook.com\r\n", blocked); // already sends it nowhere: left alone
        Assert.Contains("192.168.1.5 nas.home\r\n", blocked);
        Assert.Equal(withOverride, Block(blocked));
    }

    [Fact]
    public void KeepsForeignLinesThatEndUpInsideItsSection()
    {
        var blocked = Block(Stock, "x.com");
        var tampered = blocked.Replace(HostsFile.End + "\r\n", "1.2.3.4 printer.local\r\n" + HostsFile.End + "\r\n");
        var healed = Block(tampered, "x.com");
        Assert.Contains("1.2.3.4 printer.local\r\n", healed);
        Assert.StartsWith(HostsFile.Begin, healed);
    }

    [Fact]
    public void SurvivesAMissingEndMarker()
    {
        var blocked = Block(Stock, "x.com");
        var broken = blocked.Replace(HostsFile.End + "\r\n", "");
        Assert.Equal(blocked, Block(broken, "x.com"));
    }
}
