package com.beshkan.app.engine

import android.os.ParcelFileDescriptor
import com.beshkan.app.core.ByeDpiNative
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.InetSocketAddress
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicLong

class UdpVoiceRelay(
    private val dnsService: CleanDnsService,
    private val scope: CoroutineScope,
    private val backendPortProvider: () -> Int,
    private val activeDomainsProvider: () -> Set<String>,
    private val telegramActiveProvider: () -> Boolean,
    private val quicDecoy: ByteArray,
    private val stunDecoy: ByteArray,
    private val dtlsDecoy: ByteArray,
    private val skipQuicDropProvider: () -> Boolean = { false }
) {
    private data class FlowKey(val dstHost: String, val dstPort: Int, val srcPort: Int)
    private data class FlowState(var lastDesyncMs: Long, var stunCount: Int, var dtlsDesynced: Boolean, var expiresAtMs: Long)

    private val flows = ConcurrentHashMap<FlowKey, FlowState>()
    private val desyncedPackets = AtomicLong(0L)
    private val discoveryPackets = AtomicLong(0L)
    private val stunPackets = AtomicLong(0L)
    private val dtlsPackets = AtomicLong(0L)
    private val dnsAnswered = AtomicLong(0L)

    fun resetCounters() {
        flows.clear()
        desyncedPackets.set(0L)
        discoveryPackets.set(0L)
        stunPackets.set(0L)
        dtlsPackets.set(0L)
        dnsAnswered.set(0L)
    }

    fun stats(): VoiceStats = VoiceStats(
        desyncedPackets.get(),
        discoveryPackets.get(),
        stunPackets.get(),
        dtlsPackets.get(),
        dnsAnswered.get()
    )

    data class VoiceStats(
        val packets: Long,
        val discovery: Long,
        val stun: Long,
        val dtls: Long,
        val dnsAnswered: Long
    )

    fun handleClientDatagram(
        clientSocket: DatagramSocket,
        upstreamSocket: DatagramSocket,
        packetData: ByteArray,
        packetLen: Int,
        clientEndpoint: InetSocketAddress
    ) {
        val parsed = parseSocks5UdpHeader(packetData, packetLen) ?: return
        val payload = packetData.copyOfRange(parsed.payloadOffset, packetLen)

        if (parsed.dstPort == 53) {
            scope.launch(Dispatchers.IO) {
                handleDnsQuery(clientSocket, clientEndpoint, parsed.rawHeader, payload)
            }
            return
        }

        if (!skipQuicDropProvider() && shouldDropQuic(parsed.dstHost, parsed.dstPort, payload)) {
            return
        }

        val immediateAddr = CleanDnsService.parseLiteralIPv4(parsed.dstHost)
            ?: if (parsed.dstHost.contains(':')) {
                try { InetAddress.getByName(parsed.dstHost) } catch (_: Exception) { null }
            } else {
                dnsService.getCachedIPv4(parsed.dstHost)
            }

        if (immediateAddr != null) {
            forwardDatagram(upstreamSocket, immediateAddr, parsed.dstHost, parsed.dstPort, clientEndpoint.port, payload)
        } else {
            scope.launch(Dispatchers.IO) {
                val resolved = dnsService.resolveIPv4Candidates(parsed.dstHost, backendPortProvider()).firstOrNull()
                    ?: return@launch
                forwardDatagram(upstreamSocket, resolved, parsed.dstHost, parsed.dstPort, clientEndpoint.port, payload)
            }
        }
    }

    private fun forwardDatagram(
        upstreamSocket: DatagramSocket,
        targetAddr: InetAddress,
        dstHost: String,
        dstPort: Int,
        srcPort: Int,
        payload: ByteArray
    ) {
        if (payload.isNotEmpty()) {
            maybeSendVoiceDecoys(upstreamSocket, targetAddr, dstHost, dstPort, srcPort, payload)
        }
        try {
            upstreamSocket.send(DatagramPacket(payload, payload.size, targetAddr, dstPort))
        } catch (_: Exception) {
        }
    }

    private suspend fun handleDnsQuery(
        clientSocket: DatagramSocket,
        clientEndpoint: InetSocketAddress,
        origSocksHeader: ByteArray,
        query: ByteArray
    ) {
        val question = CleanDnsService.tryExtractQuestion(query) ?: return
        val isActive = isManagedHost(question.qname)
        val response = when {
            question.qclass == 1 && question.qtype == 1 -> {
                val ips = dnsService.resolveIPv4Candidates(question.qname, backendPortProvider())
                if (ips.isEmpty()) return
                CleanDnsService.buildDnsResponse(query, ips, emptyNoError = false)
            }
            question.qclass == 1 && (question.qtype == 28 || question.qtype == 65 || question.qtype == 64) && isActive -> {
                CleanDnsService.buildDnsResponse(query, emptyList(), emptyNoError = true)
            }
            else -> {
                CleanDnsService.buildDnsResponse(query, emptyList(), emptyNoError = true)
            }
        } ?: return

        val framed = ByteArray(origSocksHeader.size + response.size)
        System.arraycopy(origSocksHeader, 0, framed, 0, origSocksHeader.size)
        System.arraycopy(response, 0, framed, origSocksHeader.size, response.size)
        try {
            clientSocket.send(DatagramPacket(framed, framed.size, clientEndpoint))
            dnsAnswered.incrementAndGet()
        } catch (_: Exception) {
        }
    }

    private fun isManagedHost(host: String): Boolean {
        if (BypassCatalog.isExcludedDirectDomain(host)) return false
        if (CleanDnsService.isDiscordManagedDomain(host)) return true
        return CleanDnsService.matchesAny(host, activeDomainsProvider())
    }

    private fun maybeSendVoiceDecoys(
        upstream: DatagramSocket,
        targetAddr: InetAddress,
        dstHost: String,
        dstPort: Int,
        srcPort: Int,
        payload: ByteArray
    ) {
        val isDiscovery = isDiscordDiscovery(payload)
        val isStun = isStunPacket(payload)
        val isDtls = isVoicePort(dstPort) && isDtlsHandshake(payload)
        if (!isDiscovery && !isStun && !isDtls) return

        val now = System.currentTimeMillis()
        val key = FlowKey(dstHost, dstPort, srcPort)
        if (flows.size > 512) {
            flows.entries.removeIf { it.value.expiresAtMs < now }
        }

        val state = flows[key]
        val shouldSend = when {
            isDiscovery -> {
                if (state == null || now - state.lastDesyncMs >= 400L) {
                    flows[key] = FlowState(now, state?.stunCount ?: 0, state?.dtlsDesynced ?: false, now + 180_000L)
                    true
                } else false
            }
            isStun -> {
                if (state == null || state.stunCount == 0) {
                    flows[key] = FlowState(now, 1, state?.dtlsDesynced ?: false, now + 180_000L)
                    true
                } else false
            }
            isDtls -> {
                if (state == null || !state.dtlsDesynced) {
                    flows[key] = FlowState(now, state?.stunCount ?: 0, true, now + 180_000L)
                    true
                } else false
            }
            else -> false
        }
        if (!shouldSend) return

        val hostIp = targetAddr.hostAddress ?: dstHost
        val decoyBytes = when {
            isStun -> stunDecoy
            isDtls -> dtlsDecoy
            else -> quicDecoy
        }
        val fd = try {
            ParcelFileDescriptor.fromDatagramSocket(upstream).detachFd()
        } catch (_: Throwable) {
            -1
        }
        if (fd >= 0) {
            for (ttl in listOf(3, 5)) {
                try {
                    ByeDpiNative.jniSendUdpWithTtl(fd, decoyBytes, decoyBytes.size, hostIp, dstPort, ttl)
                } catch (_: Throwable) {
                }
            }
            try { ParcelFileDescriptor.adoptFd(fd).close() } catch (_: Throwable) {}
        }
        desyncedPackets.incrementAndGet()
        when {
            isDiscovery -> discoveryPackets.incrementAndGet()
            isStun -> stunPackets.incrementAndGet()
            isDtls -> dtlsPackets.incrementAndGet()
        }
    }

    private fun shouldDropQuic(dstHost: String, dstPort: Int, payload: ByteArray): Boolean {
        if (dstPort != 443 || payload.isEmpty()) return false
        val first = payload[0].toInt() and 0xFF
        val isQuicLong = (first and 0x80) != 0 && payload.size >= 5
        if (!isQuicLong) return false
        if (BypassCatalog.isExcludedDirectDomain(dstHost)) return false
        val ip = CleanDnsService.parseLiteralIPv4(dstHost)
        if (ip != null) {
            if (CleanDnsService.isKnownDiscordEdgeIp(ip)) return true
            if (telegramActiveProvider() && CleanDnsService.isTelegramDcIp(ip)) return true
            return false
        }
        return isManagedHost(dstHost)
    }

    data class ParsedUdp(val dstHost: String, val dstPort: Int, val payloadOffset: Int, val rawHeader: ByteArray)

    companion object {
        fun parseSocks5UdpHeader(data: ByteArray, length: Int): ParsedUdp? {
            if (length < 10) return null
            if (data[2].toInt() != 0) return null
            val atyp = data[3].toInt() and 0xFF
            var pos = 4
            val host: String
            when (atyp) {
                0x01 -> {
                    if (pos + 4 + 2 > length) return null
                    host = "${data[pos].toInt() and 0xFF}.${data[pos + 1].toInt() and 0xFF}.${data[pos + 2].toInt() and 0xFF}.${data[pos + 3].toInt() and 0xFF}"
                    pos += 4
                }
                0x03 -> {
                    if (pos + 1 > length) return null
                    val len = data[pos].toInt() and 0xFF
                    pos++
                    if (pos + len + 2 > length) return null
                    host = String(data, pos, len, Charsets.US_ASCII)
                    pos += len
                }
                0x04 -> {
                    if (pos + 16 + 2 > length) return null
                    val addr = InetAddress.getByAddress(data.copyOfRange(pos, pos + 16))
                    host = addr.hostAddress ?: return null
                    pos += 16
                }
                else -> return null
            }
            val port = ((data[pos].toInt() and 0xFF) shl 8) or (data[pos + 1].toInt() and 0xFF)
            pos += 2
            return ParsedUdp(host, port, pos, data.copyOfRange(0, pos))
        }

        fun isVoicePort(port: Int): Boolean = port in 50000..65535 || port == 3478 || port == 3479 || port == 19302

        fun isDiscordDiscovery(payload: ByteArray): Boolean =
            payload.size == 74 && payload[0].toInt() == 0 && (payload[1].toInt() == 1 || payload[1].toInt() == 2)

        fun isStunPacket(payload: ByteArray): Boolean =
            payload.size >= 20 &&
                (payload[4].toInt() and 0xFF) == 0x21 &&
                (payload[5].toInt() and 0xFF) == 0x12 &&
                (payload[6].toInt() and 0xFF) == 0xA4 &&
                (payload[7].toInt() and 0xFF) == 0x42

        fun isDtlsHandshake(payload: ByteArray): Boolean =
            payload.size >= 13 &&
                (payload[0].toInt() and 0xFF) == 0x16 &&
                (payload[1].toInt() and 0xFF) == 0xFE
    }
}
