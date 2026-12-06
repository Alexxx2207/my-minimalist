package dev.myminimalist.guard

import android.content.Context
import android.graphics.Rect
import android.view.accessibility.AccessibilityNodeInfo
import dev.myminimalist.core.YouTubeBlock
import dev.myminimalist.core.YouTubeHit

/**
 * Reads the YouTube app's screen. Only view ids, bounds and short labels are used; nothing is stored.
 * Calibrated against YouTube 21.47 on Android 13:
 *
 * - Shorts: the Shorts player is a full-screen vertical pager (reel_recycler, reel_watch_player…). The Shorts
 *   shelf in feeds is small, so only the player counts.
 * - Channels: a channel's own subscribe button, avatar and page header carry its name ("Subscribe to X.",
 *   "X, Official Artist Channel 4.56M subscribers"); they show on its videos' watch page and on its channel
 *   page. On the watch page a label that is exactly the name or @handle counts too. Recommended videos
 *   ("Go to channel X") and feed previews never count.
 */
object YouTubeScreen {

    const val APP = "com.google.android.youtube"

    /**
     * The Shorts player's own views. Not every "reel_" view: reel_time_bar is a full-screen layer that stays
     * visible over the watch page and the feeds once Shorts has been opened.
     */
    private val SHORTS_PLAYER_IDS = setOf("reel_recycler", "reel_player_page_container", "reel_watch_player")

    /** The watch page's player: full width there, small when minimised. Feed previews use other ids. */
    private const val WATCH_PLAYER_ID = "watch_player"
    private const val MINI_PLAYER_CLOSE_ID = "$APP:id/modern_miniplayer_close"

    private const val MAX_NODES = 1_500

    /** What to leave, and whether the video then has to be closed in the mini player too. */
    class Verdict(val hit: YouTubeHit, val closePlayer: Boolean)

    fun inspect(root: AccessibilityNodeInfo, block: YouTubeBlock): Verdict? {
        val window = Rect().also(root::getBoundsInScreen)
        if (window.isEmpty) return null
        val bounds = Rect()
        val wantChannels = block.channels.isNotEmpty()
        val labels = ArrayList<CharSequence>()
        var watchPage = false

        val stack = ArrayDeque<Pair<AccessibilityNodeInfo, Int>>()
        stack.addLast(root to 0)
        var visited = 0
        while (stack.isNotEmpty() && visited < MAX_NODES) {
            val (node, depth) = stack.removeLast()
            visited++
            // Off-screen parts (the next Short, rows below the fold) are walked but never judged.
            val visible = node.isVisibleToUser

            val id = node.viewIdResourceName?.substringAfter(":id/")
            if (visible && id != null) {
                if (block.shorts && id in SHORTS_PLAYER_IDS) {
                    node.getBoundsInScreen(bounds)
                    if (bounds.height() * 2 >= window.height() && bounds.width() * 2 >= window.width()) {
                        return Verdict(YouTubeHit.Shorts, closePlayer = false)
                    }
                } else if (id == WATCH_PLAYER_ID) {
                    node.getBoundsInScreen(bounds)
                    if (bounds.width() * 5 >= window.width() * 4) watchPage = true
                }
            }
            if (visible && wantChannels) {
                node.text?.let(labels::add)
                node.contentDescription?.let(labels::add)
            }
            if (depth < 60) {
                for (i in node.childCount - 1 downTo 0) {
                    node.getChild(i)?.let { stack.addLast(it to depth + 1) }
                }
            }
        }

        if (!wantChannels) return null
        for (label in labels) {
            block.channelOwning(label)?.let { return Verdict(YouTubeHit.Channel(it), closePlayer = watchPage) }
        }
        if (watchPage) {
            for (label in labels) block.channelNamed(label)?.let { return Verdict(YouTubeHit.Channel(it), closePlayer = true) }
        }
        return null
    }

    /** Taps the mini player's close button, so a left video can't be resumed there. True if it was found. */
    fun closeMiniPlayer(root: AccessibilityNodeInfo): Boolean {
        val close = root.findAccessibilityNodeInfosByViewId(MINI_PLAYER_CLOSE_ID).firstOrNull { it.isVisibleToUser }
            ?: return false
        return close.performAction(AccessibilityNodeInfo.ACTION_CLICK)
    }
}

/**
 * Other apps that play YouTube (patched clients, NewPipe and friends, YouTube Kids). Their screens can't be
 * checked for Shorts or channels, so they stay closed while YouTube blocks exist.
 */
class YouTubeApps(private val context: Context) {

    private val cache = HashMap<String, Boolean>()

    fun isOtherClient(pkg: String): Boolean = cache.getOrPut(pkg) { compute(pkg) }

    fun invalidate() = cache.clear()

    private fun compute(pkg: String): Boolean {
        if (pkg == YouTubeScreen.APP || pkg == context.packageName) return false
        if (pkg in KNOWN_CLIENTS) return true
        // Google's own YouTube Music, Studio and Create don't show Shorts or other channels' videos.
        if (pkg.startsWith("com.google.android.apps.youtube.")) return false
        if (pkg.startsWith("com.android.") || pkg == "android") return false
        val pm = context.packageManager
        val label = runCatching { pm.getApplicationLabel(pm.getApplicationInfo(pkg, 0)) }.getOrNull() ?: return false
        // Renamed patched builds, downloaders and installed YouTube web apps keep "YouTube" in their name.
        return label.contains("youtube", ignoreCase = true)
    }

    companion object {
        private val KNOWN_CLIENTS = setOf(
            "com.google.android.apps.youtube.kids",
            "app.revanced.android.youtube",
            "app.rvx.android.youtube",
            "com.vanced.android.youtube",
            "org.schabi.newpipe",
            "org.polymorphicshade.newpipe",
            "org.polymorphicshade.tubular",
            "InfinityLoop1309.NewPipeEnhanced",
            "com.github.libretube",
            "free.rm.skytube.oss",
            "free.rm.skytube.extra",
            "com.futo.platformplayer",
        )
    }
}
