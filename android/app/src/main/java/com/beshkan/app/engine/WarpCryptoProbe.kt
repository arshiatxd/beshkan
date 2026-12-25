package com.beshkan.app.engine

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.FilterOutputStream
import java.io.InputStream
import java.io.OutputStream
import java.math.BigInteger
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.net.SocketTimeoutException
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.security.SecureRandom
import java.util.Base64
import java.util.concurrent.atomic.AtomicLong
import java.util.zip.CRC32
import javax.crypto.Cipher
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec
import javax.net.ssl.HttpsURLConnection
import javax.net.ssl.SSLSocketFactory

enum class DisguiseKind {
    QUIC,
    STUN,
    DNS,
    SIP,
    HEAVY
}

object WarpCrypto {
    const val INITIATION_SIZE = 148
    const val RESPONSE_SIZE = 92
    const val COOKIE_REPLY_SIZE = 64

    private const val BLOCK_SIZE = 64

    private val BLAKE2S_IV = intArrayOf(
        0x6A09E667, 0xBB67AE85.toInt(), 0x3C6EF372, 0xA54FF53A.toInt(),
        0x510E527F, 0x9B05688C.toInt(), 0x1F83D9AB, 0x5BE0CD19
    )

    private val BLAKE2S_SIGMA = arrayOf(
        intArrayOf(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15),
        intArrayOf(14, 10, 4, 8, 9, 15, 13, 6, 1, 12, 0, 2, 11, 7, 5, 3),
        intArrayOf(11, 8, 12, 0, 5, 2, 15, 13, 10, 14, 3, 6, 7, 1, 9, 4),
        intArrayOf(7, 9, 3, 1, 13, 12, 11, 14, 2, 6, 5, 10, 4, 0, 15, 8),
        intArrayOf(9, 0, 5, 7, 2, 4, 10, 15, 14, 1, 11, 12, 6, 8, 3, 13),
        intArrayOf(2, 12, 6, 10, 0, 11, 8, 3, 4, 13, 7, 5, 15, 14, 1, 9),
        intArrayOf(12, 5, 1, 15, 14, 13, 4, 10, 0, 7, 6, 3, 9, 2, 8, 11),
        intArrayOf(13, 11, 7, 14, 12, 1, 3, 9, 5, 0, 15, 4, 8, 6, 2, 10),
        intArrayOf(6, 15, 14, 9, 11, 3, 0, 8, 12, 2, 13, 7, 1, 4, 10, 5),
        intArrayOf(10, 2, 8, 4, 7, 6, 1, 5, 15, 11, 9, 14, 3, 12, 13, 0)
    )

    private val POLY_P = BigInteger.ONE.shiftLeft(130).subtract(BigInteger.valueOf(5))
    private val POLY_MASK_128 = BigInteger.ONE.shiftLeft(128).subtract(BigInteger.ONE)
    private val CURVE_P = BigInteger.ONE.shiftLeft(255).subtract(BigInteger.valueOf(19))
    private val CURVE_A24 = BigInteger.valueOf(121665)

    private val CONSTRUCTION = "Noise_IKpsk2_25519_ChaChaPoly_BLAKE2s".toByteArray(Charsets.US_ASCII)
    private val IDENTIFIER = "WireGuard v1 zx2c4 Jason@zx2c4.com".toByteArray(Charsets.US_ASCII)
    private val LABEL_MAC1 = "mac1----".toByteArray(Charsets.US_ASCII)

    private val random = SecureRandom()
    private val lastTimestamp = AtomicLong()

    fun blake2sHash(data: ByteArray, outLen: Int = 32, key: ByteArray = ByteArray(0)): ByteArray {
        require(outLen in 1..32)
        require(key.size <= 32)

        val h = BLAKE2S_IV.copyOf()
        h[0] = h[0] xor (0x01010000 or (key.size shl 8) or outLen)

        val input = if (key.isEmpty()) data else key.copyOf(BLOCK_SIZE) + data
        val v = IntArray(16)
        val m = IntArray(16)
        var counter = 0L
        var offset = 0
        while (input.size - offset > BLOCK_SIZE) {
            counter += BLOCK_SIZE
            blake2sCompress(h, input, offset, counter, false, v, m)
            offset += BLOCK_SIZE
        }
        val last = ByteArray(BLOCK_SIZE)
        val remaining = input.size - offset
        System.arraycopy(input, offset, last, 0, remaining)
        counter += remaining
        blake2sCompress(h, last, 0, counter, true, v, m)

        val out = ByteArray(32)
        for (i in 0 until 8) {
            out[i * 4] = h[i].toByte()
            out[i * 4 + 1] = (h[i] ushr 8).toByte()
            out[i * 4 + 2] = (h[i] ushr 16).toByte()
            out[i * 4 + 3] = (h[i] ushr 24).toByte()
        }
        return if (outLen == 32) out else out.copyOf(outLen)
    }

    fun blake2sHmac(key: ByteArray, data: ByteArray): ByteArray {
        val k = (if (key.size > BLOCK_SIZE) blake2sHash(key) else key).copyOf(BLOCK_SIZE)
        val inner = ByteArray(BLOCK_SIZE) { (k[it].toInt() xor 0x36).toByte() }
        val outer = ByteArray(BLOCK_SIZE) { (k[it].toInt() xor 0x5C).toByte() }
        return blake2sHash(outer + blake2sHash(inner + data))
    }

    fun blake2sKdf(chainingKey: ByteArray, input: ByteArray, n: Int): List<ByteArray> {
        val prk = blake2sHmac(chainingKey, input)
        val outputs = ArrayList<ByteArray>(n)
        var previous = ByteArray(0)
        for (i in 1..n) {
            previous = blake2sHmac(prk, previous + byteArrayOf(i.toByte()))
            outputs += previous
        }
        return outputs
    }

