package dev.myminimalist.guard

import android.app.admin.DeviceAdminReceiver
import android.content.ComponentName
import android.content.Context
import android.content.Intent

/**
 * Device admin: Android refuses to uninstall an app while it is an active device admin, and the
 * deactivation screen is closed by the guard while rules exist. In device-owner mode the same receiver
 * applies the stronger policies in [DeviceOwner].
 */
class AdminReceiver : DeviceAdminReceiver() {

    override fun onEnabled(context: Context, intent: Intent) = Enforcer.sync(context)

    override fun onDisableRequested(context: Context, intent: Intent): CharSequence =
        "Your focus rules depend on this. While rules exist, deactivating it is blocked."

    companion object {
        fun component(context: Context) = ComponentName(context, AdminReceiver::class.java)
    }
}
