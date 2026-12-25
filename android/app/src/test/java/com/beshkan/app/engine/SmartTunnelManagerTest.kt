package com.beshkan.app.engine

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.InetAddress

class SmartTunnelManagerTest {
    @Test
    fun buildsValidWarpInWarpConfigJson() {
        val a = WarpCredentials("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=", "172.16.0.2", "2606:4700:110:8a88::2", intArrayOf(1, 2, 3), "bmXOC+F1FxEMF9dyiK2H5/1SUtzH0JuVo51h2wPfgyo=")
        val b = WarpCredentials("BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB=", "172.16.0.2", "2606:4700:110:8a88::2", intArrayOf(4, 5, 6), "bmXOC+F1FxEMF9dyiK2H5/1SUtzH0JuVo51h2wPfgyo=")
        val prof = IspProfileCatalog.getProfile("mci")
        for (d in DisguiseKind.values()) {
            val json = SmartTunnelManager.buildWarpXrayConfigJson(a, "188.114.96.1:894", b, "162.159.192.1:2408", prof, 10888, d)
            assertTrue(json.contains("\"warp-inner\""))
            assertTrue(json.contains("\"warp-outer\""))
            assertTrue(json.contains("\"noise-out\""))
            assertTrue(json.contains("10888"))
        }
    }

    @Test
    fun parsesMtprotoFakeTlsAndDetectsTelegramDcAndAi() {
        val item = SmartTunnelManager.parseMtprotoLine("https://t.me/proxy?server=test.example.com&port=8443&secret=ee1234567890abcdef")
        assertNotNull(item)
        assertEquals("test.example.com", item!!.server)
        assertEquals(8443, item.port)
        assertTrue(item.isFakeTls)

        assertTrue(SocksRelayServer.isTelegramDcIp(InetAddress.getByName("149.154.167.51")))
        assertTrue(SocksRelayServer.isTelegramDcIp(InetAddress.getByName("91.108.56.130")))
        assertFalse(SocksRelayServer.isTelegramDcIp(InetAddress.getByName("8.8.8.8")))
        assertTrue(SocksRelayServer.requiresUnlimitedTunnel("chatgpt.com"))
        assertTrue(SocksRelayServer.requiresUnlimitedTunnel("claude.ai"))
        assertTrue(SocksRelayServer.requiresUnlimitedTunnel("gemini.google.com"))
        assertTrue(SocksRelayServer.requiresUnlimitedTunnel("web.telegram.org"))
        assertFalse(SocksRelayServer.requiresUnlimitedTunnel("www.youtube.com"))
        assertFalse(SocksRelayServer.requiresUnlimitedTunnel("discord.com"))
    }
}
