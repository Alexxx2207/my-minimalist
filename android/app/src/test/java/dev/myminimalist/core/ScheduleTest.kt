package dev.myminimalist.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.LocalDateTime

class ScheduleTest {

    // 2026-12-07 is a Monday.
    private fun at(day: Int, hour: Int, minute: Int = 0) = LocalDateTime.of(2026, 12, 6 + day, hour, minute)

    private val workHours = Schedule(Schedule.WEEKDAYS, 9 * 60, 17 * 60)
    private val nights = Schedule(setOf(5), 22 * 60, 6 * 60) // Friday 22:00 → Saturday 06:00
    private val allDay = Schedule(setOf(1), 0, 0)

    @Test
    fun sameDayWindow() {
        assertFalse(workHours.isActive(at(1, 8, 59)))
        assertTrue(workHours.isActive(at(1, 9, 0)))
        assertTrue(workHours.isActive(at(1, 16, 59)))
        assertFalse(workHours.isActive(at(1, 17, 0)))
        assertFalse(workHours.isActive(at(6, 12))) // Saturday
    }

    @Test
    fun windowPastMidnightBelongsToItsStartDay() {
        assertTrue(nights.isActive(at(5, 23)))  // Friday night
        assertTrue(nights.isActive(at(6, 5, 59))) // early Saturday
        assertFalse(nights.isActive(at(6, 6)))
        assertFalse(nights.isActive(at(5, 3)))  // early Friday: Thursday isn't selected
    }

    @Test
    fun equalStartAndEndMeansWholeDay() {
        assertTrue(allDay.isActive(at(1, 0)))
        assertTrue(allDay.isActive(at(1, 23, 59)))
        assertFalse(allDay.isActive(at(2, 0)))
    }

    @Test
    fun activeUntilAndNextStart() {
        assertEquals(at(1, 17), workHours.activeUntil(at(1, 10)))
        assertNull(workHours.activeUntil(at(1, 18)))
        assertEquals(at(2, 9), workHours.nextStart(at(1, 18)))
        assertEquals(at(8, 9), workHours.nextStart(at(5, 18))) // Friday evening → next Monday
        assertEquals(at(6, 6), nights.activeUntil(at(5, 23)))
    }

    @Test
    fun backToBackWindowsMerge() {
        val everyDayAllDay = Schedule(Schedule.EVERY_DAY, 0, 0)
        assertNull(everyDayAllDay.activeUntil(at(1, 12))) // never ends within the look-ahead
        val weekdaysAllDay = Schedule(Schedule.WEEKDAYS, 0, 0)
        assertEquals(at(6, 0), weekdaysAllDay.activeUntil(at(1, 12)))
    }
}
