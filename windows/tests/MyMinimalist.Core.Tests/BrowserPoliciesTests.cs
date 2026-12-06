using MyMinimalist.Core;

namespace MyMinimalist.Core.Tests;

public class BrowserPoliciesTests
{
    private static readonly BrowserPolicy Chrome = BrowserPolicies.All.Single(b => b.Name == "Chrome");
    private static readonly BrowserPolicy Firefox = BrowserPolicies.All.Single(b => b.Name == "Firefox");

    [Fact]
    public void WritesEachBrowsersFormat()
    {
        Assert.Equal(new[] { "facebook.com" }, BrowserPolicies.Entries(Chrome, ["facebook.com"]));
        Assert.Equal(new[] { "*://*.facebook.com/*", "*://10.0.0.1/*" }, BrowserPolicies.Entries(Firefox, ["facebook.com", "10.0.0.1"]));
    }

    [Fact]
    public void BlocksShortsByPath()
    {
        Assert.Equal(new[] { "x.com", "youtube.com/shorts" }, BrowserPolicies.Entries(Chrome, ["x.com"], shorts: true));
        Assert.Equal(new[] { "*://*.youtube.com/shorts*" }, BrowserPolicies.Entries(Firefox, [], shorts: true));
    }

    [Fact]
    public void KeepsSomeoneElsesEntries()
    {
        var (list, owned) = BrowserPolicies.Merge(["corp-blocked.com"], [], ["facebook.com"]);
        Assert.Equal(new[] { "corp-blocked.com", "facebook.com" }, list);
        Assert.Equal(new[] { "facebook.com" }, owned);

        // The block ends: only our entry goes.
        var (after, ownedAfter) = BrowserPolicies.Merge(list, owned, []);
        Assert.Equal(new[] { "corp-blocked.com" }, after);
        Assert.Empty(ownedAfter);
    }

    [Fact]
    public void DoesNotTakeOverAnEntryThatWasAlreadyThere()
    {
        var (list, owned) = BrowserPolicies.Merge(["facebook.com"], [], ["facebook.com", "x.com"]);
        Assert.Equal(new[] { "facebook.com", "x.com" }, list);
        Assert.Equal(new[] { "x.com" }, owned);
        Assert.Equal(new[] { "facebook.com" }, BrowserPolicies.Merge(list, owned, []).List);
    }

    [Fact]
    public void PutsBackEntriesThatWereDeleted()
    {
        var (list, _) = BrowserPolicies.Merge([], ["facebook.com"], ["facebook.com"]);
        Assert.Equal(new[] { "facebook.com" }, list);
    }
}
