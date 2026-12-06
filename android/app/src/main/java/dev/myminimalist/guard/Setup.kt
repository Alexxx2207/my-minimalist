package dev.myminimalist.guard

import android.app.admin.DevicePolicyManager
import android.app.role.RoleManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.PowerManager
import android.provider.Settings
import dev.myminimalist.data.ClockGuard

/** Everything the setup checklist shows, plus the intents that fix each item. */
data class SetupStatus(
    val guardEnabled: Boolean,
    val guardRunning: Boolean,
    val adminActive: Boolean,
    val defaultHome: Boolean,
    val batteryUnrestricted: Boolean,
    val autoTime: Boolean,
    val deviceOwner: Boolean,
    val selfHeal: Boolean,
)

object Setup {

    fun status(context: Context): SetupStatus = SetupStatus(
        guardEnabled = SelfHeal.isGuardEnabled(context),
        guardRunning = GuardService.instance != null,
        adminActive = context.getSystemService(DevicePolicyManager::class.java)
            .isAdminActive(AdminReceiver.component(context)),
        defaultHome = isDefaultHome(context),
        batteryUnrestricted = context.getSystemService(PowerManager::class.java)
            .isIgnoringBatteryOptimizations(context.packageName),
        autoTime = ClockGuard.isTrusted(context),
        deviceOwner = DeviceOwner.isActive(context),
        selfHeal = SelfHeal.isGranted(context),
    )

    fun isDefaultHome(context: Context): Boolean {
        if (Build.VERSION.SDK_INT >= 29) {
            val roles = context.getSystemService(RoleManager::class.java)
            if (roles != null && roles.isRoleAvailable(RoleManager.ROLE_HOME)) return roles.isRoleHeld(RoleManager.ROLE_HOME)
        }
        val home = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME)
        val resolved = context.packageManager.resolveActivity(home, PackageManager.MATCH_DEFAULT_ONLY)
        return resolved?.activityInfo?.packageName == context.packageName
    }

    fun accessibilityIntent() = Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)

    /** App info, where "Allow restricted settings" lives on Android 13+ for sideloaded apps. */
    fun appInfoIntent(context: Context) =
        Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:${context.packageName}"))

    fun adminIntent(context: Context) = Intent(DevicePolicyManager.ACTION_ADD_DEVICE_ADMIN)
        .putExtra(DevicePolicyManager.EXTRA_DEVICE_ADMIN, AdminReceiver.component(context))
        .putExtra(
            DevicePolicyManager.EXTRA_ADD_EXPLANATION,
            "Stops this app from being uninstalled while you have focus rules.",
        )

    fun homeIntent(context: Context): Intent {
        if (Build.VERSION.SDK_INT >= 29) {
            val roles = context.getSystemService(RoleManager::class.java)
            if (roles != null && roles.isRoleAvailable(RoleManager.ROLE_HOME)) {
                return roles.createRequestRoleIntent(RoleManager.ROLE_HOME)
            }
        }
        return Intent(Settings.ACTION_HOME_SETTINGS)
    }

    @Suppress("BatteryLife")
    fun batteryIntent(context: Context) =
        Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:${context.packageName}"))

    fun dateIntent() = Intent(Settings.ACTION_DATE_SETTINGS)

    fun deviceOwnerCommand(context: Context) =
        "adb shell dpm set-device-owner ${context.packageName}/.guard.AdminReceiver"

    fun selfHealCommand(context: Context) =
        "adb shell pm grant ${context.packageName} android.permission.WRITE_SECURE_SETTINGS"
}
