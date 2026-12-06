package dev.myminimalist.guard

import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Rect
import android.net.Uri
import android.os.Build
import android.view.accessibility.AccessibilityNodeInfo
import dev.myminimalist.core.Domains
import dev.myminimalist.core.WebAddress

/** Browsers whose address bar the guard knows how to read. */
object Browsers {

    val SUPPORTED: Map<String, String> = linkedMapOf(
        "com.android.chrome" to "Chrome",
        "com.chrome.beta" to "Chrome Beta",
        "com.chrome.dev" to "Chrome Dev",
        "com.chrome.canary" to "Chrome Canary",
        "org.mozilla.firefox" to "Firefox",
        "org.mozilla.firefox_beta" to "Firefox Beta",
        "org.mozilla.fenix" to "Firefox Nightly",
        "org.mozilla.focus" to "Firefox Focus",
        "org.mozilla.klar" to "Firefox Klar",
        "com.sec.android.app.sbrowser" to "Samsung Internet",
        "com.sec.android.app.sbrowser.beta" to "Samsung Internet Beta",
        "com.microsoft.emmx" to "Microsoft Edge",
        "com.microsoft.emmx.beta" to "Edge Beta",
        "com.opera.browser" to "Opera",
        "com.opera.browser.beta" to "Opera Beta",
        "com.opera.mini.native" to "Opera Mini",
        "com.opera.gx" to "Opera GX",
        "com.brave.browser" to "Brave",
        "com.brave.browser_beta" to "Brave Beta",
        "com.duckduckgo.mobile.android" to "DuckDuckGo",
        "com.vivaldi.browser" to "Vivaldi",
        "com.kiwibrowser.browser" to "Kiwi",
        "com.ecosia.android" to "Ecosia",
        "com.yandex.browser" to "Yandex",
        "com.mi.globalbrowser" to "Mi Browser",
        "com.UCMobile.intl" to "UC Browser",
        "org.torproject.torbrowser" to "Tor Browser",
    )

    /** The headline list shown to the user. */
    val HEADLINE = listOf("Chrome", "Firefox", "Samsung Internet", "Edge", "Opera", "Brave", "DuckDuckGo", "Vivaldi")

    /** Apps that accept web links but are not browsers in the usual sense (blocking them would break the phone). */
    val NOT_BROWSERS = setOf(
        "android",
        "com.google.android.googlequicksearchbox", // Google app / Assistant
    )

    /**
     * Address-bar view ids across browsers (the part after ":id/"). Matching on the name alone means
     * Chrome Beta/Dev and other Chromium builds work even if their resource package differs.
     */
    private val URL_BAR_IDS = setOf(
        "url_bar",                        // Chrome, Edge, Brave, Vivaldi, Kiwi, Ecosia (Chromium)
        "url_field",                      // Opera, Opera Mini
        "location_bar_edit_text",         // Samsung Internet
        "url_bar_text",                   // Samsung Internet (newer)
        "mozac_browser_toolbar_url_view", // Firefox, Focus, Tor (Android Components)
        "display_url",                    // Firefox Focus
        "omnibarTextInput",               // DuckDuckGo
        "addressbarEdit",                 // Opera GX
        "bro_omnibar_address_title_text", // Yandex
        "url",                            // Mi Browser and others
        "address_bar_edit_text",
        "search_box_text",
    )

    private val URLISH_ID_HINTS = listOf("url", "address", "omnibar", "omnibox", "location")

    /** Chromium activities for installed web apps (PWAs): they have no address bar to read. */
    fun isStandaloneWebApp(activityClass: String?): Boolean {
        if (activityClass == null) return false
        return activityClass.contains("WebappActivity") || activityClass.contains("WebApkActivity")
    }

    /**
     * Custom tabs: a browser page opened inside another app (e.g. a link tapped in a mail app).
     * "Back" closes them and returns to that app, which is exactly what a block should do.
     */
    fun isCustomTab(activityClass: String?): Boolean {
        if (activityClass == null) return false
        return activityClass.contains("CustomTab") || activityClass.contains("ExternalAppBrowser")
    }

