package dev.myminimalist.core

import java.time.LocalDateTime
import java.time.LocalTime

enum class RuleKind { LIFETIME, SCHEDULE }

/**
 * A daily time window.
 *
 * [days] holds ISO day numbers (1 = Monday … 7 = Sunday) on which the window *starts*.
 * When [endMinute] <= [startMinute] the window runs past midnight into the next day;
 * when they are equal the window lasts exactly 24 hours (00:00–00:00 = the whole day).
 */
data class Schedule(
    val days: Set<Int>,
    val startMinute: Int,
    val endMinute: Int,
) {
    init {
        require(startMinute in 0 until MINUTES_PER_DAY) { "startMinute out of range" }
        require(endMinute in 0 until MINUTES_PER_DAY) { "endMinute out of range" }
        require(days.all { it in 1..7 }) { "days must be ISO day numbers" }
    }

    private val crossesMidnight: Boolean get() = endMinute <= startMinute

    fun isActive(at: LocalDateTime): Boolean {
        val minute = at.hour * 60 + at.minute
        val today = at.dayOfWeek.value
        val yesterday = at.dayOfWeek.minus(1).value
        return if (crossesMidnight) {
            (today in days && minute >= startMinute) || (yesterday in days && minute < endMinute)
        } else {
            today in days && minute >= startMinute && minute < endMinute
        }
    }

    /** Sorted instants after [from] (looking ~9 days ahead) where this schedule may switch on or off. */
    fun boundariesAfter(from: LocalDateTime): List<LocalDateTime> {
        val out = ArrayList<LocalDateTime>()
        val firstDate = from.toLocalDate().minusDays(1)
        for (offset in 0L..9L) {
            val date = firstDate.plusDays(offset)
            if (date.dayOfWeek.value !in days) continue
            val start = date.atTime(timeOf(startMinute))
            val end = if (crossesMidnight) {
                date.plusDays(1).atTime(timeOf(endMinute))
            } else {
                date.atTime(timeOf(endMinute))
            }
            if (start.isAfter(from)) out += start
            if (end.isAfter(from)) out += end
        }
        out.sort()
        return out
    }

    /** When the window running at [from] ends (back-to-back windows merged); null if inactive or never ending. */
    fun activeUntil(from: LocalDateTime): LocalDateTime? {
        if (!isActive(from)) return null
        return boundariesAfter(from).firstOrNull { !isActive(it) }
    }

    /** When the next window starts; null if one is running right now or the schedule has no days. */
    fun nextStart(from: LocalDateTime): LocalDateTime? {
        if (isActive(from)) return null
        return boundariesAfter(from).firstOrNull { isActive(it) }
    }

    companion object {
        const val MINUTES_PER_DAY = 24 * 60
        val WEEKDAYS = setOf(1, 2, 3, 4, 5)
        val EVERY_DAY = (1..7).toSet()

        fun timeOf(minute: Int): LocalTime = LocalTime.of(minute / 60, minute % 60)
    }
}

/**
 * One blocking rule. A rule blocks every website in [domains] (and their subdomains)
 * and every app in [packages], either forever ([RuleKind.LIFETIME]) or during [schedule].
 */
data class Rule(
    val id: String,
    val name: String,
    val kind: RuleKind,
    val schedule: Schedule?,
    val domains: Set<String>,
    val packages: Set<String>,
    val createdAt: Long,
) {
    init {
        require(kind != RuleKind.SCHEDULE || schedule != null) { "a scheduled rule needs a schedule" }
    }

    val isEmpty: Boolean get() = domains.isEmpty() && packages.isEmpty()
}
