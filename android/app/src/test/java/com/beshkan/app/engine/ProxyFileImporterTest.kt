package com.beshkan.app.engine

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.util.Base64

class ProxyFileImporterTest {
    @Test
    fun importsMultipleUrisFromPlainTextAndBase64() {
        val lines = listOf(
            "socks5://127.0.0.1:10808#NodeA",
            "trojan://pass@tr.example.com:443#NodeB",
            "vless://11111111-2222-3333-4444-555555555555@v.example.com:443?type=tcp#NodeC"
        ).joinToString("\n")

        val plainRes = ProxyFileImporter.importText(lines, "nodes.txt")
        assertTrue(plainRes.isSuccess)
        assertEquals(3, plainRes.getOrNull()!!.entries.size)

        val b64 = Base64.getEncoder().encodeToString(lines.toByteArray(Charsets.UTF_8))
        val subRes = ProxyFileImporter.importText(b64, "sub.txt")
        assertTrue(subRes.isSuccess)
        assertEquals(3, subRes.getOrNull()!!.entries.size)

        val httpRes = ProxyFileImporter.importText("http://127.0.0.1:8080#HttpOnly", "h.txt")
        assertTrue(httpRes.isSuccess)
        assertEquals(1, httpRes.getOrNull()!!.entries.size)
    }

    @Test
    fun importsClashYamlAndRejectsNpvtBinary() {
        val yaml = """
            proxies:
              - name: ClashSocks
                type: socks5
                server: 127.0.0.1
                port: 10808
              - name: ClashTrojan
                type: trojan
                server: tr.example.com
                port: 443
                password: secret
        """.trimIndent()
        val yamlRes = ProxyFileImporter.importText(yaml, "clash.yaml")
        assertTrue(yamlRes.isSuccess)
        assertEquals(2, yamlRes.getOrNull()!!.entries.size)

        val npvtBytes = byteArrayOf(0x00, 0x01, 0x02, 0x7F, 0x10, 0x20, 0x30, 0x40)
        val npvtRes = ProxyFileImporter.importBytes(npvtBytes, "locked.npvt")
        assertFalse(npvtRes.isSuccess)
    }
}
