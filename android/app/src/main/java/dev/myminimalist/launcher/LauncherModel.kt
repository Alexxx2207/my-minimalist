package dev.myminimalist.launcher

import android.content.Context
import android.os.SystemClock
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import dev.myminimalist.core.Policy
import dev.myminimalist.data.Prefs
import dev.myminimalist.data.RuleStore
import dev.myminimalist.guard.Enforcer
import dev.myminimalist.guard.SelfHeal
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.MainScope
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDateTime

class LauncherModel(context: Context) {

    private val context = context.applicationContext
    private val repo = AppsRepository(this.context)
    private val scope = MainScope()
    private val callback = repo.register { reload() }
    private var lastSync = 0L

    var apps by mutableStateOf(emptyList<AppEntry>()); private set
    var now by mutableStateOf(LocalDateTime.now())
    var policy by mutableStateOf(RuleStore.policy(this.context)); private set
    var guardEnabled by mutableStateOf(true); private set

    var drawerOpen by mutableStateOf(false); private set
    var query by mutableStateOf("")
    var menuApp by mutableStateOf<AppEntry?>(null)
    var pauseApp by mutableStateOf<AppEntry?>(null)
    var notice by mutableStateOf<String?>(null)

    init {
        reload()
    }

    fun refresh() {
        now = LocalDateTime.now()
        refreshPolicy()
        guardEnabled = SelfHeal.isGuardEnabled(context)
        Prefs.refreshPickups()
        val t = SystemClock.elapsedRealtime()
        if (t - lastSync > 60_000) {
            lastSync = t
            Enforcer.sync(context)
        }
    }

    fun refreshPolicy() {
        policy = RuleStore.policy(context)
    }

    fun reload() {
        scope.launch {
            apps = withContext(Dispatchers.Default) { repo.load() }
        }
    }

    fun isBlocked(app: AppEntry, p: Policy = policy) = app.packageName in p.blockedPackages

    fun openDrawer() {
        query = ""
        drawerOpen = true
    }

    fun closeDrawer() {
        drawerOpen = false
        query = ""
    }

    /** Back steps out of whatever is open; on the home page it does nothing. */
    fun back() {
        when {
            pauseApp != null -> pauseApp = null
            menuApp != null -> menuApp = null
            drawerOpen -> closeDrawer()
        }
    }

    fun goHome() {
        pauseApp = null
        menuApp = null
        closeDrawer()
    }

    fun launch(app: AppEntry) {
        refreshPolicy()
        when {
            isBlocked(app) -> notice = "${app.label} is blocked right now."
            app.packageName in Prefs.pauseApps.value -> pauseApp = app
            else -> start(app)
        }
    }

    fun start(app: AppEntry) {
        pauseApp = null
        runCatching { repo.start(app) }.onFailure { notice = "Couldn't open ${app.label}." }
        closeDrawer()
    }

    fun openAppInfo(app: AppEntry) {
        menuApp = null
        runCatching { repo.openAppInfo(app) }
    }

    fun dispose() {
        repo.unregister(callback)
        scope.cancel()
    }
}
