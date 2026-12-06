package dev.myminimalist.launcher

import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.LauncherApps
import android.net.Uri
import android.os.Process
import android.os.UserHandle
import android.os.UserManager
import android.provider.Settings
import android.telecom.TelecomManager

/** One launchable activity, possibly in a work profile. */
data class AppEntry(
    val label: String,
    val packageName: String,
    val component: ComponentName,
    val user: UserHandle,
    val userSerial: Long,
    val isWork: Boolean,
) {
    val key: String get() = "${component.flattenToString()}#$userSerial"
}

class AppsRepository(private val context: Context) {

    private val launcherApps = context.getSystemService(LauncherApps::class.java)
    private val userManager = context.getSystemService(UserManager::class.java)

    fun load(): List<AppEntry> {
        val me = Process.myUserHandle()
        val out = ArrayList<AppEntry>()
        for (user in launcherApps.profiles) {
            val serial = userManager.getSerialNumberForUser(user)
            val activities = runCatching { launcherApps.getActivityList(null, user) }.getOrNull() ?: continue
            for (activity in activities) {
                val pkg = activity.applicationInfo.packageName
                if (pkg == context.packageName && user == me) continue
                out += AppEntry(
                    label = activity.label?.toString()?.trim().orEmpty().ifEmpty { pkg },
                    packageName = pkg,
                    component = activity.componentName,
                    user = user,
                    userSerial = serial,
                    isWork = user != me,
                )
            }
        }
        return out.sortedWith(compareBy(String.CASE_INSENSITIVE_ORDER) { it.label })
    }

    fun start(app: AppEntry) {
        launcherApps.startMainActivity(app.component, app.user, null, null)
    }

    fun openAppInfo(app: AppEntry) {
        if (app.isWork) {
            launcherApps.startAppDetailsActivity(app.component, app.user, null, null)
        } else {
            context.startActivity(
                Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:${app.packageName}"))
                    .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK),
            )
        }
    }

    fun register(onChange: () -> Unit): LauncherApps.Callback {
        val callback = object : LauncherApps.Callback() {
            override fun onPackageRemoved(packageName: String?, user: UserHandle?) = onChange()
            override fun onPackageAdded(packageName: String?, user: UserHandle?) = onChange()
            override fun onPackageChanged(packageName: String?, user: UserHandle?) = onChange()
            override fun onPackagesAvailable(packageNames: Array<out String>?, user: UserHandle?, replacing: Boolean) = onChange()
            override fun onPackagesUnavailable(packageNames: Array<out String>?, user: UserHandle?, replacing: Boolean) = onChange()
        }
        launcherApps.registerCallback(callback)
        return callback
    }

    fun unregister(callback: LauncherApps.Callback) = launcherApps.unregisterCallback(callback)

    companion object {
        /** Apps that must never be blocked: this app, system settings and the phone/emergency dialer. */
        fun unblockable(context: Context): Set<String> {
            val dialer = runCatching { context.getSystemService(TelecomManager::class.java).defaultDialerPackage }.getOrNull()
            return setOfNotNull(
                context.packageName,
                dialer,
                "com.android.settings",
                "com.android.phone",
                "com.android.dialer",
                "com.google.android.dialer",
                "com.samsung.android.dialer",
                "com.android.emergency",
            )
        }
    }
}
