package dev.myminimalist.core

import dev.myminimalist.data.RuleJson
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.LocalDateTime

class YouTubeTest {

    private val block = YouTubeBlock(shorts = true, shortsSince = 1L, channels = listOf("MrBeast", "@veritasium", "Café Lumière"))

    @Test
    fun channelKeysIgnoreCaseSpacesAtSignsAndAccents() {
        assertEquals("mrbeast", Channels.key("MrBeast"))
        assertEquals("mrbeast", Channels.key("@Mr Beast"))
        assertEquals("cafelumiere", Channels.key("Café Lumière"))
        assertEquals("дудь", Channels.key("Дудь"))
        assertNull(Channels.key("@"))
        assertNull(Channels.key("x"))
    }

    @Test
    fun matchesWholeNamesOnly() {
        assertEquals("MrBeast", block.channelNamed("MrBeast"))
        assertEquals("MrBeast", block.channelNamed("@mrbeast"))
        assertEquals("@veritasium", block.channelNamed("Veritasium"))
        assertEquals("Café Lumière", block.channelNamed("cafe lumiere"))
        // A title that mentions the channel, or a different channel, is not that channel
        assertNull(block.channelNamed("I spent 24 hours with MrBeast"))
        assertNull(block.channelNamed("MrBeast Gaming"))
        assertNull(block.channelNamed("Beast"))
        assertNull(block.channelNamed(null))
        assertNull(block.channelNamed("MrBeast".repeat(30)))
    }

    @Test
    fun readsYouTubesOwnChannelLabels() {
        // Labels as YouTube 21.47 shows them on a watch page and a channel page
        val rick = YouTubeBlock(channels = listOf("Rick Astley"))
        assertEquals("Rick Astley", rick.channelOwning("Subscribe to Rick Astley."))
        assertEquals("Rick Astley", rick.channelOwning("Unsubscribe from Rick Astley."))
        assertEquals("Rick Astley", rick.channelOwning("Rick Astley, Official Artist Channel 4.56M subscribers"))
        assertEquals("Rick Astley", rick.channelOwning("Rick Astley, Official Artist Channel"))
        assertEquals("MrBeast", block.channelOwning("MrBeast 412M subscribers"))
        assertEquals("MrBeast", block.channelOwning("MrBeast, Verified"))
        // Recommended videos and their avatars belong to other videos: never a match
        assertNull(rick.channelOwning("Go to channel Rick Astley"))
        assertNull(rick.channelOwning("Rick Astley - Keep Singing (Live at The O2) - 4 minutes, 8 seconds - Go to channel Rick Astley - 1M views"))
        assertNull(rick.channelOwning("4.56 million subscribers, 445 videos"))
        assertNull(rick.channelOwning("Subscribe to Rick Astley Fan Club."))
    }

    @Test
    fun blocksOnlyGrow() {
        assertTrue(YouTubeBlock().canBecome(block))
        assertTrue(block.canBecome(block.copy(channels = block.channels + "Kurzgesagt")))
        assertFalse(block.canBecome(block.copy(shorts = false)))
        assertFalse(block.canBecome(block.copy(channels = block.channels.drop(1))))
        // Re-spelling a channel keeps it blocked
        assertTrue(block.canBecome(block.copy(channels = listOf("mr beast", "Veritasium", "cafe lumiere"))))
    }

    @Test
    fun readsWhatUsersType() {
        assertEquals("MrBeast", Channels.parseInput("  MrBeast "))
        assertEquals("@MrBeast", Channels.parseInput("https://www.youtube.com/@MrBeast/videos"))
        assertEquals("kurzgesagt", Channels.parseInput("youtube.com/c/kurzgesagt"))
        assertEquals("Mark Rober", Channels.parseInput("Mark   Rober"))
        assertNull(Channels.parseInput("https://www.youtube.com/watch?v=dQw4w9WgXcQ"))
        assertNull(Channels.parseInput("https://youtube.com/channel/UCX6OQ3DkcsbYNE6H8uQQuVA"))
        assertNull(Channels.parseInput("@"))
    }

    @Test
    fun blocksShortsAndChannelPagesInBrowsers() {
        fun hit(address: String) = YouTubeWeb.verdict(Domains.parse(address)!!, block)
        assertEquals(YouTubeHit.Shorts, hit("m.youtube.com/shorts/abc123"))
        assertEquals(YouTubeHit.Shorts, hit("https://www.youtube.com/shorts/abc123?feature=share"))
        assertEquals(YouTubeHit.Channel("MrBeast"), hit("m.youtube.com/@MrBeast/videos"))
        assertEquals(YouTubeHit.Channel("@veritasium"), hit("youtube.com/c/veritasium"))
        assertNull(hit("m.youtube.com/watch?v=abc"))
        assertNull(hit("m.youtube.com/@someoneelse"))
        assertNull(hit("m.youtube.com"))
        assertNull(hit("notyoutube.com/shorts/abc"))
        assertNull(YouTubeWeb.verdict(Domains.parse("m.youtube.com/shorts/abc")!!, YouTubeBlock(channels = listOf("MrBeast"))))
    }

    @Test
    fun turnsProtectionOnWithoutRules() {
        val now = LocalDateTime.of(2026, 12, 7, 12, 0)
        assertFalse(Policy(emptyList(), now, true).protectionActive)
        assertTrue(Policy(emptyList(), now, true, YouTubeBlock(shorts = true)).protectionActive)
        assertTrue(Policy(emptyList(), now, true, YouTubeBlock(channels = listOf("MrBeast"))).watchesBrowsers)
    }

    @Test
    fun survivesSerialisation() {
        assertEquals(block, RuleJson.decodeYouTube(RuleJson.encodeYouTube(block)))
        assertEquals(YouTubeBlock(), RuleJson.decodeYouTube(null))
    }

    @Test
    fun addressesKeepTheirPath() {
        assertEquals(WebAddress("m.youtube.com", "/shorts/abc"), Domains.parse("m.youtube.com/shorts/abc?x=1#t"))
        assertEquals(WebAddress("youtube.com", "/"), Domains.parse("https://youtube.com"))
    }
}
