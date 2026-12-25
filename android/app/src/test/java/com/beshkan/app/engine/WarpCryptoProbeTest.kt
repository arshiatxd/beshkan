package com.beshkan.app.engine

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.ByteBuffer
import java.nio.ByteOrder

class WarpCryptoProbeTest {
    private fun hex(s: String): ByteArray = ByteArray(s.length / 2) { s.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
    private fun toHex(b: ByteArray): String = b.joinToString("") { "%02x".format(it) }

    @Test
    fun blake2sMatchesRfc7693Vector() {
        val digest = WarpCrypto.blake2sHash("abc".toByteArray(Charsets.US_ASCII))
        assertEquals("508c5e8c327c14e2e1a72ba34eeb452f37458b209ed63a294d999b4c86675982", toHex(digest))
    }

    @Test
    fun chacha20Poly1305MatchesRfc8439Vector() {
        val key = hex("808182838485868788898a8b8c8d8e8f909192939495969798999a9b9c9d9e9f")
        val nonce = hex("070000004041424344454647")
        val aad = hex("50515253c0c1c2c3c4c5c6c7")
        val pt = "Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.".toByteArray(Charsets.US_ASCII)
        val sealed = WarpCrypto.chachaPolySeal(key, nonce, pt, aad)
        val tag = sealed.copyOfRange(sealed.size - 16, sealed.size)
        assertEquals("1ae10b594f09e26a7e902ecbd0600691", toHex(tag))
    }

    @Test
    fun x25519MatchesRfc7748Vectors() {
        val alicePriv = hex("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a")
        val alicePub = WarpCrypto.x25519Dh(alicePriv, null)
        assertEquals("8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a", toHex(alicePub))

        val bobPub = hex("de9edb7d7b7dc1b4d35b61c2ece435373f8343c85b78674dadfc7e146f882b4f")
        val shared = WarpCrypto.x25519Dh(alicePriv, bobPub)
        assertEquals("4a5d9d5ba4ce2de1728e3bf480350f25e07e21c947d19e3376f09b3c1e161742", toHex(shared))
    }

    @Test
    fun wgInitiationAndReplyVerificationWork() {
        val priv = WarpCrypto.generatePrivateKey()
        val pub = WarpCrypto.x25519Dh(priv, null)
        val peerPriv = WarpCrypto.generatePrivateKey()
        val peerPub = WarpCrypto.x25519Dh(peerPriv, null)
        val msg = WarpCrypto.buildWgInitiation(priv, pub, peerPub, 0x12345678)
        assertEquals(WarpCrypto.INITIATION_SIZE, msg.size)
        assertEquals(1, msg[0].toInt())

        val resp = ByteArray(WarpCrypto.RESPONSE_SIZE)
        resp[0] = 2
        ByteBuffer.wrap(resp).order(ByteOrder.LITTLE_ENDIAN).putInt(8, 0x12345678)
        assertTrue(WarpCrypto.isWgReplyTo(resp, resp.size, 0x12345678))
        assertFalse(WarpCrypto.isWgReplyTo(resp, resp.size, 0x11111111))

        val cookie = ByteArray(WarpCrypto.COOKIE_REPLY_SIZE)
        cookie[0] = 3
        ByteBuffer.wrap(cookie).order(ByteOrder.LITTLE_ENDIAN).putInt(4, 0x12345678)
        assertTrue(WarpCrypto.isWgReplyTo(cookie, cookie.size, 0x12345678))
    }

    @Test
    fun quicInitialAndDisguisesMatchSpec() {
        val dcid = hex("8394c8f03e515708")
        val keys = PacketDisguise.deriveQuicInitialKeys(dcid)
        assertEquals("1f369613dd76d5467730efcbe3b1a22d", toHex(keys.key))
        assertEquals("fa044b2f42a3fd3b46fb255c", toHex(keys.iv))
        assertEquals("9f50449e04a0e810283a1e9933adedd2", toHex(keys.hp))

        val quic = PacketDisguise.buildQuicInitial("digikala.com")
        assertEquals(1200, quic.size)

        val stun = PacketDisguise.buildStunBindingRequest()
        assertEquals(0x2112A442, ByteBuffer.wrap(stun).getInt(4))

        val dns = PacketDisguise.buildDnsQuery("aparat.com")
        assertTrue(dns.size > 20)

        val sip = String(PacketDisguise.buildSipOptions(), Charsets.US_ASCII)
        assertTrue(sip.startsWith("OPTIONS sip:"))
    }

    @Test
    fun splitHelloAndMtprotoProbeWork() {
        val sni = "api.cloudflareclient.com".toByteArray(Charsets.US_ASCII)
        val ext = byteArrayOf(0x00, 0x00, 0x00, (sni.size + 5).toByte(), 0x00, (sni.size + 3).toByte(), 0x00, 0x00, sni.size.toByte()) + sni
        val body = byteArrayOf(0x03, 0x03) + ByteArray(32) + byteArrayOf(0, 0, 2, 0x13, 0x01, 1, 0, 0, ext.size.toByte()) + ext
        val ch = byteArrayOf(1, 0, 0, body.size.toByte()) + body
        val rec = byteArrayOf(0x16, 0x03, 0x01, 0, ch.size.toByte()) + ch

        val split = SplitHello.splitClientHello(rec)
        assertNotNull(split)
        val (r1, r2) = split!!
        assertEquals(0x16, r1[0].toInt())
        assertEquals(0x16, r2[0].toInt())
        assertArrayEquals(ch, r1.copyOfRange(5, r1.size) + r2.copyOfRange(5, r2.size))

        val reqPq = TelegramMtprotoProbe.buildReqPqPacket(1_700_000_000_000L)
        assertEquals(42, reqPq.size)
        assertEquals(0xEF, reqPq[0].toInt() and 0xFF)
        assertEquals(10, reqPq[1].toInt())
        assertEquals(0xBE7E8EF1.toInt(), ByteBuffer.wrap(reqPq).order(ByteOrder.LITTLE_ENDIAN).getInt(22))

        val goodRes = ByteArray(28)
        ByteBuffer.wrap(goodRes).order(ByteOrder.LITTLE_ENDIAN).putInt(20, 0x05162463)
        assertTrue(TelegramMtprotoProbe.isResPq(goodRes))
        assertFalse(TelegramMtprotoProbe.isResPq(ByteArray(28)))
    }

    @Test
    fun routeBookStallDetectorAndCatalogSanity() {
        val now = 1_000_000_000L
        val book = WarpRouteBook()
        book.recordSuccess("162.159.192.1:2408", DisguiseKind.QUIC, true, now)
        book.recordSuccess("188.114.96.1:894", DisguiseKind.STUN, false, now)
        assertTrue(book.isBadFamily("188.114.96.5:500", now))
        assertFalse(book.isBadFamily("162.159.192.9:2408", now))

        val ordered = book.attemptOrder(listOf("188.114.96.2:894" to 20L, "162.159.192.3:2408" to 80L), now)
        assertEquals("162.159.192.3:2408", ordered.first().first)

        val restored = WarpRouteBook.fromJson(book.toJson())
        assertEquals(2, restored.knownGood(now).size)
        restored.recordFailure("188.114.96.1:894", DisguiseKind.STUN)
        restored.recordFailure("188.114.96.1:894", DisguiseKind.STUN)
        restored.recordFailure("188.114.96.1:894", DisguiseKind.STUN)
        assertEquals(1, restored.knownGood(now).size)

        val stall = TunnelStallDetector(windowMs = 20_000L, minTxBytes = 4_096L, maxConsecutiveProbeFailures = 2)
        assertFalse(stall.updateTraffic(0L, 0L, 100L))
        assertTrue(stall.updateTraffic(16_000L, 0L, 5_000L))
        assertFalse(stall.recordProbeResult(false))
        assertTrue(stall.recordProbeResult(false))
        assertFalse(stall.recordProbeResult(true))

        assertEquals(54, IspProfileCatalog.ALL_WARP_PORTS.size)
        assertEquals(14, IspProfileCatalog.ALL_CONSUMER_WARP_PREFIXES.size)
        assertFalse(IspProfileCatalog.ALL_CONSUMER_WARP_PREFIXES.any { it.contains("162.159.193") })
        assertTrue(IspProfileCatalog.profiles.all { p -> p.preferredWarpPrefixes.none { it.contains("162.159.193") } })
    }
}
