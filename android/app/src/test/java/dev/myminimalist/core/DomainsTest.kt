package dev.myminimalist.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class DomainsTest {

    @Test
    fun readsWhatBrowsersShow() {
        assertEquals("facebook.com", Domains.hostOf("facebook.com"))
        assertEquals("m.facebook.com", Domains.hostOf("m.facebook.com/home.php?x=1"))
        assertEquals("www.instagram.com", Domains.hostOf("https://www.instagram.com/explore/"))
        assertEquals("linkedin.com", Domains.hostOf("  LinkedIn.com  "))
        assertEquals("x.com", Domains.hostOf("http://user@x.com:8080/home"))
        assertEquals("reddit.com", Domains.hostOf("view-source:https://reddit.com/"))
        assertEquals("facebook.com", Domains.hostOf("facebook.com…"))
    }

    @Test
    fun ignoresNonAddresses() {
        assertNull(Domains.hostOf("facebook"))
        assertNull(Domains.hostOf("how to quit facebook.com"))
        assertNull(Domains.hostOf("chrome://newtab"))
        assertNull(Domains.hostOf("about:blank"))
        assertNull(Domains.hostOf("1.5"))
        assertNull(Domains.hostOf(""))
        assertNull(Domains.hostOf(null))
    }

    @Test
    fun matchesSubdomainsOnly() {
        assertTrue(Domains.matches("facebook.com", "facebook.com"))
        assertTrue(Domains.matches("m.facebook.com", "facebook.com"))
        assertTrue(Domains.matches("web.facebook.com", "facebook.com"))
        assertFalse(Domains.matches("notfacebook.com", "facebook.com"))
        assertFalse(Domains.matches("facebook.com.evil.io", "facebook.com"))
    }

    @Test
    fun normalisesUserEntries() {
        assertEquals("facebook.com", Domains.normalizeEntry("https://www.Facebook.com/foo"))
        assertEquals("news.ycombinator.com", Domains.normalizeEntry("news.ycombinator.com"))
        assertNull(Domains.normalizeEntry("not a site"))
    }
}
