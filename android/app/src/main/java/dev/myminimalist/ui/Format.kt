package dev.myminimalist.ui

import android.content.Context
import android.content.pm.PackageManager
import android.text.format.DateFormat
import dev.myminimalist.core.Schedule
import java.time.Instant
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.LocalTime
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.time.format.FormatStyle
import java.time.format.TextStyle
import java.util.Locale

object Format {

    private fun timeFormatter(context: Context): DateTimeFormatter =
        DateTimeFormatter.ofPattern(if (DateFormat.is24HourFormat(context)) "HH:mm" else "h:mm a")

    fun clock(context: Context, time: LocalTime): String = time.format(timeFormatter(context))

    fun minute(context: Context, minute: Int): String = clock(context, Schedule.timeOf(minute))

    /** "17:00", "tomorrow 07:00" or "Mon 09:00". */
    fun moment(context: Context, at: LocalDateTime, now: LocalDateTime = LocalDateTime.now()): String {
        val time = clock(context, at.toLocalTime())
        val days = at.toLocalDate().toEpochDay() - now.toLocalDate().toEpochDay()
        return when (days) {
            0L -> time
            1L -> "tomorrow $time"
            else -> "${at.dayOfWeek.getDisplayName(TextStyle.SHORT, Locale.getDefault())} $time"
        }
    }

    fun days(days: Set<Int>): String = when (days) {
        Schedule.EVERY_DAY -> "Every day"
        Schedule.WEEKDAYS -> "Weekdays"
        setOf(6, 7) -> "Weekends"
        emptySet<Int>() -> "No days"
        else -> days.sorted().joinToString(", ") { dayShort(it) }
    }

    fun dayShort(isoDay: Int): String =
        java.time.DayOfWeek.of(isoDay).getDisplayName(TextStyle.SHORT, Locale.getDefault())

    fun schedule(context: Context, s: Schedule): String {
        val window = if (s.startMinute == s.endMinute && s.startMinute == 0) {
            "all day"
        } else {
            "${minute(context, s.startMinute)}–${minute(context, s.endMinute)}"
        }
        return "${days(s.days)} · $window"
    }

    fun date(millis: Long): String =
        Instant.ofEpochMilli(millis).atZone(ZoneId.systemDefault()).toLocalDate()
            .format(DateTimeFormatter.ofLocalizedDate(FormatStyle.MEDIUM))

    fun today(): String = LocalDate.now().format(DateTimeFormatter.ofPattern("EEEE, d MMMM"))

    fun appLabel(context: Context, pkg: String): String = try {
        val pm = context.packageManager
        pm.getApplicationLabel(pm.getApplicationInfo(pkg, 0)).toString()
    } catch (e: PackageManager.NameNotFoundException) {
        pkg
    }
}
