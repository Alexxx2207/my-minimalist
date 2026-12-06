package dev.myminimalist.launcher

import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.OnBackPressedCallback
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import dev.myminimalist.settings.SettingsActivity
import dev.myminimalist.ui.MinimalTheme

/** The home screen. Set it as the default home app so every press of "home" lands here. */
class LauncherActivity : ComponentActivity() {

    private lateinit var model: LauncherModel

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge(
            statusBarStyle = SystemBarStyle.dark(Color.TRANSPARENT),
            navigationBarStyle = SystemBarStyle.dark(Color.TRANSPARENT),
        )
        model = LauncherModel(this)
        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() = model.back()
        })
        setContent {
            MinimalTheme {
                LauncherScreen(
                    model = model,
                    openSettings = { startActivity(Intent(this, SettingsActivity::class.java)) },
                )
            }
        }
    }

    override fun onResume() {
        super.onResume()
        model.refresh()
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        model.goHome()
    }

    override fun onDestroy() {
        model.dispose()
        super.onDestroy()
    }
}