    fun chacha20Block(key: ByteArray, counter: Int, nonce: ByteArray): ByteArray {
        val state = IntArray(16)
        state[0] = 0x61707865
        state[1] = 0x3320646E
        state[2] = 0x79622D32
        state[3] = 0x6B206574
        for (i in 0 until 8) state[4 + i] = le32(key, i * 4)
        state[12] = counter
        for (i in 0 until 3) state[13 + i] = le32(nonce, i * 4)

        val x = state.copyOf()
        repeat(10) {
            quarter(x, 0, 4, 8, 12)
            quarter(x, 1, 5, 9, 13)
            quarter(x, 2, 6, 10, 14)
            quarter(x, 3, 7, 11, 15)
            quarter(x, 0, 5, 10, 15)
            quarter(x, 1, 6, 11, 12)
            quarter(x, 2, 7, 8, 13)
            quarter(x, 3, 4, 9, 14)
        }
        val out = ByteArray(64)
        for (i in 0 until 16) {
            val w = x[i] + state[i]
            out[i * 4] = w.toByte()
            out[i * 4 + 1] = (w ushr 8).toByte()
            out[i * 4 + 2] = (w ushr 16).toByte()
            out[i * 4 + 3] = (w ushr 24).toByte()
        }
        return out
    }

    fun poly1305Mac(key: ByteArray, message: ByteArray): ByteArray {
        val rBytes = key.copyOfRange(0, 16)
        for (i in intArrayOf(3, 7, 11, 15)) rBytes[i] = (rBytes[i].toInt() and 0x0F).toByte()
        for (i in intArrayOf(4, 8, 12)) rBytes[i] = (rBytes[i].toInt() and 0xFC).toByte()
        val r = leBigInt(rBytes, 0, 16)
        val s = leBigInt(key, 16, 32)

        var acc = BigInteger.ZERO
        var i = 0
        while (i < message.size) {
            val end = minOf(i + 16, message.size)
            val n = leBigInt(message, i, end).setBit(8 * (end - i))
            acc = acc.add(n).multiply(r).mod(POLY_P)
            i = end
        }
        acc = acc.add(s).and(POLY_MASK_128)
        return toLeFixed(acc, 16)
    }

    fun chachaPolySeal(key: ByteArray, counter: Long, plaintext: ByteArray, aad: ByteArray): ByteArray {
        val nonce = ByteArray(12)
        for (i in 0 until 8) nonce[4 + i] = (counter ushr (8 * i)).toByte()
        return chachaPolySeal(key, nonce, plaintext, aad)
    }

    fun chachaPolySeal(key: ByteArray, nonce: ByteArray, plaintext: ByteArray, aad: ByteArray): ByteArray {
        require(key.size == 32 && nonce.size == 12)
        val polyKey = chacha20Block(key, 0, nonce).copyOf(32)
        val ciphertext = ByteArray(plaintext.size)
        var counter = 1
        var offset = 0
        while (offset < plaintext.size) {
            val ks = chacha20Block(key, counter++, nonce)
            val n = minOf(64, plaintext.size - offset)
            for (j in 0 until n) ciphertext[offset + j] = (plaintext[offset + j].toInt() xor ks[j].toInt()).toByte()
            offset += n
        }
        val aadPad = ByteArray((16 - aad.size % 16) % 16)
        val ctPad = ByteArray((16 - ciphertext.size % 16) % 16)
        val macInput = aad + aadPad + ciphertext + ctPad + le64(aad.size.toLong()) + le64(ciphertext.size.toLong())
        return ciphertext + poly1305Mac(polyKey, macInput)
    }

    fun generatePrivateKey(): ByteArray = ByteArray(32).also {
        random.nextBytes(it)
        clamp(it)
    }

    fun x25519Dh(privateKey: ByteArray, publicKey: ByteArray? = null): ByteArray {
        val k = privateKey.copyOf(32).also(::clamp)
        val u = if (publicKey == null || publicKey.isEmpty()) {
            BigInteger.valueOf(9)
        } else {
            val uBytes = publicKey.copyOf(32)
            uBytes[31] = (uBytes[31].toInt() and 0x7F).toByte()
            leBigInt(uBytes, 0, 32).mod(CURVE_P)
        }

        val x1 = u
        var x2 = BigInteger.ONE
        var z2 = BigInteger.ZERO
        var x3 = u
        var z3 = BigInteger.ONE
        var swap = 0

        for (t in 254 downTo 0) {
            val kt = (k[t ushr 3].toInt() ushr (t and 7)) and 1
            swap = swap xor kt
            if (swap != 0) {
                var tmp = x2; x2 = x3; x3 = tmp
                tmp = z2; z2 = z3; z3 = tmp
            }
            swap = kt

            val a = x2.add(z2).mod(CURVE_P)
            val aa = a.multiply(a).mod(CURVE_P)
            val b = x2.subtract(z2).mod(CURVE_P)
            val bb = b.multiply(b).mod(CURVE_P)
            val e = aa.subtract(bb).mod(CURVE_P)
            val c = x3.add(z3).mod(CURVE_P)
            val d = x3.subtract(z3).mod(CURVE_P)
            val da = d.multiply(a).mod(CURVE_P)
            val cb = c.multiply(b).mod(CURVE_P)
            val sum = da.add(cb).mod(CURVE_P)
            val diff = da.subtract(cb).mod(CURVE_P)
            x3 = sum.multiply(sum).mod(CURVE_P)
            z3 = x1.multiply(diff.multiply(diff).mod(CURVE_P)).mod(CURVE_P)
            x2 = aa.multiply(bb).mod(CURVE_P)
            z2 = e.multiply(aa.add(CURVE_A24.multiply(e).mod(CURVE_P)).mod(CURVE_P)).mod(CURVE_P)
        }

        if (swap != 0) {
            var tmp = x2; x2 = x3; x3 = tmp
            tmp = z2; z2 = z3; z3 = tmp
        }

        val result = x2.multiply(z2.modPow(CURVE_P.subtract(BigInteger.valueOf(2)), CURVE_P)).mod(CURVE_P)
        return toLeFixed(result, 32)
    }

    fun tai64n(): ByteArray {
        val nowNanos = System.currentTimeMillis() * 1_000_000L
        val stamp = lastTimestamp.updateAndGet { maxOf(it + 1, nowNanos) }
        return ByteBuffer.allocate(12)
            .putLong(0x400000000000000AL + stamp / 1_000_000_000L)
            .putInt((stamp % 1_000_000_000L).toInt())
            .array()
    }

