package dev.myminimalist.core

/** A web address as a browser shows it, reduced to what rules look at. */
data class WebAddress(val host: String, val path: String)

object Domains {

    private val WEB_SCHEMES = setOf("http", "https")

    /** True if [host] is [domain] itself or any subdomain of it (m.facebook.com matches facebook.com). */
    fun matches(host: String, domain: String): Boolean =
        host == domain || host.endsWith(".$domain")

    /**
     * Extracts the host from what a browser shows in its address bar, e.g.
     * "facebook.com", "m.facebook.com/home.php", "https://www.instagram.com/x?y".
     * Returns null for search terms, internal pages (chrome://, about:) and anything that is not a web address.
     */
    fun hostOf(raw: CharSequence?): String? = parse(raw)?.host

    /**
     * Like [hostOf], but keeps the path too: "m.youtube.com/shorts/abc?x=1" → (m.youtube.com, /shorts/abc).
     * Both are lower case. The path is "/" when the browser shows only the host.
     */
    fun parse(raw: CharSequence?): WebAddress? {
        if (raw == null) return null
        var s = raw.toString().trim().trimEnd('…').lowercase()
        if (s.isEmpty() || s.length > 4096) return null
        if (s.any { it.isWhitespace() }) return null
        s = s.removePrefix("view-source:")
        val schemeEnd = s.indexOf("://")
        if (schemeEnd >= 0) {
            if (s.substring(0, schemeEnd) !in WEB_SCHEMES) return null
            s = s.substring(schemeEnd + 3)
        }
        val authority = s.substringBefore('/').substringBefore('?').substringBefore('#')
        val host = authority.substringAfterLast('@').substringBefore(':').trimEnd('.')
        if (!isValidHost(host)) return null
        val path = s.substring(authority.length).substringBefore('?').substringBefore('#')
        return WebAddress(host, path.ifEmpty { "/" })
    }

    /**
     * Normalises a domain typed by the user ("https://www.Facebook.com/foo" → "facebook.com").
     * A leading "www." is dropped so the entry covers the whole site.
     */
    fun normalizeEntry(input: String): String? {
        val host = hostOf(input.trim()) ?: return null
        return host.removePrefix("www.").takeIf { isValidHost(it) }
    }

    private fun isValidHost(host: String): Boolean {
        if (host.length !in 3..253) return false
        val labels = host.split('.')
        if (labels.size < 2) return false
        if (labels.any { label -> label.isEmpty() || label.length > 63 || label.any { !(it.isLetterOrDigit() || it == '-') } }) {
            return false
        }
        val isIpv4 = labels.size == 4 && labels.all { l -> l.all(Char::isDigit) && l.toInt() in 0..255 }
        if (isIpv4) return true
        val tld = labels.last()
        return tld.length >= 2 && tld.any { it.isLetter() || it == '-' }
    }
}
