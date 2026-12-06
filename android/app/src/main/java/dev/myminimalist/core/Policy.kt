package dev.myminimalist.core

import java.time.LocalDateTime

/**
 * What is blocked at a given moment. Pure logic, no Android dependencies.
 *
 * @param clockTrusted false when automatic date/time (or time zone) is switched off. The clock could then
 * have been moved to dodge a schedule, so every scheduled rule is treated as active ("fail closed").
 * @param youtube lifetime Shorts and channel blocks; always active once set.
 */
class Policy(
    val rules: List<Rule>,
    val now: LocalDateTime,
    val clockTrusted: Boolean,
    val youtube: YouTubeBlock = YouTubeBlock(),
) {
    /** Active rules, lifetime rules first so messages prefer the stronger reason. */
    val activeRules: List<Rule> = rules.filter { isActive(it) }.sortedBy { it.kind != RuleKind.LIFETIME }

    val blockedPackages: Set<String> = activeRules.flatMapTo(HashSet()) { it.packages }

    val blockedDomains: List<String> = activeRules.flatMap { it.domains }.distinct()

    val hasActiveWebRules: Boolean get() = blockedDomains.isNotEmpty()

    /** Browsers need watching: website rules are running, or YouTube blocks exist (Shorts and channel pages). */
    val watchesBrowsers: Boolean get() = hasActiveWebRules || youtube.isActive

    /**
     * Tamper protection (uninstall, disabling the service, force stop, clearing data…) is on whenever
     * any rule or YouTube block exists. Rules can only be removed while they are not running, lifetime rules
     * and YouTube blocks never, so a restriction can't be bypassed by switching the guard off just before it starts.
     */
    val protectionActive: Boolean get() = rules.isNotEmpty() || youtube.isActive

    fun isActive(rule: Rule): Boolean = when (rule.kind) {
        RuleKind.LIFETIME -> true
        RuleKind.SCHEDULE -> !clockTrusted || rule.schedule!!.isActive(now)
    }

    /** A locked rule cannot be deleted or loosened, only tightened. */
    fun isLocked(rule: Rule): Boolean = isActive(rule)

    fun ruleBlockingPackage(pkg: String): Rule? = activeRules.firstOrNull { pkg in it.packages }

    fun ruleBlockingHost(host: String): Rule? =
        activeRules.firstOrNull { rule -> rule.domains.any { Domains.matches(host, it) } }

    /** When [rule] stops blocking: null for lifetime rules, inactive rules, or while the clock is untrusted. */
    fun activeUntil(rule: Rule): LocalDateTime? =
        if (rule.kind == RuleKind.SCHEDULE && clockTrusted) rule.schedule!!.activeUntil(now) else null

    /** Next moment any schedule switches on or off (to re-check enforcement exactly then). */
    fun nextTransition(): LocalDateTime? =
        rules.mapNotNull { it.schedule?.boundariesAfter(now)?.firstOrNull() }.minOrNull()

    fun canDelete(rule: Rule): Boolean = !isLocked(rule)

    /**
     * A locked rule may only be tightened: same kind and schedule, and nothing removed.
     * Adding more sites/apps or renaming is fine.
     */
    fun canReplace(old: Rule, new: Rule): Boolean {
        if (new.id != old.id) return false
        if (!isLocked(old)) return true
        return new.kind == old.kind &&
            new.schedule == old.schedule &&
            new.domains.containsAll(old.domains) &&
            new.packages.containsAll(old.packages)
    }
}