    fun buildWgInitiation(
        staticPrivate: ByteArray,
        staticPublic: ByteArray,
        peerPublic: ByteArray,
        senderIndex: Int,
        ephemeralPrivate: ByteArray = generatePrivateKey(),
        timestamp: ByteArray = tai64n()
    ): ByteArray {
        var chainingKey = blake2sHash(CONSTRUCTION)
        var hash = blake2sHash(chainingKey + IDENTIFIER)
        hash = blake2sHash(hash + peerPublic)

        val ephemeralPublic = x25519Dh(ephemeralPrivate, null)
        chainingKey = blake2sKdf(chainingKey, ephemeralPublic, 1)[0]
        hash = blake2sHash(hash + ephemeralPublic)

        val kdf1 = blake2sKdf(chainingKey, x25519Dh(ephemeralPrivate, peerPublic), 2)
        val encryptedStatic = chachaPolySeal(kdf1[1], 0L, staticPublic, hash)
        hash = blake2sHash(hash + encryptedStatic)

        val tsKey = blake2sKdf(kdf1[0], x25519Dh(staticPrivate, peerPublic), 2)[1]
        val encryptedTimestamp = chachaPolySeal(tsKey, 0L, timestamp, hash)

        val msg = ByteBuffer.allocate(INITIATION_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        msg.putInt(1)
        msg.putInt(senderIndex)
        msg.put(ephemeralPublic)
        msg.put(encryptedStatic)
        msg.put(encryptedTimestamp)
        val bytes = msg.array()
        val mac1Key = blake2sHash(LABEL_MAC1 + peerPublic)
        val mac1 = blake2sHash(bytes.copyOfRange(0, 116), outLen = 16, key = mac1Key)
        System.arraycopy(mac1, 0, bytes, 116, 16)
        return bytes
    }

    fun isWgReplyTo(packet: ByteArray, length: Int, senderIndex: Int): Boolean {
        val le = ByteBuffer.wrap(packet, 0, length).order(ByteOrder.LITTLE_ENDIAN)
        return when {
            length == RESPONSE_SIZE && packet[0].toInt() == 2 -> le.getInt(8) == senderIndex
            length == COOKIE_REPLY_SIZE && packet[0].toInt() == 3 -> le.getInt(4) == senderIndex
            else -> false
        }
    }

    private fun clamp(key: ByteArray) {
        key[0] = (key[0].toInt() and 248).toByte()
        key[31] = ((key[31].toInt() and 127) or 64).toByte()
    }

    private fun blake2sCompress(h: IntArray, block: ByteArray, off: Int, counter: Long, last: Boolean, v: IntArray, m: IntArray) {
        for (i in 0 until 16) m[i] = le32(block, off + i * 4)
        for (i in 0 until 8) {
            v[i] = h[i]
            v[i + 8] = BLAKE2S_IV[i]
        }
        v[12] = v[12] xor counter.toInt()
        v[13] = v[13] xor (counter ushr 32).toInt()
        if (last) v[14] = v[14].inv()

        for (round in 0 until 10) {
            val s = BLAKE2S_SIGMA[round]
            mix(v, 0, 4, 8, 12, m[s[0]], m[s[1]])
            mix(v, 1, 5, 9, 13, m[s[2]], m[s[3]])
            mix(v, 2, 6, 10, 14, m[s[4]], m[s[5]])
            mix(v, 3, 7, 11, 15, m[s[6]], m[s[7]])
            mix(v, 0, 5, 10, 15, m[s[8]], m[s[9]])
            mix(v, 1, 6, 11, 12, m[s[10]], m[s[11]])
            mix(v, 2, 7, 8, 13, m[s[12]], m[s[13]])
            mix(v, 3, 4, 9, 14, m[s[14]], m[s[15]])
        }
        for (i in 0 until 8) h[i] = h[i] xor v[i] xor v[i + 8]
    }

    private fun mix(v: IntArray, a: Int, b: Int, c: Int, d: Int, x: Int, y: Int) {
        v[a] += v[b] + x
        v[d] = Integer.rotateRight(v[d] xor v[a], 16)
        v[c] += v[d]
        v[b] = Integer.rotateRight(v[b] xor v[c], 12)
        v[a] += v[b] + y
        v[d] = Integer.rotateRight(v[d] xor v[a], 8)
        v[c] += v[d]
        v[b] = Integer.rotateRight(v[b] xor v[c], 7)
    }

    private fun quarter(x: IntArray, a: Int, b: Int, c: Int, d: Int) {
        x[a] += x[b]
        x[d] = Integer.rotateLeft(x[d] xor x[a], 16)
        x[c] += x[d]
        x[b] = Integer.rotateLeft(x[b] xor x[c], 12)
        x[a] += x[b]
        x[d] = Integer.rotateLeft(x[d] xor x[a], 8)
        x[c] += x[d]
        x[b] = Integer.rotateLeft(x[b] xor x[c], 7)
    }

    private fun le32(b: ByteArray, off: Int): Int =
        (b[off].toInt() and 0xFF) or
            ((b[off + 1].toInt() and 0xFF) shl 8) or
            ((b[off + 2].toInt() and 0xFF) shl 16) or
            ((b[off + 3].toInt() and 0xFF) shl 24)

    private fun le64(v: Long): ByteArray = ByteArray(8) { (v ushr (8 * it)).toByte() }

    private fun leBigInt(b: ByteArray, from: Int, to: Int): BigInteger =
        BigInteger(1, ByteArray(to - from) { b[to - 1 - it] })

    private fun toLeFixed(v: BigInteger, size: Int): ByteArray {
        val be = v.toByteArray()
        val out = ByteArray(size)
        for (j in 0 until size) {
            val idx = be.size - 1 - j
            out[j] = if (idx >= 0) be[idx] else 0
        }
        return out
    }
}

object PacketDisguise {
    private const val MIN_QUIC_DATAGRAM = 1200
    private const val PN_LENGTH = 4
    private const val TAG_LENGTH = 16
    private val QUIC_INITIAL_SALT_V1 = hexToBytes("38762cf7f55934b34d179ae6a4c80cadccbb7f0a")
    private val random = SecureRandom()

