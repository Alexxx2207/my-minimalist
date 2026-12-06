package dev.myminimalist.guard

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent

/** Boot, app update, clock changes and schedule boundaries all lead to a full re-sync. */
class SystemEventsReceiver : BroadcastReceiver() {

    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action in ACTIONS) Enforcer.sync(context)
    }

    private companion object {
        val ACTIONS = setOf(
            Intent.ACTION_BOOT_COMPLETED,
            Intent.ACTION_MY_PACKAGE_REPLACED,
            Intent.ACTION_TIME_CHANGED,
            Intent.ACTION_TIMEZONE_CHANGED,
            Enforcer.ACTION_TRANSITION,
        )
    }
}
