package dev.myminimalist

import android.app.Application
import android.database.ContentObserver
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import dev.myminimalist.data.Prefs
import dev.myminimalist.data.RuleStore
import dev.myminimalist.guard.Enforcer
import dev.myminimalist.guard.SelfHeal

class MinimalistApp : Application() {

    override fun onCreate() {
        super.onCreate()
        RuleStore.init(this)
        Prefs.init(this)

        // If the guard gets switched off (e.g. over adb) and self-heal is granted, switch it straight back on.
        // The home screen keeps this process alive most of the time.
        contentResolver.registerContentObserver(
            Settings.Secure.getUriFor(Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES),
            false,
            object : ContentObserver(Handler(Looper.getMainLooper())) {
                override fun onChange(selfChange: Boolean) {
                    if (RuleStore.policy(this@MinimalistApp).protectionActive) runCatching { SelfHeal.ensureGuardEnabled(this@MinimalistApp) }
                }
            },
        )
        Enforcer.sync(this)
    }
}