    val domesticSnis = listOf(
        "digikala.com",
        "aparat.com",
        "divar.ir",
        "snapp.ir",
        "torob.com",
        "arvancloud.ir",
        "shaparak.ir",
        "telewebion.com",
        "rubika.ir",
        "eitaa.com"
    )

    private val sipHosts = listOf(
        "sip.irancell.ir",
        "sip.tci.ir",
        "sip.shatel.ir",
        "voip.ms"
    )

    data class QuicInitialKeys(val key: ByteArray, val iv: ByteArray, val hp: ByteArray)

    fun deriveQuicInitialKeys(dcid: ByteArray): QuicInitialKeys {
        val initialSecret = hmacSha256(QUIC_INITIAL_SALT_V1, dcid)
        val clientSecret = expandLabel(initialSecret, "client in", 32)
        return QuicInitialKeys(
            key = expandLabel(clientSecret, "quic key", 16),
            iv = expandLabel(clientSecret, "quic iv", 12),
            hp = expandLabel(clientSecret, "quic hp", 16)
        )
    }

    fun buildQuicInitial(sni: String? = null): ByteArray {
        val target = sni?.takeIf { it.isNotBlank() } ?: domesticSnis[random.nextInt(domesticSnis.size)]
        val dcid = ByteArray(8).also(random::nextBytes)
        val keys = deriveQuicInitialKeys(dcid)
        val crypto = cryptoFrame(clientHello(target))
        val hdrPrefix = ByteArrayOutputStream().apply {
            write(0xC0 or (PN_LENGTH - 1))
            write(byteArrayOf(0, 0, 0, 1))
            write(dcid.size)
            write(dcid)
            write(0)
            write(0)
        }.toByteArray()

        val payloadLen = MIN_QUIC_DATAGRAM - hdrPrefix.size - 2 - PN_LENGTH - TAG_LENGTH
        val payload = crypto.copyOf(payloadLen)
        val header = hdrPrefix + varint(PN_LENGTH + payload.size + TAG_LENGTH, 2) + ByteArray(PN_LENGTH)

        val nonce = keys.iv.copyOf()
        val pnOffset = header.size - PN_LENGTH
        for (i in 0 until PN_LENGTH) {
            nonce[nonce.size - PN_LENGTH + i] =
                (nonce[nonce.size - PN_LENGTH + i].toInt() xor header[pnOffset + i].toInt()).toByte()
        }

        val aead = Cipher.getInstance("AES/GCM/NoPadding")
        aead.init(Cipher.ENCRYPT_MODE, SecretKeySpec(keys.key, "AES"), GCMParameterSpec(TAG_LENGTH * 8, nonce))
        aead.updateAAD(header)
        val ciphertext = aead.doFinal(payload)

        val sample = ciphertext.copyOfRange(4 - PN_LENGTH, 4 - PN_LENGTH + 16)
        val ecb = Cipher.getInstance("AES/ECB/NoPadding")
        ecb.init(Cipher.ENCRYPT_MODE, SecretKeySpec(keys.hp, "AES"))
        val mask = ecb.doFinal(sample)

        header[0] = (header[0].toInt() xor (mask[0].toInt() and 0x0F)).toByte()
        for (i in 0 until PN_LENGTH) {
            header[pnOffset + i] = (header[pnOffset + i].toInt() xor mask[1 + i].toInt()).toByte()
        }
        return header + ciphertext
    }

    fun buildStunBindingRequest(): ByteArray {
        val txId = ByteArray(12).also(random::nextBytes)
        val attrs = ByteArrayOutputStream()
        fun attr(type: Int, value: ByteArray) {
            attrs.write(ByteBuffer.allocate(4).putShort(type.toShort()).putShort(value.size.toShort()).array())
            attrs.write(value)
            repeat((4 - value.size % 4) % 4) { attrs.write(0) }
        }
        attr(0x0006, "${randomToken(4)}:${randomToken(4)}".toByteArray(Charsets.US_ASCII))
        attr(0x802A, ByteArray(8).also(random::nextBytes))
        attr(0x0024, ByteBuffer.allocate(4).putInt(0x6E7F00FF - random.nextInt(0x100)).array())

        fun header(len: Int) = ByteBuffer.allocate(20)
            .putShort(0x0001)
            .putShort(len.toShort())
            .putInt(0x2112A442)
            .put(txId)
            .array()

        val beforeIntegrity = attrs.toByteArray()
        val integrity = Mac.getInstance("HmacSHA1").run {
            init(SecretKeySpec(randomToken(22).toByteArray(Charsets.US_ASCII), "HmacSHA1"))
            doFinal(header(beforeIntegrity.size + 24) + beforeIntegrity)
        }
        attr(0x0008, integrity)

        val beforeFp = attrs.toByteArray()
        val crc = CRC32().apply { update(header(beforeFp.size + 8) + beforeFp) }.value
        attr(0x8028, ByteBuffer.allocate(4).putInt((crc xor 0x5354554EL).toInt()).array())

        val body = attrs.toByteArray()
        return header(body.size) + body
    }

    fun buildDnsQuery(domain: String? = null): ByteArray {
        val target = domain?.trim()?.trimEnd('.')?.takeIf { it.isNotEmpty() }
            ?: domesticSnis[random.nextInt(domesticSnis.size)]
        val out = ByteArrayOutputStream()
        out.write(
            ByteBuffer.allocate(12)
                .putShort(random.nextInt(0x10000).toShort())
                .putShort(0x0120)
                .putShort(1).putShort(0).putShort(0).putShort(1)
                .array()
        )
        for (label in target.split('.')) {
            val lb = label.toByteArray(Charsets.US_ASCII)
            out.write(lb.size)
            out.write(lb)
        }
        out.write(0)
        out.write(byteArrayOf(0, if (random.nextBoolean()) 1 else 65, 0, 1))
        out.write(byteArrayOf(0, 0, 41, 0x04, 0xD0.toByte(), 0, 0, 0, 0, 0, 0))
        return out.toByteArray()
    }