    /** Result of walking a browser window: its address bar if found, else a best-effort address. */
    class Scan(val urlBar: AccessibilityNodeInfo?, val fallback: WebAddress?)

    /** Address shown by an address-bar node; null while the user is typing (judge pages once opened). */
    fun addressFromUrlBar(node: AccessibilityNodeInfo): WebAddress? {
        if (node.isFocused) return null
        return Domains.parse(node.text) ?: Domains.parse(node.contentDescription)
    }

    fun isUrlBar(node: AccessibilityNodeInfo): Boolean =
        node.viewIdResourceName?.substringAfter(":id/") in URL_BAR_IDS

    /**
     * Walks a browser window looking for its address bar, never descending into the web page itself
     * (links or text inside a page must never trigger a block).
     */
    fun scan(root: AccessibilityNodeInfo, screenHeight: Int): Scan {
        var fallback: WebAddress? = null
        var toolbarText: WebAddress? = null
        val bounds = Rect()
        val stack = ArrayDeque<Pair<AccessibilityNodeInfo, Int>>()
        stack.addLast(root to 0)
        var visited = 0
        while (stack.isNotEmpty() && visited < 700) {
            val (node, depth) = stack.removeLast()
            visited++
            val cls = node.className?.toString()
            if (cls == "android.webkit.WebView") continue // page content

            val id = node.viewIdResourceName?.substringAfter(":id/")
            if (id != null && id in URL_BAR_IDS && node.isVisibleToUser) {
                return Scan(node, null)
            }
            if (!node.isFocused) {
                if (fallback == null) {
                    val urlishId = id != null && URLISH_ID_HINTS.any { id.contains(it, ignoreCase = true) }
                    if (urlishId || cls == "android.widget.EditText") fallback = Domains.parse(node.text)
                }
                if (toolbarText == null && id == null && node.text != null && screenHeight > 0) {
                    // Compose-based toolbars have no view ids: accept web addresses shown in the
                    // top or bottom strip of the screen, where browsers put their toolbar.
                    node.getBoundsInScreen(bounds)
                    val inToolbarStrip = bounds.bottom <= screenHeight * 0.16 || bounds.top >= screenHeight * 0.86
                    if (inToolbarStrip) toolbarText = Domains.parse(node.text)
                }
            }
            if (depth < 45) {
                for (i in node.childCount - 1 downTo 0) {
                    node.getChild(i)?.let { stack.addLast(it to depth + 1) }
                }
            }
        }
        return Scan(null, fallback ?: toolbarText)
    }
}

/** Sorts packages into supported browsers, other browsers (which can't be checked) and everything else. */
class BrowserCatalog(private val context: Context) {

    enum class Kind { SUPPORTED, UNSUPPORTED, NOT_BROWSER }

    @Volatile
    private var linkHandlers: Set<String>? = null

    fun invalidate() {
        linkHandlers = null
    }

    fun classify(pkg: String): Kind = when {
        pkg in Browsers.SUPPORTED -> Kind.SUPPORTED
        pkg == context.packageName -> Kind.NOT_BROWSER
        pkg in handlers() -> Kind.UNSUPPORTED
        else -> Kind.NOT_BROWSER
    }

    private fun handlers(): Set<String> = linkHandlers ?: load().also { linkHandlers = it }

    private fun load(): Set<String> {
        val pm = context.packageManager
        val intent = Intent(Intent.ACTION_VIEW, Uri.parse("http://example.com/"))
            .addCategory(Intent.CATEGORY_BROWSABLE)
        val infos = if (Build.VERSION.SDK_INT >= 33) {
            pm.queryIntentActivities(intent, PackageManager.ResolveInfoFlags.of(PackageManager.MATCH_ALL.toLong()))
        } else {
            @Suppress("DEPRECATION")
            pm.queryIntentActivities(intent, PackageManager.MATCH_ALL)
        }
        return infos.mapNotNullTo(HashSet()) { it.activityInfo?.packageName } - Browsers.NOT_BROWSERS
    }
}
