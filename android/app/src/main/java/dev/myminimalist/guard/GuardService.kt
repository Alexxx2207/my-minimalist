package dev.myminimalist.guard

import android.accessibilityservice.AccessibilityService
import android.app.admin.DevicePolicyManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.database.ContentObserver
import android.media.AudioManager
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.provider.Browser
import android.provider.Settings
import android.util.Log
import android.view.KeyEvent
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityNodeInfo
import android.view.accessibility.AccessibilityWindowInfo
import androidx.core.content.ContextCompat
import dev.myminimalist.core.Domains
import dev.myminimalist.core.Policy
import dev.myminimalist.core.Rule
import dev.myminimalist.core.WebAddress
import dev.myminimalist.core.YouTubeWeb
import dev.myminimalist.data.Prefs
import dev.myminimalist.data.RuleStore
import java.time.Duration
import java.time.LocalDateTime

/**
 * The enforcement engine. Using only the public accessibility API it:
 *  - sends you home when a blocked app comes to the front (including split screen),
 *  - reads the address bar of supported browsers and leaves blocked sites,
 *  - pauses browsers it can't read while website rules are on,
 *  - leaves YouTube Shorts and blocked channels in the YouTube app, and closes other YouTube apps,
 *  - closes the system screens that would stop, reset or uninstall this app while rules exist.
 */
class GuardService : AccessibilityService() {

    private val handler = Handler(Looper.getMainLooper())
    private lateinit var browsers: BrowserCatalog
    private lateinit var tamper: TamperDetector
    private lateinit var youtubeApps: YouTubeApps
    private lateinit var dpm: DevicePolicyManager

    private var policy: Policy? = null
    private var policyAt = 0L
    private var lastActiveSignature: String? = null

    private val lastCheck = HashMap<String, Long>()
    private val pendingChecks = HashSet<String>()
    private val visibleSince = HashMap<String, Long>()
    private val lastBackKick = HashMap<String, Long>()
    private val lastAction = HashMap<String, Long>()
    private val activityClass = HashMap<String, String>()
    private val urlBarCache = HashMap<String, AccessibilityNodeInfo>()

    private var adminActive = false
    private var adminCheckedAt = 0L