    fun buildSipOptions(): ByteArray {
        val user = 1000 + random.nextInt(9000)
        val host = sipHosts[random.nextInt(sipHosts.size)]
        val localIp = "192.168.${1 + random.nextInt(254)}.${2 + random.nextInt(252)}"
        val cseq = 1 + random.nextInt(499)
        return buildString {
            append("OPTIONS sip:$host SIP/2.0\r\n")
            append("Via: SIP/2.0/UDP $localIp:5060;rport;branch=z9hG4bK${randomToken(10)}\r\n")
            append("Max-Forwards: 70\r\n")
            append("From: <sip:user$user@$host>;tag=${randomToken(8)}\r\n")
            append("To: <sip:user$user@$host>\r\n")
            append("Call-ID: ${randomToken(16)}@$localIp\r\n")
            append("CSeq: $cseq OPTIONS\r\n")
            append("Contact: <sip:user$user@$localIp:5060>\r\n")
            append("User-Agent: MicroSIP/3.21.4\r\n")
            append("Accept: application/sdp\r\n")
            append("Content-Length: 0\r\n\r\n")
        }.toByteArray(Charsets.US_ASCII)
    }

    fun buildFirstPacket(kind: DisguiseKind, sni: String? = null): ByteArray? = when (kind) {
        DisguiseKind.QUIC -> buildQuicInitial(sni)
        DisguiseKind.STUN -> buildStunBindingRequest()
        DisguiseKind.DNS -> buildDnsQuery(sni)
        DisguiseKind.SIP -> buildSipOptions()
        DisguiseKind.HEAVY -> null
    }

    fun buildXrayNoises(kind: DisguiseKind, sni: String? = null): List<IspNoiseRule> {
        if (kind == DisguiseKind.HEAVY) {
            return List(8) { IspNoiseRule("rand", "24-420", "4-14") }
        }
        val list = mutableListOf<IspNoiseRule>()
        buildFirstPacket(kind, sni)?.takeIf { it.isNotEmpty() }?.let {
            list.add(IspNoiseRule("base64", Base64.getEncoder().encodeToString(it), "8-15"))
        }
        val count = 3 + random.nextInt(2)
        repeat(count) {
            val jmin = 40 + random.nextInt(25)
            val jmax = jmin + 20 + random.nextInt(41)
            list.add(IspNoiseRule("rand", "$jmin-$jmax", "6-16"))
        }
        return list
    }

    private fun hmacSha256(key: ByteArray, data: ByteArray): ByteArray =
        Mac.getInstance("HmacSHA256").run {
            init(SecretKeySpec(key, "HmacSHA256"))
            doFinal(data)
        }

    private fun expandLabel(secret: ByteArray, label: String, length: Int): ByteArray {
        val fullLabel = "tls13 $label".toByteArray(Charsets.US_ASCII)
        val info = ByteBuffer.allocate(4 + fullLabel.size)
            .putShort(length.toShort())
            .put(fullLabel.size.toByte())
            .put(fullLabel)
            .put(0)
            .array()
        return hmacSha256(secret, info + byteArrayOf(1)).copyOf(length)
    }

    private fun cryptoFrame(data: ByteArray): ByteArray =
        byteArrayOf(0x06) + varint(0) + varint(data.size) + data

    private fun clientHello(sni: String): ByteArray {
        val extensions = ByteArrayOutputStream()
        fun ext(type: Int, body: ByteArray) {
            extensions.write(u16(type))
            extensions.write(u16(body.size))
            extensions.write(body)
        }
        val name = sni.toByteArray(Charsets.US_ASCII)
        ext(0x0000, u16(name.size + 3) + byteArrayOf(0) + u16(name.size) + name)
        ext(0x000A, u16(6) + u16(0x001D) + u16(0x0017) + u16(0x0018))
        val sigAlgs = intArrayOf(0x0403, 0x0804, 0x0401, 0x0503, 0x0805, 0x0501, 0x0806, 0x0601)
        ext(0x000D, u16(sigAlgs.size * 2) + sigAlgs.fold(ByteArray(0)) { acc, a -> acc + u16(a) })
        ext(0x0010, u16(3) + byteArrayOf(2) + "h3".toByteArray(Charsets.US_ASCII))
        ext(0x002B, byteArrayOf(2) + u16(0x0304))
        ext(0x002D, byteArrayOf(1, 1))
        val share = ByteArray(32).also(random::nextBytes)
        ext(0x0033, u16(36) + u16(0x001D) + u16(32) + share)
        ext(0x0039, transportParameters())

        val body = ByteArrayOutputStream().apply {
            write(u16(0x0303))
            write(ByteArray(32).also(random::nextBytes))
            write(0)
            write(u16(6))
            write(u16(0x1301))
            write(u16(0x1302))
            write(u16(0x1303))
            write(1)
            write(0)
            write(u16(extensions.size()))
            write(extensions.toByteArray())
        }.toByteArray()
        return byteArrayOf(1, (body.size shr 16).toByte(), (body.size shr 8).toByte(), body.size.toByte()) + body
    }

    private fun transportParameters(): ByteArray {
        fun param(id: Int, value: Long) = varint(id) + varint(varint(value).size) + varint(value)
        return param(0x01, 30_000) +
            param(0x03, 1472) +
            param(0x04, 15_728_640) +
            param(0x05, 6_291_456) +
            param(0x06, 6_291_456) +
            param(0x07, 6_291_456) +
            param(0x08, 100) +
            param(0x09, 103) +
            varint(0x0F) + varint(0)
    }

    private fun u16(v: Int) = byteArrayOf((v shr 8).toByte(), v.toByte())
    private fun varint(v: Int, forceLength: Int = 0) = varint(v.toLong(), forceLength)

    private fun varint(v: Long, forceLength: Int = 0): ByteArray {
        val length = when {
            forceLength != 0 -> forceLength
            v < 0x40 -> 1
            v < 0x4000 -> 2
            v < 0x40000000 -> 4
            else -> 8
        }
        val prefix = when (length) { 1 -> 0x00; 2 -> 0x40; 4 -> 0x80; else -> 0xC0 }
        val out = ByteArray(length) { (v ushr (8 * (length - 1 - it))).toByte() }
        out[0] = (out[0].toInt() or prefix).toByte()
        return out
    }

