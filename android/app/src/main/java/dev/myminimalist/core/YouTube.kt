package dev.myminimalist.core

import java.text.Normalizer

/**
 * Lifetime YouTube blocks. They only ever grow: Shorts can be switched on but never off, and channels
 * can be added but never removed. No schedule, so the clock plays no part.
 *
 * @param channels channel names or @handles as the user typed them, in the order they were added.
 */
data class YouTubeBlock(
    val shorts: Boolean = false,
    val shortsSince: Long = 0L,
    val channels: List<String> = emptyList(),
) {
    val isActive: Boolean get() = shorts || channels.isNotEmpty()

    private val keys: Map<String, String> = channels.mapNotNull { name -> Channels.key(name)?.let { it to name } }.toMap()

    /** The blocked channel whose name or @handle is the whole of [label], as the user typed it. */
    fun channelNamed(label: CharSequence?): String? = Channels.matchExact(label, keys.keys)?.let(keys::get)

    /** The blocked channel whose own subscribe button or header [label] is, e.g. "Subscribe to MrBeast.". */
    fun channelOwning(label: CharSequence?): String? = Channels.matchOwnerLabel(label, keys.keys)?.let(keys::get)

    fun hasChannel(name: String): Boolean = Channels.key(name) in keys

    /** True if [next] still blocks everything this one does. */
    fun canBecome(next: YouTubeBlock): Boolean =
        (!shorts || next.shorts) && keys.keys.all { it in next.keys }
}

/** Why a YouTube screen or page is blocked. */
sealed interface YouTubeHit {
    val key: String

    data object Shorts : YouTubeHit {
        override val key = "shorts"
    }

    data class Channel(val name: String) : YouTubeHit {
        override val key = "channel:${Channels.key(name)}"
    }
}

object Channels {

    /**
     * Labels YouTube gives a channel's *own* subscribe button, avatar and page header (English UI, as read
     * from YouTube 21.47): "Subscribe to Rick Astley.", "Rick Astley, Official Artist Channel 4.56M subscribers",
     * "Rick Astley, Official Artist Channel". Recommended videos are labelled "Go to channel …" instead, and
     * deliberately don't match: they're not what's playing.
     */
    private val OWNER_LABELS = listOf(
        Regex("""^subscribe to (.+?)\.?$""", RegexOption.IGNORE_CASE),
        Regex("""^unsubscribe from (.+?)\.?$""", RegexOption.IGNORE_CASE),
        Regex(
            """^(.+?)(?:,\s*(?:official artist channel|verified))?\s+[\d.,]+\s*(?:[kmb]|thousand|million|billion)?\s+subscribers?\b.*$""",
            RegexOption.IGNORE_CASE,
        ),
        Regex("""^(.+?),\s*(?:official artist channel|verified)$""", RegexOption.IGNORE_CASE),
    )

    /** Longer labels are titles or descriptions, never a channel's own label. */
    private const val MAX_LABEL = 160

    /**
     * Comparable form of a channel name or handle: letters and digits only, lower case, accents removed.
     * "@MrBeast", "Mr Beast" and "mrbeast" all become "mrbeast". Null if fewer than two letters remain.
     */
    fun key(raw: CharSequence?): String? {
        if (raw == null) return null
        val decomposed = Normalizer.normalize(raw, Normalizer.Form.NFD)
        val out = StringBuilder(decomposed.length)
        for (ch in decomposed) if (ch.isLetterOrDigit()) out.append(ch.lowercaseChar())
        return out.toString().takeIf { it.length >= 2 }
    }

    /** The key in [keys] that the whole of [shown] is. Titles that merely mention a channel don't match. */
    fun matchExact(shown: CharSequence?, keys: Set<String>): String? {
        if (shown == null || shown.length > MAX_LABEL || keys.isEmpty()) return null
        return key(shown)?.takeIf { it in keys }
    }

    /** The key in [keys] whose own subscribe button, avatar or page header [shown] is (see [OWNER_LABELS]). */
    fun matchOwnerLabel(shown: CharSequence?, keys: Set<String>): String? {
        if (shown == null || shown.length > MAX_LABEL || keys.isEmpty()) return null
        val text = shown.toString().trim()
        for (pattern in OWNER_LABELS) {
            val name = pattern.find(text)?.groupValues?.get(1) ?: continue
            key(name)?.takeIf { it in keys }?.let { return it }
        }
        return null
    }

    private val HANDLE_LINK = Regex("""youtube\.com/(@[^/?#\s]+)""", RegexOption.IGNORE_CASE)
    private val NAME_LINK = Regex("""youtube\.com/(?:c|user)/([^/?#\s]+)""", RegexOption.IGNORE_CASE)

    /**
     * Cleans what the user typed: a channel name, an @handle, or a channel link (youtube.com/@handle).
     * Null if it can't name a channel, e.g. a video link or a youtube.com/channel/UC… id.
     */
    fun parseInput(input: String): String? {
        var s = input.trim()
        HANDLE_LINK.find(s)?.let { s = it.groupValues[1] }
            ?: NAME_LINK.find(s)?.let { s = it.groupValues[1] }
        if (s.contains("youtube.com/", ignoreCase = true) || s.contains("youtu.be/", ignoreCase = true)) return null
        s = s.replace(Regex("""\s+"""), " ")
        if (s.length > 100 || key(s) == null) return null
        return s
    }
}

/** YouTube in a browser: the address shows Shorts and channel pages, but not which channel made a video. */
object YouTubeWeb {

    fun verdict(address: WebAddress, block: YouTubeBlock): YouTubeHit? {
        if (!block.isActive || !Domains.matches(address.host, "youtube.com")) return null
        val segments = address.path.trim('/').split('/')
        val first = segments.first()
        if (block.shorts && first == "shorts") return YouTubeHit.Shorts
        val channel = when {
            first.startsWith("@") -> first
            first == "c" || first == "user" -> segments.getOrNull(1)
            else -> null
        }
        return channel?.let(block::channelNamed)?.let { YouTubeHit.Channel(it) }
    }
}
