package dev.myminimalist.data

import android.content.Context
import android.provider.Settings

/**
 * Schedules are only trusted while the phone sets its own date, time and time zone from the network.
 * With either switched off the clock could be moved to dodge a schedule, so the policy treats every
 * scheduled rule as active until automatic time is switched back on.
 */
object ClockGuard {
    fun isTrusted(context: Context): Boolean {
        val resolver = context.contentResolver
        val autoTime = Settings.Global.getInt(resolver, Settings.Global.AUTO_TIME, 1) == 1
        val autoZone = Settings.Global.getInt(resolver, Settings.Global.AUTO_TIME_ZONE, 1) == 1
        return autoTime && autoZone
    }
}