    private fun randomToken(length: Int): String {
        val alphabet = "abcdefghijklmnopqrstuvwxyz0123456789"
        return String(CharArray(length) { alphabet[random.nextInt(alphabet.length)] })
    }

    private fun hexToBytes(hex: String): ByteArray =
        ByteArray(hex.length / 2) { hex.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
}

object SplitHello {
    fun splitClientHello(data: ByteArray): Pair<ByteArray, ByteArray>? {
        if (data.size < 6 || data[0].toInt() != 0x16 || data[1].toInt() != 0x03) return null
        val recordLength = ((data[3].toInt() and 0xFF) shl 8) or (data[4].toInt() and 0xFF)
        if (data.size < 5 + recordLength || recordLength < 2) return null
        val payload = data.copyOfRange(5, 5 + recordLength)
        val rest = data.copyOfRange(5 + recordLength, data.size)
        val cut = (sniOffset(payload)?.plus(2) ?: (recordLength / 2)).coerceIn(1, recordLength - 1)

        fun record(body: ByteArray) =
            byteArrayOf(0x16, data[1], data[2], (body.size shr 8).toByte(), body.size.toByte()) + body
        return record(payload.copyOfRange(0, cut)) to (record(payload.copyOfRange(cut, payload.size)) + rest)
    }

    private fun sniOffset(hello: ByteArray): Int? {
        fun u8(i: Int) = hello[i].toInt() and 0xFF
        fun u16(i: Int) = (u8(i) shl 8) or u8(i + 1)
        return try {
            if (u8(0) != 0x01) return null
            var p = 4 + 2 + 32
            p += 1 + u8(p)
            p += 2 + u16(p)
            p += 1 + u8(p)
            val end = p + 2 + u16(p)
            p += 2
            while (p + 4 <= end) {
                val type = u16(p)
                val length = u16(p + 2)
                if (type == 0x0000 && length >= 5) return p + 4 + 5
                p += 4 + length
            }
            null
        } catch (_: IndexOutOfBoundsException) {
            null
        }
    }
}

class SplitHelloSslSocketFactory(
    private val socketProtector: ((Socket) -> Unit)? = null
) : SSLSocketFactory() {
    private val delegate = HttpsURLConnection.getDefaultSSLSocketFactory()

    override fun getDefaultCipherSuites(): Array<String> = delegate.defaultCipherSuites
    override fun getSupportedCipherSuites(): Array<String> = delegate.supportedCipherSuites

    override fun createSocket(s: Socket, host: String, port: Int, autoClose: Boolean): Socket {
        return delegate.createSocket(SplitSocketWrapper(s), host, port, autoClose)
    }

    override fun createSocket(host: String, port: Int): Socket {
        val raw = Socket().apply {
            tcpNoDelay = true
            socketProtector?.invoke(this)
            connect(InetSocketAddress(host, port), 5000)
        }
        return delegate.createSocket(SplitSocketWrapper(raw), host, port, true)
    }

    override fun createSocket(host: String, port: Int, localHost: InetAddress?, localPort: Int): Socket {
        val raw = Socket().apply {
            tcpNoDelay = true
            socketProtector?.invoke(this)
            if (localHost != null) bind(InetSocketAddress(localHost, localPort))
            connect(InetSocketAddress(host, port), 5000)
        }
        return delegate.createSocket(SplitSocketWrapper(raw), host, port, true)
    }

    override fun createSocket(host: InetAddress, port: Int): Socket =
        createSocket(host.hostAddress ?: "", port)

    override fun createSocket(address: InetAddress, port: Int, localAddress: InetAddress?, localPort: Int): Socket =
        createSocket(address.hostAddress ?: "", port, localAddress, localPort)

    private class SplitSocketWrapper(private val inner: Socket) : Socket() {
        private var wrappedOut: OutputStream? = null
        override fun getOutputStream(): OutputStream =
            wrappedOut ?: SplitOutputStream(inner.getOutputStream(), inner).also { wrappedOut = it }
        override fun getInputStream(): InputStream = inner.getInputStream()
        override fun getInetAddress(): InetAddress? = inner.inetAddress
        override fun getPort(): Int = inner.port
        override fun getLocalAddress(): InetAddress = inner.localAddress
        override fun getLocalPort(): Int = inner.localPort
        override fun isConnected(): Boolean = inner.isConnected
        override fun isClosed(): Boolean = inner.isClosed
        override fun close() = inner.close()
        override fun setSoTimeout(timeout: Int) { inner.soTimeout = timeout }
        override fun getSoTimeout(): Int = inner.soTimeout
        override fun setTcpNoDelay(on: Boolean) { inner.tcpNoDelay = on }
        override fun getTcpNoDelay(): Boolean = inner.tcpNoDelay
    }

    private class SplitOutputStream(out: OutputStream, private val socket: Socket) : FilterOutputStream(out) {
        private var first = true
        override fun write(b: ByteArray, off: Int, len: Int) {
            if (!first) {
                out.write(b, off, len)
                return
            }
            first = false
            val split = SplitHello.splitClientHello(b.copyOfRange(off, off + len))
            if (split == null) {
                out.write(b, off, len)
                return
            }
            socket.tcpNoDelay = true
            out.write(split.first)
            out.flush()
            try { Thread.sleep(20) } catch (_: InterruptedException) {}
            out.write(split.second)
            out.flush()
        }
    }
}

object TelegramMtprotoProbe {
    const val PORT = 443
    private const val ABRIDGED_MARKER = 0xEF
    private const val REQ_PQ_MULTI = 0xBE7E8EF1.toInt()
    private const val RES_PQ = 0x05162463
    private val random = SecureRandom()

    val dcAddresses = listOf(
        "149.154.175.53",
        "149.154.167.51",
        "149.154.175.100",
        "149.154.167.91",
        "91.108.56.130"
    )

