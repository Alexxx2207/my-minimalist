using MyMinimalist.Core;

namespace MyMinimalist.Core.Tests;

public class DomainsTests
{
    [Fact]
    public void ReadsWhatBrowsersShow()
    {
        Assert.Equal("facebook.com", Domains.HostOf("facebook.com"));
        Assert.Equal("m.facebook.com", Domains.HostOf("m.facebook.com/home.php?x=1"));
        Assert.Equal("www.instagram.com", Domains.HostOf("https://www.instagram.com/explore/"));
        Assert.Equal("linkedin.com", Domains.HostOf("  LinkedIn.com  "));
        Assert.Equal("x.com", Domains.HostOf("http://user@x.com:8080/home"));
        Assert.Equal("reddit.com", Domains.HostOf("view-source:https://reddit.com/"));
        Assert.Equal("facebook.com", Domains.HostOf("facebook.com…"));
        Assert.Equal("xn--bcher-kva.de", Domains.HostOf("bücher.de"));
    }

    [Fact]
    public void KeepsThePath()
    {
        Assert.Equal(new WebAddress("m.youtube.com", "/shorts/abc"), Domains.Parse("m.youtube.com/shorts/abc?x=1"));
        Assert.Equal(new WebAddress("youtube.com", "/"), Domains.Parse("https://youtube.com"));
    }

    [Fact]
    public void IgnoresNonAddresses()
    {
        Assert.Null(Domains.HostOf("facebook"));
        Assert.Null(Domains.HostOf("how to quit facebook.com"));
        Assert.Null(Domains.HostOf("chrome://newtab"));
        Assert.Null(Domains.HostOf("edge://settings"));
        Assert.Null(Domains.HostOf("about:blank"));
        Assert.Null(Domains.HostOf("file:///C:/Users/me/a.html"));
        Assert.Null(Domains.HostOf("1.5"));
        Assert.Null(Domains.HostOf(""));
        Assert.Null(Domains.HostOf(null));
    }

    [Fact]
    public void MatchesSubdomainsOnly()
    {
        Assert.True(Domains.Matches("facebook.com", "facebook.com"));
        Assert.True(Domains.Matches("m.facebook.com", "facebook.com"));
        Assert.True(Domains.Matches("web.facebook.com", "facebook.com"));
        Assert.False(Domains.Matches("notfacebook.com", "facebook.com"));
        Assert.False(Domains.Matches("facebook.com.evil.io", "facebook.com"));
    }

    [Fact]
    public void NormalisesUserEntries()
    {
        Assert.Equal("facebook.com", Domains.NormalizeEntry("https://www.Facebook.com/foo"));
        Assert.Equal("news.ycombinator.com", Domains.NormalizeEntry("news.ycombinator.com"));
        Assert.Equal("192.168.1.20", Domains.NormalizeEntry("192.168.1.20"));
        Assert.Null(Domains.NormalizeEntry("not a site"));
    }

    [Fact]
    public void RecognisesIpv4()
    {
        Assert.True(Domains.IsIpv4("10.0.0.1"));
        Assert.False(Domains.IsIpv4("10.0.0.256"));
        Assert.False(Domains.IsIpv4("a.b.c.d"));
    }
}
