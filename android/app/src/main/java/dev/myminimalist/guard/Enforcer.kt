package dev.myminimalist.guard

import android.app.AlarmManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.util.Log
import dev.myminimalist.core.Policy
import dev.myminimalist.data.RuleStore
import java.time.ZoneId

/**
 * Brings everything in line with the current rules. Called when rules change, on boot, from the home
 * screen, from a periodic job and at every schedule boundary, so enforcement doesn't depend on any
 * single component staying alive.
 */
object Enforcer {

    const val ACTION_TRANSITION = "dev.myminimalist.action.SCHEDULE_TRANSITION"

    fun sync(context: Context, notifyService: Boolean = true) {
        val app = context.applicationContext
        val policy = RuleStore.policy(app)
        step("device owner") { DeviceOwner.apply(app, policy) }
        if (policy.protectionActive) step("self heal") { SelfHeal.ensureGuardEnabled(app) }
        step("alarm") { scheduleNextTransition(app, policy) }
        step("job") { GuardJob.schedule(app) }
        if (notifyService) GuardService.instance?.onPolicyChanged()
    }

    private fun scheduleNextTransition(context: Context, policy: Policy) {
        val alarms = context.getSystemService(AlarmManager::class.java)
        val intent = Intent(context, SystemEventsReceiver::class.java).setAction(ACTION_TRANSITION)
        val pending = PendingIntent.getBroadcast(
            context, 0, intent, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        val next = policy.nextTransition()
        if (next == null) {
            alarms.cancel(pending)
            return
        }
        val at = next.atZone(ZoneId.systemDefault()).toInstant().toEpochMilli() + 1_000
        alarms.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, at, pending)
    }

    private inline fun step(name: String, block: () -> Unit) {
        try {
            block()
        } catch (t: Throwable) {
            Log.w("Enforcer", "$name failed", t)
        }
    }
}