    fun buildReqPqPacket(nowMs: Long): ByteArray {
        val body = ByteBuffer.allocate(40).order(ByteOrder.LITTLE_ENDIAN)
        body.putLong(0L)
        body.putLong(((nowMs / 1000L) shl 32) or (((nowMs % 1000L) * 4_000_000L) and 0xFFFFFFFCL))
        body.putInt(20)
        body.putInt(REQ_PQ_MULTI)
        body.put(ByteArray(16).also(random::nextBytes))
        return byteArrayOf(ABRIDGED_MARKER.toByte(), (body.capacity() / 4).toByte()) + body.array()
    }

    fun isResPq(payload: ByteArray): Boolean {
        if (payload.size < 24) return false
        return ByteBuffer.wrap(payload).order(ByteOrder.LITTLE_ENDIAN).getInt(20) == RES_PQ
    }

    fun probeDcViaSocks5(socksPort: Int, dcIp: String, timeoutMs: Int = 3000): Long {
        if (socksPort <= 0) return 0L
        return try {
            Socket().use { s ->
                s.tcpNoDelay = true
                s.connect(InetSocketAddress("127.0.0.1", socksPort), timeoutMs)
                s.soTimeout = timeoutMs
                val out = s.getOutputStream()
                val inp = DataInputStream(s.getInputStream())

                out.write(byteArrayOf(0x05, 0x01, 0x00))
                out.flush()
                if (inp.readUnsignedByte() != 0x05 || inp.readUnsignedByte() != 0x00) return 0L

                val addrBytes = InetAddress.getByName(dcIp).address
                if (addrBytes.size != 4) return 0L
                val req = ByteArray(10)
                req[0] = 0x05
                req[1] = 0x01
                req[3] = 0x01
                System.arraycopy(addrBytes, 0, req, 4, 4)
                req[8] = (PORT shr 8).toByte()
                req[9] = (PORT and 0xFF).toByte()
                out.write(req)
                out.flush()

                if (inp.readUnsignedByte() != 0x05 || inp.readUnsignedByte() != 0x00) return 0L
                inp.readUnsignedByte()
                val atyp = inp.readUnsignedByte()
                val skip = when (atyp) {
                    0x01 -> 4
                    0x04 -> 16
                    0x03 -> inp.readUnsignedByte()
                    else -> return 0L
                }
                inp.skipBytes(skip + 2)

                val t0 = System.currentTimeMillis()
                out.write(buildReqPqPacket(System.currentTimeMillis()))
                out.flush()

                var words = inp.readUnsignedByte()
                if (words == 0x7F) {
                    words = inp.readUnsignedByte() or (inp.readUnsignedByte() shl 8) or (inp.readUnsignedByte() shl 16)
                }
                val byteLen = words * 4
                if (byteLen <= 0 || byteLen > 65536) return 0L
                val payload = ByteArray(byteLen)
                inp.readFully(payload)
                if (isResPq(payload)) (System.currentTimeMillis() - t0).coerceAtLeast(1L) else 0L
            }
        } catch (_: Exception) {
            0L
        }
    }

