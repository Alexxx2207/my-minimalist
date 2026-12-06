package dev.myminimalist.guard

import android.app.admin.DevicePolicyManager
import android.content.Context
import android.os.Build
import android.os.UserManager
import dev.myminimalist.core.Policy
import dev.myminimalist.data.Prefs
import dev.myminimalist.data.RuleStore

/**
 * Optional "maximum protection". Device owner is a standard Android management mode you enable once with
 * `adb shell dpm set-device-owner dev.myminimalist/.guard.AdminReceiver`. While rules exist it:
 *  - blocks safe mode (which would start the phone without this app's guard),
 *  - blocks adding users/guests and work profiles (fresh profiles without the guard),
 *  - forces automatic date & time and locks those settings,
 *  - blocks uninstalling this app,
 *  - hides blocked apps entirely while they are blocked.
 */
object DeviceOwner {

    @Suppress("DEPRECATION") // still the restriction for work profiles on API 35
    private val STRICT_RESTRICTIONS = buildList {
        add(UserManager.DISALLOW_SAFE_BOOT)
        add(UserManager.DISALLOW_ADD_USER)
        add(UserManager.DISALLOW_ADD_MANAGED_PROFILE)
        if (Build.VERSION.SDK_INT >= 28) {
            add(UserManager.DISALLOW_CONFIG_DATE_TIME)
            add(UserManager.DISALLOW_USER_SWITCH)
        }
    }

    fun isActive(context: Context): Boolean =
        dpm(context).isDeviceOwnerApp(context.packageName)

    fun apply(context: Context, policy: Policy) {
        if (!isActive(context)) return
        val dpm = dpm(context)
        val admin = AdminReceiver.component(context)
        val strict = policy.protectionActive

        for (restriction in STRICT_RESTRICTIONS) {
            if (strict) dpm.addUserRestriction(admin, restriction) else dpm.clearUserRestriction(admin, restriction)
        }
        if (strict) {
            if (Build.VERSION.SDK_INT >= 30) {
                dpm.setAutoTimeEnabled(admin, true)
                dpm.setAutoTimeZoneEnabled(admin, true)
            } else {
                @Suppress("DEPRECATION")
                dpm.setAutoTimeRequired(admin, true)
            }
        } else if (Build.VERSION.SDK_INT < 30) {
            @Suppress("DEPRECATION")
            dpm.setAutoTimeRequired(admin, false)
        }
        dpm.setUninstallBlocked(admin, context.packageName, strict)

        val shouldHide = policy.blockedPackages - context.packageName
        val previouslyHidden = Prefs.deviceOwnerHidden
        for (pkg in previouslyHidden - shouldHide) runCatching { dpm.setApplicationHidden(admin, pkg, false) }
        val nowHidden = shouldHide.filterTo(HashSet()) { pkg ->
            runCatching { dpm.setApplicationHidden(admin, pkg, true) }.getOrDefault(false) ||
                runCatching { dpm.isApplicationHidden(admin, pkg) }.getOrDefault(false)
        }
        Prefs.deviceOwnerHidden = nowHidden
    }

    /** Gives up device-owner mode. Only allowed when no rules or YouTube blocks exist; restores everything first. */
    fun release(context: Context): Boolean {
        if (!isActive(context)) return false
        if (RuleStore.policy(context).protectionActive) return false
        val dpm = dpm(context)
        val admin = AdminReceiver.component(context)
        for (pkg in Prefs.deviceOwnerHidden) runCatching { dpm.setApplicationHidden(admin, pkg, false) }
        Prefs.deviceOwnerHidden = emptySet()
        for (restriction in STRICT_RESTRICTIONS) runCatching { dpm.clearUserRestriction(admin, restriction) }
        dpm.setUninstallBlocked(admin, context.packageName, false)
        @Suppress("DEPRECATION")
        dpm.clearDeviceOwnerApp(context.packageName)
        return true
    }

    private fun dpm(context: Context) = context.getSystemService(DevicePolicyManager::class.java)
}
