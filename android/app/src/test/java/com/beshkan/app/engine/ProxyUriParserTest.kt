package com.beshkan.app.engine

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ProxyUriParserTest {
    @Test
    fun parsesVlessRealityUri() {
        val uri = "vless://11111111-2222-3333-4444-555555555555@example.com:443?encryption=none&security=reality&sni=www.cloudflare.com&fp=chrome&pbk=AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA&sid=01ab&type=tcp&flow=xtls-rprx-vision#Iran-Fast"
        val res = ProxyUriParser.parse(uri)
        assertTrue(res.isSuccess)
        val parsed = res.getOrNull()!!
        assertEquals(ProxyTransportKind.XRAY, parsed.kind)
        assertEquals("VLESS+REALITY", parsed.protocolLabel)
        assertEquals("Iran-Fast", parsed.displayName)
        val cfg = ProxyUriParser.buildXrayConfig(parsed, 10808)
        assertTrue(cfg.contains("\"vless\""))
        assertTrue(cfg.contains("10808"))
    }

    @Test
    fun parsesVmessUri() {
        val json = """{"v":"2","ps":"VMessNode","add":"vm.example.com","port":"443","id":"11111111-2222-3333-4444-555555555555","aid":"0","net":"ws","type":"none","host":"vm.example.com","path":"/ws","tls":"tls"}"""
        val b64 = java.util.Base64.getEncoder().encodeToString(json.toByteArray(Charsets.UTF_8))
        val res = ProxyUriParser.parse("vmess://$b64")
        assertTrue(res.isSuccess)
        val parsed = res.getOrNull()!!
        assertEquals(ProxyTransportKind.XRAY, parsed.kind)
        assertEquals("VMESS+TLS", parsed.protocolLabel)
        assertEquals("VMessNode", parsed.displayName)
    }

    @Test
    fun parsesTrojanAndShadowsocksAndSocksAndHttp() {
        val trojan = ProxyUriParser.parse("trojan://secretpass@tr.example.com:443?sni=tr.example.com#TR-1")
        assertTrue(trojan.isSuccess)
        assertEquals("TROJAN", trojan.getOrNull()!!.protocolLabel)

        val userInfo = java.util.Base64.getUrlEncoder().withoutPadding().encodeToString("aes-256-gcm:mypwd".toByteArray(Charsets.UTF_8))
        val ss = ProxyUriParser.parse("ss://$userInfo@ss.example.com:8388#SS-1")
        assertTrue(ss.isSuccess)
        assertEquals("SS", ss.getOrNull()!!.protocolLabel)

        val socks = ProxyUriParser.parse("socks5://user:pass@127.0.0.1:10808#LocalSocks")
        assertTrue(socks.isSuccess)
        assertEquals(ProxyTransportKind.SOCKS5, socks.getOrNull()!!.kind)
        assertEquals("SOCKS5", socks.getOrNull()!!.protocolLabel)
        assertEquals("user", socks.getOrNull()!!.username)
        assertEquals("pass", socks.getOrNull()!!.password)

        val http = ProxyUriParser.parse("http://u:p@proxy.example.com:8080#HttpProxy")
        assertTrue(http.isSuccess)
        assertEquals(ProxyTransportKind.HTTP, http.getOrNull()!!.kind)
        assertEquals("HTTP", http.getOrNull()!!.protocolLabel)
    }

    @Test
    fun rejectsUnsupportedScheme() {
        val bad = ProxyUriParser.parse("ftp://example.com:21")
        assertFalse(bad.isSuccess)
        assertNotNull(bad.exceptionOrNull())
    }
}