    suspend fun probeAnyDcViaSocks5(socksPort: Int, timeoutMs: Int = 3000): Long = coroutineScope {
        if (socksPort <= 0) return@coroutineScope 0L
        val channel = Channel<Long>(2)
        val targets = listOf(dcAddresses[1], dcAddresses[3])
        val jobs = targets.map { dc ->
            async(Dispatchers.IO) {
                val r = probeDcViaSocks5(socksPort, dc, timeoutMs)
                channel.trySend(r)
            }
        }
        var best = 0L
        repeat(targets.size) {
            val r = channel.receive()
            if (r > 0L) {
                best = r
                jobs.forEach { it.cancel() }
                return@coroutineScope best
            }
        }
        0L
    }
}

data class WarpRouteEntry(
    val endpoint: String,
    val disguise: DisguiseKind,
    val telegramVerified: Boolean,
    val okAtMs: Long,
    val failures: Int
)

class WarpRouteBook(
    private val routes: MutableList<WarpRouteEntry> = mutableListOf(),
    private val badFamilies: MutableMap<String, Long> = hashMapOf()
) {
    fun knownGood(nowMs: Long): List<WarpRouteEntry> = routes
        .filter { nowMs - it.okAtMs < ROUTE_TTL_MS }
        .sortedWith(
            compareByDescending<WarpRouteEntry> { it.telegramVerified }
                .thenBy { it.failures }
                .thenByDescending { it.okAtMs }
        )

    fun recordSuccess(endpoint: String, disguise: DisguiseKind, telegramVerified: Boolean, nowMs: Long) {
        routes.removeAll { it.endpoint.equals(endpoint, ignoreCase = true) && it.disguise == disguise }
        routes.add(WarpRouteEntry(endpoint, disguise, telegramVerified, nowMs, 0))
        val family = familyOf(endpoint)
        if (telegramVerified) {
            badFamilies.remove(family)
        } else {
            badFamilies[family] = nowMs
        }
        trim(nowMs)
    }

    fun recordFailure(endpoint: String, disguise: DisguiseKind) {
        val idx = routes.indexOfFirst { it.endpoint.equals(endpoint, ignoreCase = true) && it.disguise == disguise }
        if (idx < 0) return
        val cur = routes[idx]
        if (cur.failures + 1 >= MAX_FAILURES) {
            routes.removeAt(idx)
        } else {
            routes[idx] = cur.copy(failures = cur.failures + 1)
        }
    }

    fun markBadFamily(endpoint: String, nowMs: Long) {
        badFamilies[familyOf(endpoint)] = nowMs
    }

    fun isBadFamily(endpoint: String, nowMs: Long): Boolean {
        val at = badFamilies[familyOf(endpoint)] ?: return false
        return (nowMs - at) in 0 until BAD_FAMILY_TTL_MS
    }

    fun attemptOrder(hits: List<Pair<String, Long>>, nowMs: Long): List<Pair<String, Long>> {
        val perFamily = hits
            .groupBy { familyOf(it.first) }
            .values
            .map { group -> group.minBy { it.second } }
        val (bad, fresh) = perFamily.partition { isBadFamily(it.first, nowMs) }
        return fresh.sortedBy { it.second } + bad.sortedBy { it.second }
    }

    fun toJson(): String = JSONObject()
        .put("routes", JSONArray().apply {
            routes.forEach {
                put(
                    JSONObject()
                        .put("e", it.endpoint)
                        .put("d", it.disguise.name)
                        .put("t", it.telegramVerified)
                        .put("at", it.okAtMs)
                        .put("f", it.failures)
                )
            }
        })
        .put("bad", JSONObject().apply {
            badFamilies.forEach { (k, v) -> put(k, v) }
        })
        .toString()

    private fun trim(nowMs: Long) {
        routes.removeAll { nowMs - it.okAtMs >= ROUTE_TTL_MS }
        if (routes.size <= MAX_ROUTES) return
        val keep = knownGood(nowMs).take(MAX_ROUTES).toSet()
        routes.removeAll { it !in keep }
    }

    companion object {
        const val MAX_ROUTES = 6
        const val MAX_FAILURES = 3
        const val ROUTE_TTL_MS = 7L * 24 * 3600 * 1000
        const val BAD_FAMILY_TTL_MS = 24L * 3600 * 1000

        fun familyOf(endpoint: String): String {
            val s = endpoint.trim()
            if (s.isEmpty()) return "unknown"
            if (s.startsWith('[')) return "v6"
            val host = s.substringBeforeLast(':')
            val parts = host.split('.')
            return if (parts.size == 4) "${parts[0]}.${parts[1]}.${parts[2]}." else host.lowercase()
        }

        fun fromJson(json: String?): WarpRouteBook {
            if (json.isNullOrBlank()) return WarpRouteBook()
            return try {
                val root = JSONObject(json)
                val list = mutableListOf<WarpRouteEntry>()
                val arr = root.optJSONArray("routes")
                if (arr != null) {
                    for (i in 0 until arr.length()) {
                        val o = arr.optJSONObject(i) ?: continue
                        val ep = o.optString("e", "").trim()
                        if (ep.isEmpty()) continue
                        val d = runCatching { DisguiseKind.valueOf(o.optString("d", "QUIC")) }.getOrDefault(DisguiseKind.QUIC)
                        list.add(WarpRouteEntry(ep, d, o.optBoolean("t", false), o.optLong("at", 0L), o.optInt("f", 0)))
                    }
                }
                val bad = hashMapOf<String, Long>()
                val badObj = root.optJSONObject("bad")
                if (badObj != null) {
                    val keys = badObj.keys()
                    while (keys.hasNext()) {
                        val k = keys.next()
                        bad[k] = badObj.optLong(k, 0L)
                    }
                }
                WarpRouteBook(list, bad)
            } catch (_: Exception) {
                WarpRouteBook()
            }
        }
    }
}

class TunnelStallDetector(
    private val windowMs: Long = 20_000L,
    private val minTxBytes: Long = 4_096L,
    private val maxConsecutiveProbeFailures: Int = 2
) {
    private data class Sample(val atMs: Long, val rx: Long, val tx: Long)

    private val samples = ArrayDeque<Sample>()
    private var consecutiveFailures = 0

    fun reset() {
        samples.clear()
        consecutiveFailures = 0
    }

    fun recordProbeResult(ok: Boolean): Boolean {
        if (ok) {
            consecutiveFailures = 0
            return false
        }
        consecutiveFailures++
        return consecutiveFailures >= maxConsecutiveProbeFailures.coerceAtLeast(1)
    }

    fun updateTraffic(nowMs: Long, rxBytes: Long, txBytes: Long): Boolean {
        if (samples.isNotEmpty() && (rxBytes < samples.last().rx || txBytes < samples.last().tx)) {
            samples.clear()
        }
        samples.addLast(Sample(nowMs, rxBytes, txBytes))
        while (samples.size > 1 && nowMs - samples.first().atMs > windowMs) {
            samples.removeFirst()
        }
        val oldest = samples.first()
        if (nowMs - oldest.atMs < windowMs * 3 / 4) return false
        val sent = txBytes - oldest.tx
        val received = rxBytes - oldest.rx
        return sent >= minTxBytes && received == 0L
    }
}

object WarpHandshakeScanner {
    private val random = SecureRandom()

    fun probeEndpoint(
        ip: String,
        port: Int,
        privateKey: ByteArray,
        staticPublic: ByteArray,
        peerPublic: ByteArray,
        disguise: DisguiseKind,
        timeoutMs: Int = 1100,
        datagramProtector: ((DatagramSocket) -> Unit)? = null
    ): Long {
        return try {
            DatagramSocket().use { socket ->
                datagramProtector?.invoke(socket)
                socket.connect(InetSocketAddress(ip, port))
                PacketDisguise.buildFirstPacket(disguise)?.let {
                    socket.send(DatagramPacket(it, it.size))
                }
                repeat(3) {
                    val junk = ByteArray(40 + random.nextInt(57))
                    random.nextBytes(junk)
                    socket.send(DatagramPacket(junk, junk.size))
                }
                val senderIndex = random.nextInt()
                val initiation = WarpCrypto.buildWgInitiation(privateKey, staticPublic, peerPublic, senderIndex)
                val start = System.nanoTime()
                val deadline = start + timeoutMs * 1_000_000L
                socket.send(DatagramPacket(initiation, initiation.size))
                val buffer = ByteArray(512)
                var replyRtt = 0L
                while (replyRtt == 0L) {
                    val rem = ((deadline - System.nanoTime()) / 1_000_000L).toInt()
                    if (rem <= 0) break
                    socket.soTimeout = rem
                    val pkt = DatagramPacket(buffer, buffer.size)
                    try {
                        socket.receive(pkt)
                    } catch (_: SocketTimeoutException) {
                        break
                    }
                    if (WarpCrypto.isWgReplyTo(buffer, pkt.length, senderIndex)) {
                        replyRtt = ((System.nanoTime() - start) / 1_000_000L).coerceAtLeast(1L)
                    }
                }
                replyRtt
            }
        } catch (_: Exception) {
            0L
        }
    }
}
