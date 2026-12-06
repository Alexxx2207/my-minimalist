package dev.myminimalist.core

import dev.myminimalist.data.RuleJson
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.LocalDateTime

class PolicyTest {

    private val mondayNoon = LocalDateTime.of(2026, 12, 7, 12, 0)
    private val mondayEvening = LocalDateTime.of(2026, 12, 7, 19, 0)

    private val work = Rule(
        id = "work",
        name = "Work",
        kind = RuleKind.SCHEDULE,
        schedule = Schedule(Schedule.WEEKDAYS, 9 * 60, 17 * 60),
        domains = setOf("facebook.com", "linkedin.com"),
        packages = setOf("com.facebook.katana"),
        createdAt = 0,
    )
    private val forever = Rule(
        id = "forever",
        name = "Never again",
        kind = RuleKind.LIFETIME,
        schedule = null,
        domains = setOf("instagram.com"),
        packages = setOf("com.instagram.android"),
        createdAt = 0,
    )

    @Test
    fun scheduledRuleBlocksOnlyInsideItsWindow() {
        val during = Policy(listOf(work), mondayNoon, clockTrusted = true)
        assertTrue("com.facebook.katana" in during.blockedPackages)
        assertEquals(work, during.ruleBlockingHost("m.facebook.com"))

        val after = Policy(listOf(work), mondayEvening, clockTrusted = true)
        assertTrue(after.blockedPackages.isEmpty())
        assertNull(after.ruleBlockingHost("facebook.com"))
        assertTrue(after.protectionActive) // the rule still exists, so the guard stays protected
    }

    @Test
    fun lifetimeRuleAlwaysBlocksAndIsAlwaysLocked() {
        val p = Policy(listOf(forever), mondayEvening, clockTrusted = true)
        assertEquals(forever, p.ruleBlockingPackage("com.instagram.android"))
        assertFalse(p.canDelete(forever))
        assertNull(p.activeUntil(forever))
    }

    @Test
    fun untrustedClockEnforcesEverySchedule() {
        val p = Policy(listOf(work), mondayEvening, clockTrusted = false)
        assertTrue("com.facebook.katana" in p.blockedPackages)
        assertFalse(p.canDelete(work))
    }

    @Test
    fun lockedRulesCanOnlyBeTightened() {
        val p = Policy(listOf(work, forever), mondayNoon, clockTrusted = true)
        assertFalse(p.canDelete(work))
        assertTrue(p.canReplace(work, work.copy(domains = work.domains + "x.com")))
        assertTrue(p.canReplace(work, work.copy(name = "Deep work")))
        assertFalse(p.canReplace(work, work.copy(domains = setOf("facebook.com"))))
        assertFalse(p.canReplace(work, work.copy(packages = emptySet())))
        assertFalse(p.canReplace(work, work.copy(schedule = Schedule(Schedule.WEEKDAYS, 9 * 60, 10 * 60))))
        assertFalse(p.canReplace(forever, forever.copy(kind = RuleKind.SCHEDULE, schedule = work.schedule)))
    }

    @Test
    fun inactiveRulesAreFreelyEditable() {
        val p = Policy(listOf(work), mondayEvening, clockTrusted = true)
        assertTrue(p.canDelete(work))
        assertTrue(p.canReplace(work, work.copy(domains = emptySet(), packages = setOf("a.b"))))
    }

    @Test
    fun nextTransitionIsTheNearestBoundary() {
        val p = Policy(listOf(work), mondayEvening, clockTrusted = true)
        assertEquals(LocalDateTime.of(2026, 12, 8, 9, 0), p.nextTransition())
    }

    @Test
    fun rulesSurviveSerialisation() {
        val rules = listOf(work, forever)
        assertEquals(rules, RuleJson.decode(RuleJson.encode(rules)))
    }
}