    private val systemReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            if (intent.action == Intent.ACTION_USER_PRESENT) Prefs.recordPickup() else onPolicyChanged()
        }
    }

    private val packageReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            browsers.invalidate()
            youtubeApps.invalidate()
        }
    }

    private val clockObserver = object : ContentObserver(handler) {
        override fun onChange(selfChange: Boolean) = onPolicyChanged()
    }

    private val tick = Runnable {
        safely {
            policy = null
            val p = currentPolicy()
            val signature = p.activeRules.joinToString(",") { it.id } + "|" + p.clockTrusted
            if (signature != lastActiveSignature) {
                lastActiveSignature = signature
                Enforcer.sync(this, notifyService = false)
            }
            scanWindows(p)
        }
        scheduleTick()
    }

    override fun onServiceConnected() {
        super.onServiceConnected()
        RuleStore.init(this)
        Prefs.init(this)
        browsers = BrowserCatalog(this)
        tamper = TamperDetector(this)
        youtubeApps = YouTubeApps(this)
        dpm = getSystemService(DevicePolicyManager::class.java)

        val system = IntentFilter().apply {
            addAction(Intent.ACTION_USER_PRESENT)
            addAction(Intent.ACTION_TIME_CHANGED)
            addAction(Intent.ACTION_TIMEZONE_CHANGED)
            addAction(Intent.ACTION_DATE_CHANGED)
        }
        ContextCompat.registerReceiver(this, systemReceiver, system, ContextCompat.RECEIVER_NOT_EXPORTED)
        val packages = IntentFilter().apply {
            addAction(Intent.ACTION_PACKAGE_ADDED)
            addAction(Intent.ACTION_PACKAGE_REMOVED)
            addAction(Intent.ACTION_PACKAGE_REPLACED)
            addDataScheme("package")
        }
        ContextCompat.registerReceiver(this, packageReceiver, packages, ContextCompat.RECEIVER_NOT_EXPORTED)
        contentResolver.registerContentObserver(Settings.Global.getUriFor(Settings.Global.AUTO_TIME), false, clockObserver)
        contentResolver.registerContentObserver(Settings.Global.getUriFor(Settings.Global.AUTO_TIME_ZONE), false, clockObserver)

        instance = this
        Enforcer.sync(this, notifyService = false)
        onPolicyChanged()
    }

    override fun onDestroy() {
        instance = null
        handler.removeCallbacksAndMessages(null)
        runCatching { unregisterReceiver(systemReceiver) }
        runCatching { unregisterReceiver(packageReceiver) }
        runCatching { contentResolver.unregisterContentObserver(clockObserver) }
        super.onDestroy()
    }

    override fun onInterrupt() = Unit

    /** Rules, time or time settings changed: re-check everything on screen now. */
    fun onPolicyChanged() {
        handler.post {
            policy = null
            safely { scanWindows(currentPolicy()) }
            scheduleTick()
        }
    }

    fun openNotifications() {
        performGlobalAction(GLOBAL_ACTION_NOTIFICATIONS)
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) {
        if (event == null) return
        safely { handle(event) }
    }

    private fun handle(event: AccessibilityEvent) {
        val p = currentPolicy()
        if (!p.protectionActive) return
        val pkg = event.packageName?.toString()
        when (event.eventType) {
            AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED -> {
                if (pkg != null) {
                    rememberActivity(pkg, event.className?.toString())
                    if (pkg != packageName) {
                        val rule = p.ruleBlockingPackage(pkg)
                        if (rule != null && isShowing(pkg)) {
                            blockApp(pkg, rule, p)
                            return
                        }
                    }
                }
                scanWindows(p)
            }
            AccessibilityEvent.TYPE_WINDOWS_CHANGED -> scanWindows(p)
            else -> if (pkg != null && isWatched(pkg, p)) scheduleCheck(pkg)
        }
    }

    // ---- scanning ------------------------------------------------------------------------------

    private fun currentPolicy(): Policy {
        val now = SystemClock.elapsedRealtime()
        policy?.let { if (now - policyAt < POLICY_TTL_MS) return it }
        return RuleStore.policy(this).also {
            policy = it
            policyAt = now
        }
    }

    private fun isWatched(pkg: String, p: Policy): Boolean =
        (p.watchesBrowsers && browsers.classify(pkg) == BrowserCatalog.Kind.SUPPORTED) ||
            (p.youtube.isActive && (pkg == YouTubeScreen.APP || youtubeApps.isOtherClient(pkg))) ||
            (p.protectionActive && tamper.isSettingsLike(pkg))

    /** Visible app windows (all of them in split screen), as (root node, window title). */
    private fun appRoots(): List<Pair<AccessibilityNodeInfo, CharSequence?>> {
        val out = ArrayList<Pair<AccessibilityNodeInfo, CharSequence?>>()
        val all = try {
            windows
        } catch (e: Exception) {
            emptyList<AccessibilityWindowInfo>()
        }
        for (w in all) {
            if (w.type != AccessibilityWindowInfo.TYPE_APPLICATION) continue
            val root = w.root ?: continue
            out += root to w.title
        }
        if (out.isEmpty()) rootInActiveWindow?.let { out += it to null }
        return out
    }

    private fun isShowing(pkg: String): Boolean = appRoots().any { it.first.packageName?.toString() == pkg }

    private fun scanWindows(p: Policy) {
        if (!p.protectionActive) return
        val now = SystemClock.uptimeMillis()
        val visible = HashSet<String>()
        var acted = false
        for ((root, title) in appRoots()) {
            val pkg = root.packageName?.toString() ?: continue
            visible += pkg
            if (!acted) {
                lastCheck[pkg] = now
                acted = evaluate(p, pkg, root, title)
            }
        }
        visibleSince.keys.retainAll(visible)
        for (pkg in visible) visibleSince.putIfAbsent(pkg, now)
    }

    private fun scheduleCheck(pkg: String) {
        val now = SystemClock.uptimeMillis()
        val wait = CHECK_INTERVAL_MS - (now - (lastCheck[pkg] ?: 0L))
        if (wait <= 0) {
            checkPackage(pkg)
        } else if (pendingChecks.add(pkg)) {
            handler.postDelayed({
                pendingChecks.remove(pkg)
                safely { checkPackage(pkg) }
            }, wait)
        }
    }

    private fun checkPackage(pkg: String) {
        lastCheck[pkg] = SystemClock.uptimeMillis()
        val p = currentPolicy()
        for ((root, title) in appRoots()) {
            if (root.packageName?.toString() == pkg) {
                evaluate(p, pkg, root, title)
                return
            }
        }
    }

    /** Returns true if it acted on this window. */
    private fun evaluate(p: Policy, pkg: String, root: AccessibilityNodeInfo, title: CharSequence?): Boolean {
        if (pkg == packageName) return false

        p.ruleBlockingPackage(pkg)?.let {
            blockApp(pkg, it, p)
            return true
        }

        if (p.youtube.isActive) {
            if (pkg == YouTubeScreen.APP) {
                YouTubeScreen.inspect(root, p.youtube)?.let { verdict ->
                    leaveYouTube(verdict)
                    return true
                }
            } else if (youtubeApps.isOtherClient(pkg)) {
                leaveApp(BlockMessages.otherYouTubeApp(this, pkg))
                return true
            }
        }

        if (p.watchesBrowsers) {
            when (browsers.classify(pkg)) {
                BrowserCatalog.Kind.SUPPORTED -> {
                    if (Browsers.isStandaloneWebApp(activityClass[pkg])) {
                        leaveApp(BlockMessages.webApp())
                        return true
                    }
                    val address = addressIn(pkg, root)
                    if (address != null) {
                        p.ruleBlockingHost(address.host)?.let { rule ->
                            leaveSite(pkg, address.host, BlockMessages.site(this, address.host, rule, p), p)
                            return true
                        }
                        YouTubeWeb.verdict(address, p.youtube)?.let { hit ->
                            leaveSite(pkg, "youtube:${hit.key}", BlockMessages.youtube(hit), p)
                            return true
                        }
                    }
                }
                BrowserCatalog.Kind.UNSUPPORTED -> {
                    leaveApp(BlockMessages.otherBrowser(this, pkg))
                    return true
                }
                BrowserCatalog.Kind.NOT_BROWSER -> Unit
            }
        }

        if (p.protectionActive && tamper.isSettingsLike(pkg) &&
            tamper.isTampering(pkg, root, title, activityClass[pkg], isAdminActive())
        ) {
            leaveApp(BlockMessages.tamper())
            return true
        }
        return false
    }

    private fun addressIn(browser: String, root: AccessibilityNodeInfo): WebAddress? {
        urlBarCache[browser]?.let { cached ->
            if (cached.refresh() && cached.windowId == root.windowId && cached.isVisibleToUser && Browsers.isUrlBar(cached)) {
                return Browsers.addressFromUrlBar(cached)
            }
            urlBarCache.remove(browser)
        }
        val scan = Browsers.scan(root, resources.displayMetrics.heightPixels)
        scan.urlBar?.let {
            urlBarCache[browser] = it
            return Browsers.addressFromUrlBar(it)
        }
        return scan.fallback
    }

    private fun rememberActivity(pkg: String, cls: String?) {
        if (cls == null || !cls.contains('.')) return
        if (cls.startsWith("android.widget.") || cls.startsWith("android.view.") || cls.startsWith("android.app.")) return
        activityClass[pkg] = cls
    }

    private fun isAdminActive(): Boolean {
        val now = SystemClock.elapsedRealtime()
        if (now - adminCheckedAt > 5_000) {
            adminActive = dpm.isAdminActive(AdminReceiver.component(this))
            adminCheckedAt = now
        }
        return adminActive
    }

    // ---- actions -------------------------------------------------------------------------------

    private fun blockApp(pkg: String, rule: Rule, p: Policy) {
        performGlobalAction(GLOBAL_ACTION_HOME)
        showBlock(BlockMessages.app(this, pkg, rule, p))
    }

    private fun leaveApp(message: BlockMessage) {
        performGlobalAction(GLOBAL_ACTION_HOME)
        showBlock(message)
    }

    /**
     * Leaves a blocked page. If you navigated to it inside the browser, "back" returns to where you were;
     * a custom tab inside another app is closed by "back" too. If the browser just opened on it (a restored
     * tab), going back would only minimise the browser and leave the tab waiting, so the browser is sent to
     * a neutral page instead.
     */
    private fun leaveSite(browser: String, site: String, message: BlockMessage, p: Policy) {
        if (recently("site:$browser:$site", 800)) return
        val now = SystemClock.uptimeMillis()
        val since = visibleSince[browser]
        val settled = since != null && now - since > 2_000
        val kickedRecently = now - (lastBackKick[browser] ?: 0L) < 6_000
        if (Browsers.isCustomTab(activityClass[browser])) {
            performGlobalAction(GLOBAL_ACTION_BACK)
        } else if (settled && !kickedRecently) {
            lastBackKick[browser] = now
            performGlobalAction(GLOBAL_ACTION_BACK)
        } else {
            redirect(browser, p)
        }
        showBlock(message)
    }

    /**
     * Leaves a Short or a blocked channel: pauses playback (so it doesn't carry on in picture-in-picture or in
     * the background) and steps back out of it inside YouTube, so YouTube doesn't reopen right on it. "Back"
     * shrinks a video into the mini player, which shows no channel name, so the mini player is closed too.
     * Then home.
     */
    private fun leaveYouTube(verdict: YouTubeScreen.Verdict) {
        if (recently("youtube:${verdict.hit.key}", 2_000)) return
        pauseMedia()
        performGlobalAction(GLOBAL_ACTION_BACK)
        handler.postDelayed({ safely { finishLeavingYouTube(verdict, attemptsLeft = 4) } }, 300)
    }

    private fun finishLeavingYouTube(verdict: YouTubeScreen.Verdict, attemptsLeft: Int) {
        if (verdict.closePlayer && !closeMiniPlayer() && attemptsLeft > 1) {
            handler.postDelayed({ safely { finishLeavingYouTube(verdict, attemptsLeft - 1) } }, 200)
            return
        }
        performGlobalAction(GLOBAL_ACTION_HOME)
        showBlock(BlockMessages.youtube(verdict.hit))
    }

    private fun closeMiniPlayer(): Boolean =
        appRoots().any { (root, _) -> root.packageName?.toString() == YouTubeScreen.APP && YouTubeScreen.closeMiniPlayer(root) }

    private fun pauseMedia() {
        val audio = getSystemService(AudioManager::class.java) ?: return
        if (!audio.isMusicActive) return
        val now = SystemClock.uptimeMillis()
        audio.dispatchMediaKeyEvent(KeyEvent(now, now, KeyEvent.ACTION_DOWN, KeyEvent.KEYCODE_MEDIA_PAUSE, 0))
        audio.dispatchMediaKeyEvent(KeyEvent(now, now, KeyEvent.ACTION_UP, KeyEvent.KEYCODE_MEDIA_PAUSE, 0))
    }

    private fun redirect(browser: String, p: Policy) {
        val safe = SAFE_PAGES.firstOrNull { url -> Domains.hostOf(url)?.let(p::ruleBlockingHost) == null }
        if (safe == null) {
            performGlobalAction(GLOBAL_ACTION_HOME)
            return
        }
        val intent = Intent(Intent.ACTION_VIEW, Uri.parse(safe))
            .setPackage(browser)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            .putExtra(Browser.EXTRA_APPLICATION_ID, packageName)
            .putExtra(Browser.EXTRA_CREATE_NEW_TAB, false)
        try {
            startActivity(intent)
        } catch (e: Exception) {
            performGlobalAction(GLOBAL_ACTION_HOME)
        }
    }

    private fun showBlock(message: BlockMessage) {
        if (recently("screen:${message.key}", 1_500)) return
        handler.postDelayed({
            safely { startActivity(BlockActivity.intent(this, message)) }
        }, 300)
    }

    private fun recently(key: String, windowMs: Long): Boolean {
        val now = SystemClock.uptimeMillis()
        val last = lastAction[key]
        if (last != null && now - last < windowMs) return true
        lastAction[key] = now
        return false
    }

    // ---- timing --------------------------------------------------------------------------------

    /** Re-check exactly when a schedule starts or ends, and at least once a minute while rules exist. */
    private fun scheduleTick() {
        handler.removeCallbacks(tick)
        val p = currentPolicy()
        if (!p.protectionActive) return
        val untilNext = p.nextTransition()
            ?.let { Duration.between(LocalDateTime.now(), it).toMillis() + 1_000 }
            ?: Long.MAX_VALUE
        handler.postDelayed(tick, untilNext.coerceIn(1_000, 60_000))
    }

    private inline fun safely(block: () -> Unit) {
        try {
            block()
        } catch (t: Throwable) {
            // Never let one odd window crash the service: Android turns off crashing accessibility services.
            Log.w(TAG, "guard check failed", t)
        }
    }

    companion object {
        private const val TAG = "GuardService"
        private const val CHECK_INTERVAL_MS = 300L
        private const val POLICY_TTL_MS = 1_000L
        private val SAFE_PAGES = listOf("https://www.google.com/", "https://duckduckgo.com/", "https://www.wikipedia.org/")

        @Volatile
        var instance: GuardService? = null
            private set
    }
}
