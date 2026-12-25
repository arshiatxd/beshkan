package com.beshkan.app.engine

import com.beshkan.app.model.ProxyConfigEntry
import com.beshkan.app.model.XrayFragmentSpec
import kotlinx.coroutines.runBlocking
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.InetAddress
import java.net.ServerSocket
import java.net.URLEncoder
import java.nio.charset.StandardCharsets
import java.util.Base64

class ProxyPingEngineTest {
    @Test
    fun pingAndSortWorksWithLoopbackSocket() = runBlocking {
        val openSocket = ServerSocket(0, 5, InetAddress.getByName("127.0.0.1"))
        val closedSocket = ServerSocket(0, 5, InetAddress.getByName("127.0.0.1"))
        val openPort = openSocket.localPort
        val closedPort = closedSocket.localPort
        closedSocket.close()

        try {
            val dead = ProxyConfigEntry("dead", "Dead", "SOCKS5", "socks5://127.0.0.1:$closedPort#Dead")
            val alive = ProxyConfigEntry("alive", "Alive", "SOCKS5", "socks5://127.0.0.1:$openPort#Alive")
            val pinged = ProxyPingEngine.pingAll(listOf(dead, alive), timeoutMs = 600, maxConcurrency = 4)
            val untested = ProxyConfigEntry("untested", "Untested", "SOCKS5", "socks5://127.0.0.1:9999#U", null)
            val sorted = ProxyPingEngine.sortByPing(pinged + untested)

            assertEquals("alive", sorted[0].id)
            assertTrue((sorted[0].pingMs ?: -1L) > 0L)
            assertEquals("untested", sorted[1].id)
            assertEquals(null, sorted[1].pingMs)
            assertEquals("dead", sorted[2].id)
            assertEquals(-1L, sorted[2].pingMs)
        } finally {
            openSocket.close()
        }
    }

    @Test
    fun messyTelegramImportAnd5000CapWork() {
        val b64 = Base64.getEncoder().encodeToString(
            "socks5://127.0.0.1:10901#FromB64\ntrojan://pw@b64.example.com:443#FromB64Tr".toByteArray(StandardCharsets.UTF_8)
        )
        val encoded = URLEncoder.encode("socks5://127.0.0.1:10902#Encoded", "UTF-8")
        val messy = buildString {
            append("کانفیگ جدید 🔥vless://11111111-2222-3333-4444-555555555555@tg1.example.com:443?encryption=none&amp;security=tls&amp;type=tcp#TG1\u200B\u200F**\n")
            append("تست شده: `trojan://p1@tg2.example.com:443#TG2`\n")
            append(encoded).append('\n')
            append("بلاک Base64: ").append(b64).append('\n')
            append("```json\n{\"v\":\"2\",\"ps\":\"FromFence\",\"add\":\"json.example.com\",\"port\":\"443\",\"id\":\"11111111-2222-3333-4444-555555555555\",\"aid\":\"0\",\"net\":\"tcp\",\"type\":\"none\",\"tls\":\"tls\"}\n```")
        }
        val res = ProxyFileImporter.importText(messy, "tg.txt")
        assertTrue(res.isSuccess)
        assertEquals(6, res.getOrThrow().entries.size)

        val bulk = buildString {
            for (i in 0 until 5050) {
                append("socks5://127.0.0.1:").append(20000 + (i % 40000)).append("#Cfg").append(i).append('\n')
            }
        }
        val bulkRes = ProxyFileImporter.importText(bulk, "bulk.txt")
        assertTrue(bulkRes.isSuccess)
        assertEquals(5000, bulkRes.getOrThrow().entries.size)
    }

    @Test
    fun freedomFragmentJsonAndSecretScrubbingWork() {
        val cfg = SmartTunnelManager.buildFreedomFragmentXrayConfigJson(XrayFragmentSpec("tlshello", "10-20", "10-20"), 10991)
        val obj = JSONObject(cfg)
        val out = obj.getJSONArray("outbounds").getJSONObject(0)
        assertEquals("freedom", out.getString("protocol"))
        assertEquals("tlshello", out.getJSONObject("settings").getJSONObject("fragment").getString("packets"))
        assertTrue(out.getJSONObject("streamSettings").getJSONObject("sockopt").getBoolean("tcpNoDelay"))

        val scrubbed = DiagnosticTracker.scrubSecrets("vless://11111111-2222-3333-4444-555555555555@x.com:443?pbk=SECRETKEY \"password\":\"MySecret99\"")
        assertFalse(scrubbed.contains("11111111"))
        assertFalse(scrubbed.contains("SECRETKEY"))
        assertFalse(scrubbed.contains("MySecret99"))
        assertNotNull(ProxyPingEngine.extractHostPort("vless://11111111-2222-3333-4444-555555555555@example.com:443?type=tcp#T"))
    }
}