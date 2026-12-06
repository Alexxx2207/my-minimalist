namespace MyMinimalist.Core;

/// <summary>
/// What is blocked at a given moment. Pure logic, no Windows dependencies.
/// </summary>
/// <remarks>
/// <paramref name="clockTrusted"/> is false when the clock was changed by hand and hasn't matched network time since.
/// The clock could then have been moved to dodge a schedule, so every scheduled rule is treated as active ("fail closed").
/// </remarks>
public sealed class Policy
{
    public Policy(IReadOnlyList<Rule> rules, DateTime now, bool clockTrusted)
    {
        Rules = rules;
        Now = now;
        ClockTrusted = clockTrusted;
        // Lifetime rules first, so messages give the stronger reason.
        ActiveRules = rules.Where(IsActive).OrderBy(r => r.Kind != RuleKind.Lifetime).ToArray();
        BlockedDomains = ActiveRules.SelectMany(r => r.Domains).Distinct(StringComparer.Ordinal).ToArray();
        BlockedChannels = ActiveRules.SelectMany(r => r.Channels)
            .DistinctBy(channel => YouTube.Key(channel) ?? channel, StringComparer.Ordinal)
            .ToArray();
        RuleBlockingShorts = ActiveRules.FirstOrDefault(r => r.BlockShorts);
    }

    public IReadOnlyList<Rule> Rules { get; }

    public DateTime Now { get; }

    public bool ClockTrusted { get; }

    public IReadOnlyList<Rule> ActiveRules { get; }

    public IReadOnlyList<string> BlockedDomains { get; }

    /// <summary>YouTube channels blocked right now: one entry per channel.</summary>
    public IReadOnlyList<string> BlockedChannels { get; }

    public bool HasActiveChannelRules => BlockedChannels.Count > 0;

    /// <summary>The active rule blocking YouTube Shorts, if any.</summary>
    public Rule? RuleBlockingShorts { get; }

    public bool BlocksShorts => RuleBlockingShorts is not null;

    /// <summary>Something in a browser is blocked right now: a site, YouTube Shorts or a YouTube channel.</summary>
    public bool HasActiveWebRules => BlockedDomains.Count > 0 || BlocksShorts || HasActiveChannelRules;

    /// <summary>
    /// Tamper protection (stopping the service, uninstalling…) is on whenever any rule exists. Rules can only be
    /// removed while they are not running, lifetime rules never, so a block can't be dodged by switching the
    /// service off just before it starts.
    /// </summary>
    public bool ProtectionActive => Rules.Count > 0;

    public bool IsActive(Rule rule) => rule.Kind switch
    {
        RuleKind.Lifetime => true,
        _ => !ClockTrusted || rule.Schedule is null || rule.Schedule.IsActive(Now),
    };

    /// <summary>A locked rule can't be deleted or loosened, only tightened.</summary>
    public bool IsLocked(Rule rule) => IsActive(rule);

    public Rule? RuleBlockingHost(string host) =>
        ActiveRules.FirstOrDefault(rule => rule.Domains.Any(domain => Domains.Matches(host, domain)));

    /// <summary>
    /// The active rule blocking a YouTube channel, given what YouTube calls it: its name, its @handle, or both
    /// (nulls are ignored). Null if none does.
    /// </summary>
    public Rule? RuleBlockingChannel(params string?[] shown)
    {
        var keys = shown.Select(YouTube.Key).OfType<string>().ToHashSet(StringComparer.Ordinal);
        if (keys.Count == 0) return null;
        return ActiveRules.FirstOrDefault(rule =>
            rule.Channels.Any(channel => YouTube.Key(channel) is { } key && keys.Contains(key)));
    }

    /// <summary>When <paramref name="rule"/> stops blocking: null for lifetime rules, inactive rules, or while the clock is untrusted.</summary>
    public DateTime? ActiveUntil(Rule rule) =>
        rule.Kind == RuleKind.Schedule && ClockTrusted ? rule.Schedule?.ActiveUntil(Now) : null;

    /// <summary>The next moment any schedule switches on or off, to re-check enforcement exactly then.</summary>
    public DateTime? NextTransition()
    {
        DateTime? next = null;
        foreach (var rule in Rules)
        {
            if (rule.Schedule is null) continue;
            var boundaries = rule.Schedule.BoundariesAfter(Now);
            if (boundaries.Count > 0 && (next is null || boundaries[0] < next)) next = boundaries[0];
        }
        return next;
    }

    public bool CanDelete(Rule rule) => !IsLocked(rule);

    /// <summary>
    /// A locked rule may only be tightened: same kind and schedule, no site or channel removed, and Shorts stay
    /// blocked if they were. Adding sites or channels, blocking Shorts, or renaming, is fine.
    /// </summary>
    public bool CanReplace(Rule old, Rule replacement)
    {
        if (replacement.Id != old.Id) return false;
        if (!IsLocked(old)) return true;
        return replacement.Kind == old.Kind &&
            EqualityComparer<Schedule?>.Default.Equals(replacement.Schedule, old.Schedule) &&
            old.Domains.All(domain => replacement.Domains.Contains(domain)) &&
            (!old.BlockShorts || replacement.BlockShorts) &&
            old.Channels.All(channel => replacement.Channels.Any(kept => YouTube.Same(channel, kept) || channel == kept));
    }
}
