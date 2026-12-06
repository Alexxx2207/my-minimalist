package dev.myminimalist.guard

import android.Manifest
import android.content.ComponentName
import android.content.Context
import android.content.pm.PackageManager
import android.provider.Settings

/**
 * Optional, granted once over USB with
 * `adb shell pm grant dev.myminimalist android.permission.WRITE_SECURE_SETTINGS`.
 * With it the app switches its own guard back on if anything turns it off, and can make the screen grey.
 */
object SelfHeal {

    private const val DALTONIZER_ENABLED = "accessibility_display_daltonizer_enabled"
    private const val DALTONIZER = "accessibility_display_daltonizer"
    private const val MONOCHROME = 0

    fun isGranted(context: Context): Boolean =
        context.checkSelfPermission(Manifest.permission.WRITE_SECURE_SETTINGS) == PackageManager.PERMISSION_GRANTED

    fun isGuardEnabled(context: Context): Boolean {
        val expected = ComponentName(context, GuardService::class.java)
        val enabled = Settings.Secure.getString(context.contentResolver, Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES)
            ?: return false
        return enabled.split(':').any { ComponentName.unflattenFromString(it) == expected }
    }

    fun ensureGuardEnabled(context: Context) {
        if (!isGranted(context) || isGuardEnabled(context)) return
        val resolver = context.contentResolver
        val me = ComponentName(context, GuardService::class.java).flattenToString()
        val current = Settings.Secure.getString(resolver, Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES).orEmpty()
        val updated = (current.split(':').filter { it.isNotBlank() } + me).distinct().joinToString(":")
        Settings.Secure.putString(resolver, Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES, updated)
        Settings.Secure.putInt(resolver, Settings.Secure.ACCESSIBILITY_ENABLED, 1)
    }

    fun isGrayscale(context: Context): Boolean =
        Settings.Secure.getInt(context.contentResolver, DALTONIZER_ENABLED, 0) == 1 &&
            Settings.Secure.getInt(context.contentResolver, DALTONIZER, -1) == MONOCHROME

    fun setGrayscale(context: Context, on: Boolean): Boolean {
        if (!isGranted(context)) return false
        val resolver = context.contentResolver
        if (on) Settings.Secure.putInt(resolver, DALTONIZER, MONOCHROME)
        Settings.Secure.putInt(resolver, DALTONIZER_ENABLED, if (on) 1 else 0)
        return true
    }
}
