package com.beshkan.app.engine

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.Inet4Address
import java.net.InetAddress

class CleanDnsServiceTest {
    @Test
    fun categoryASplitFromSanctionBypass() {
        val uncensored = listOf(
            "discord.com", "gateway.discord.gg", "youtube.com", "rr1---sn.googlevideo.com",
            "instagram.com", "threads.net", "whatsapp.com", "telegram.org", "t.me",
            "x.com", "twitch.tv", "reddit.com", "roblox.com", "steamcommunity.com",
            "i.scdn.co", "image-cdn-fa.spotifycdn.com"
        )
        for (d in uncensored) {
            assertFalse("Must NOT use anti-sanction for $d", CleanDnsService.isSanctionBypassDomain(d))
        }
        val gamingSanction = listOf(
            "playvalorant.com", "auth.riotgames.com", "store.epicgames.com",
            "socialclub.rockstargames.com", "accounts.ea.com", "battle.net",
            "ubisoft.com", "xboxlive.com", "pubgmobile.com", "supercell.com"
        )
        for (d in gamingSanction) {
            assertTrue("Must be gaming anti-sanction for $d", CleanDnsService.isGamingSanctionDomain(d))
        }
        val generalSanction = listOf(
            "chatgpt.com", "api.openai.com", "gemini.google.com",
            "claude.ai", "api.githubcopilot.com", "open.spotify.com", "login5.spotify.com"
        )
        for (d in generalSanction) {
            assertTrue("Must be general anti-sanction for $d", CleanDnsService.isSanctionBypassDomain(d))
            assertFalse("Must NOT be gaming anti-sanction for $d", CleanDnsService.isGamingSanctionDomain(d))
        }
    }

    @Test
    fun antiSanctionValidationAllows10202AndBlocksPoison() {
        assertTrue(CleanDnsService.isValidAntiSanctionIPv4(InetAddress.getByName("10.202.10.10") as Inet4Address))
        assertTrue(CleanDnsService.isValidAntiSanctionIPv4(InetAddress.getByName("10.202.10.202") as Inet4Address))
        assertTrue(CleanDnsService.isValidAntiSanctionIPv4(InetAddress.getByName("78.157.42.100") as Inet4Address))
        assertFalse(CleanDnsService.isValidAntiSanctionIPv4(InetAddress.getByName("10.10.34.34") as Inet4Address))
        assertFalse(CleanDnsService.isValidAntiSanctionIPv4(InetAddress.getByName("10.10.34.35") as Inet4Address))
        assertFalse(CleanDnsService.isValidAntiSanctionIPv4(InetAddress.getByName("195.175.254.2") as Inet4Address))
        assertFalse(CleanDnsService.isValidAntiSanctionIPv4(InetAddress.getByName("192.168.1.1") as Inet4Address))
    }

    @Test
    fun dnsWireRoundTrip() {
        val q = CleanDnsService.buildDnsQuery("www.youtube.com", 0x4242)
        val parsed = CleanDnsService.tryExtractQuestion(q)!!
        assertEquals("www.youtube.com", parsed.qname)
        assertEquals(1, parsed.qtype)
        val ip = InetAddress.getByName("142.251.153.4") as Inet4Address
        val reply = CleanDnsService.buildDnsResponse(q, listOf(ip), emptyNoError = false)!!
        val out = CleanDnsService.parseCleanIPv4List(reply, 0x4242)
        assertEquals(listOf(ip), out)
    }
}
