using MyMinimalist.Core;

namespace MyMinimalist.Core.Tests;

public class PolicyTests
{
    private static readonly DateTime MondayNoon = new(2026, 12, 7, 12, 0, 0);
    private static readonly DateTime MondayEvening = new(2026, 12, 7, 19, 0, 0);

    private static readonly Rule Work = new(
        id: "work",
        name: "Work",
        kind: RuleKind.Schedule,
        schedule: new Schedule(Schedule.Weekdays, 9 * 60, 17 * 60),
        domains: ["facebook.com", "linkedin.com"],
        createdAt: 0);

    private static readonly Rule Forever = new(
        id: "forever",
        name: "Never again",
        kind: RuleKind.Lifetime,
        schedule: null,
        domains: ["instagram.com"],
        createdAt: 0);

    [Fact]
    public void ScheduledRuleBlocksOnlyInsideItsWindow()
    {
        var during = new Policy([Work], MondayNoon, clockTrusted: true);
        Assert.Contains("facebook.com", during.BlockedDomains);
        Assert.Equal(Work, during.RuleBlockingHost("m.facebook.com"));

        var after = new Policy([Work], MondayEvening, clockTrusted: true);
        Assert.Empty(after.BlockedDomains);
        Assert.Null(after.RuleBlockingHost("facebook.com"));
        Assert.True(after.ProtectionActive); // the rule still exists, so the service stays protected
    }

    [Fact]
    public void LifetimeRuleAlwaysBlocksAndIsAlwaysLocked()
    {
        var p = new Policy([Forever], MondayEvening, clockTrusted: true);
        Assert.Equal(Forever, p.RuleBlockingHost("www.instagram.com"));
        Assert.False(p.CanDelete(Forever));
        Assert.Null(p.ActiveUntil(Forever));
    }

    [Fact]
    public void UntrustedClockEnforcesEverySchedule()
    {
        var p = new Policy([Work], MondayEvening, clockTrusted: false);
        Assert.Contains("linkedin.com", p.BlockedDomains);
        Assert.False(p.CanDelete(Work));
        Assert.Null(p.ActiveUntil(Work));
    }

    [Fact]
    public void LockedRulesCanOnlyBeTightened()
    {
        var p = new Policy([Work, Forever], MondayNoon, clockTrusted: true);
        Assert.False(p.CanDelete(Work));
        Assert.True(p.CanReplace(Work, Work with { Domains = [.. Work.Domains, "x.com"] }));
        Assert.True(p.CanReplace(Work, Work with { Name = "Deep work" }));
        Assert.False(p.CanReplace(Work, Work with { Domains = ["facebook.com"] }));
        Assert.False(p.CanReplace(Work, Work with { Schedule = new Schedule(Schedule.Weekdays, 9 * 60, 10 * 60) }));
        Assert.False(p.CanReplace(Forever, Forever with { Kind = RuleKind.Schedule, Schedule = Work.Schedule }));
        Assert.False(p.CanReplace(Work, Work with { Id = "other" }));
    }

    [Fact]
    public void InactiveRulesAreFreelyEditable()
    {
        var p = new Policy([Work], MondayEvening, clockTrusted: true);
        Assert.True(p.CanDelete(Work));
        Assert.True(p.CanReplace(Work, Work with { Domains = ["a.com"] }));
    }

    [Fact]
    public void LifetimeRulesComeFirst()
    {
        var p = new Policy([Work, Forever], MondayNoon, clockTrusted: true);
        Assert.Equal(new[] { Forever, Work }, p.ActiveRules);
    }

    [Fact]
    public void NextTransitionIsTheNearestBoundary()
    {
        var p = new Policy([Work], MondayEvening, clockTrusted: true);
        Assert.Equal(new DateTime(2026, 12, 8, 9, 0, 0), p.NextTransition());
        Assert.Null(new Policy([Forever], MondayEvening, clockTrusted: true).NextTransition());
    }

    [Fact]
    public void RulesCompareByValueWhateverTheSiteOrder()
    {
        Assert.Equal(Work, Work with { Domains = ["linkedin.com", "facebook.com", "linkedin.com"] });
        Assert.NotEqual(Work, Work with { Domains = ["facebook.com"] });
    }

    [Fact]
    public void RulesSurviveSerialisation()
    {
        List<Rule> rules = [Work, Forever];
        Assert.Equal(rules, RuleJson.Decode(RuleJson.Encode(rules)));
    }

    [Fact]
    public void BadJsonIsAFormatException()
    {
        Assert.Throws<FormatException>(() => RuleJson.Decode("""[{"id":"x","kind":"SOMETIMES","domains":[]}]"""));
        Assert.Throws<FormatException>(() => RuleJson.Decode("""[{"id":"x","kind":"SCHEDULE","domains":[]}]"""));
        Assert.Throws<FormatException>(() => RuleJson.Decode("""[{"id":"x","kind":"SCHEDULE","domains":[],"schedule":{"days":[9],"start":0,"end":0}}]"""));
    }
}
