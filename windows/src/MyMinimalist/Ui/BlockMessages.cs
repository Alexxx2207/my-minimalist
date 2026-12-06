using System;
using System.Linq;
using MyMinimalist.Core;

namespace MyMinimalist.Ui;

/// <summary>What the "Not now." screen says.</summary>
internal sealed record BlockMessage(string Title, string Detail);

internal static class BlockMessages
{
    public static string RuleDetail(Rule rule, Policy policy)
    {
        if (rule.Kind == RuleKind.Lifetime)
        {
            return $"Lifetime rule “{rule.Name}”, set on {Format.Date(rule.CreatedAt)}. It stays on for good.";
        }
        if (!policy.ClockTrusted)
        {
            return "The clock was changed by hand, so every schedule is on around the clock until it matches network time again.";
        }
        return policy.ActiveUntil(rule) is DateTime until
            ? $"“{rule.Name}” until {Format.Moment(until, policy.Now)}."
            : $"“{rule.Name}” is on.";
    }

    public static BlockMessage Site(string host, Rule rule, Policy policy) =>
        new($"{Format.Site(host)} is blocked", RuleDetail(rule, policy));

    public static BlockMessage Shorts(Rule rule, Policy policy) =>
        new("YouTube Shorts are blocked", RuleDetail(rule, policy));

    public static BlockMessage Channel(string channel, Rule rule, Policy policy) =>
        new($"{channel} is blocked", RuleDetail(rule, policy));

    /// <summary>The state shown next to a rule in the list.</summary>
    public static string RuleState(Rule rule, Policy policy)
    {
        if (rule.Kind == RuleKind.Lifetime) return "locked for good";
        if (!policy.ClockTrusted) return "on · clock changed";
        if (policy.IsActive(rule))
        {
            return policy.ActiveUntil(rule) is DateTime until ? $"on until {Format.Moment(until, policy.Now)}" : "on";
        }
        return rule.Schedule?.NextStart(policy.Now) is DateTime start ? $"starts {Format.Moment(start, policy.Now)}" : "off";
    }

    public static string RuleTiming(Rule rule) => rule.Schedule is { } schedule
        ? Format.ScheduleText(schedule)
        : $"Lifetime · since {Format.Date(rule.CreatedAt)}";

    /// <summary>The first few sites and YouTube blocks: "facebook.com, YouTube Shorts, @SomeChannel +4".</summary>
    public static string RuleSites(Rule rule)
    {
        var all = rule.Domains
            .Concat(rule.BlockShorts ? new[] { "YouTube Shorts" } : Array.Empty<string>())
            .Concat(rule.Channels)
            .ToList();
        return all.Count switch
        {
            0 => "No sites",
            <= 3 => string.Join(", ", all),
            _ => string.Join(", ", all.Take(3)) + $" +{all.Count - 3}",
        };
    }
}
