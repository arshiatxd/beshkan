package com.beshkan.app.engine

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExecutorCoroutineDispatcher
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.asCoroutineDispatcher
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import java.io.DataInputStream
import java.io.InputStream
import java.io.OutputStream
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.Inet4Address
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.nio.charset.StandardCharsets
import java.util.Base64
import java.util.Locale
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger
import java.util.concurrent.atomic.AtomicLong
import java.util.concurrent.atomic.AtomicReference

class SocksRelayServer(
    private val dnsService: CleanDnsService,
    val listenPort: Int = 1080,
    private val activeDomainsProvider: () -> Set<String>,
    private val telegramActiveProvider: () -> Boolean,
    private val routeUnknownNonIrProvider: () -> Boolean,
    quicDecoy: ByteArray,
    stunDecoy: ByteArray,
    dtlsDecoy: ByteArray,
    private val socketProtector: ((Socket) -> Unit)? = null,
    private val datagramProtector: ((DatagramSocket) -> Unit)? = null,
    private val discordEnabledProvider: () -> Boolean = { true },
    private val customDomainsProvider: () -> Set<String> = { emptySet() }
) {
    enum class UpstreamMode {
        BYEDPI,
        SOCKS5,
        HTTP
    }

    data class UpstreamConfig(
        val mode: UpstreamMode = UpstreamMode.BYEDPI,
        val host: String = "127.0.0.1",
        val port: Int = 0,
        val username: String? = null,
        val password: String? = null,
        val routeAllThroughUpstream: Boolean = false
    )

    private val running = AtomicBoolean(false)
    private val upstreamRef = AtomicReference(UpstreamConfig())
    private val secondaryTunnelPort = AtomicInteger(0)
    private val autoFailoverToSecondary = AtomicBoolean(true)
    private val tunnelFailoverHosts = ConcurrentHashMap.newKeySet<String>()
    private val totalConnections = AtomicLong(0L)
    private val proxiedConnections = AtomicLong(0L)
    private val directConnections = AtomicLong(0L)
    private var serverSocket: ServerSocket? = null
    private var dispatcher: ExecutorCoroutineDispatcher? = null
    private var scope: CoroutineScope? = null
    private var acceptJob: Job? = null
    private var udpRelay: UdpVoiceRelay? = null

    private val decoyQuic = quicDecoy
    private val decoyStun = stunDecoy
    private val decoyDtls = dtlsDecoy

    fun setBackendPort(port: Int) {
        upstreamRef.set(UpstreamConfig(UpstreamMode.BYEDPI, "127.0.0.1", port, routeAllThroughUpstream = false))
    }

    fun getBackendPort(): Int {
        val cfg = upstreamRef.get()
        return if (cfg.mode == UpstreamMode.BYEDPI) cfg.port else 0
    }

    fun setUpstream(config: UpstreamConfig) {
        upstreamRef.set(config)
    }

    fun getUpstream(): UpstreamConfig = upstreamRef.get()
    fun setSecondaryTunnelPort(port: Int) { secondaryTunnelPort.set(port) }
    fun getSecondaryTunnelPort(): Int = secondaryTunnelPort.get()
    fun setAutoFailoverToSecondary(enabled: Boolean) { autoFailoverToSecondary.set(enabled) }
    fun markHostForTunnelFailover(host: String?) {
        val h = host?.trim()?.trimEnd('.')?.lowercase(Locale.US).orEmpty()
        if (h.isNotEmpty()) tunnelFailoverHosts.add(h)
    }
    fun clearTunnelFailoverHosts() { tunnelFailoverHosts.clear() }
    private fun isFailoverHost(host: String?): Boolean {
        if (host.isNullOrBlank() || tunnelFailoverHosts.isEmpty()) return false
        var h = host.trim().trimEnd('.').lowercase(Locale.US)
        if (tunnelFailoverHosts.contains(h)) return true
        while (true) {
            val dot = h.indexOf('.')
            if (dot < 0 || dot + 1 >= h.length) return false
            h = h.substring(dot + 1)
            if (tunnelFailoverHosts.contains(h)) return true
        }
    }
    fun connectionCount(): Long = totalConnections.get()
    fun proxiedCount(): Long = proxiedConnections.get()
    fun directCount(): Long = directConnections.get()
    fun voiceStats(): UdpVoiceRelay.VoiceStats = udpRelay?.stats() ?: UdpVoiceRelay.VoiceStats(0, 0, 0, 0, 0)

    fun start() {
        if (!running.compareAndSet(false, true)) return
        val pool = Executors.newCachedThreadPool { r ->
            Thread(r, "BeshkanRelay").apply { isDaemon = true }
        }
        val execDispatcher = pool.asCoroutineDispatcher()
        dispatcher = execDispatcher
        val newScope = CoroutineScope(SupervisorJob() + execDispatcher)
        scope = newScope

        udpRelay = UdpVoiceRelay(
            dnsService = dnsService,
            scope = newScope,
            backendPortProvider = { getBackendPort() },
            activeDomainsProvider = activeDomainsProvider,
            telegramActiveProvider = telegramActiveProvider,
            quicDecoy = decoyQuic,
            stunDecoy = decoyStun,
            dtlsDecoy = decoyDtls,
            skipQuicDropProvider = { upstreamRef.get().mode != UpstreamMode.BYEDPI }
        ).also { it.resetCounters() }

        val listener = ServerSocket()
        listener.reuseAddress = true
        listener.bind(InetSocketAddress("127.0.0.1", listenPort))
        serverSocket = listener

        acceptJob = newScope.launch {
            while (running.get()) {
                val client = try {
                    listener.accept()
                } catch (_: Exception) {
                    break
                }
                launch { handleClient(client) }
            }
        }
    }

    fun stop() {
        if (!running.compareAndSet(true, false)) return
        try { serverSocket?.close() } catch (_: Exception) {}
        serverSocket = null
        acceptJob?.cancel()
        acceptJob = null
        scope?.cancel()
        scope = null
        try { dispatcher?.close() } catch (_: Exception) {}
        dispatcher = null
    }

    private suspend fun handleClient(client: Socket) {
        try {
            client.tcpNoDelay = true
            val input = DataInputStream(client.getInputStream())
            val output = client.getOutputStream()

            val ver = input.readUnsignedByte()
            if (ver != 0x05) return
            val nMethods = input.readUnsignedByte()
            val methods = ByteArray(nMethods)
            input.readFully(methods)

            if (!methods.any { it.toInt() == 0x00 }) {
                output.write(byteArrayOf(0x05, 0xFF.toByte()))
                output.flush()
                return
            }
            output.write(byteArrayOf(0x05, 0x00))
            output.flush()

            val reqVer = input.readUnsignedByte()
            val cmd = input.readUnsignedByte()
            input.readUnsignedByte()
            val atyp = input.readUnsignedByte()
            if (reqVer != 0x05) return

            var domain: String? = null
            val rawAddr: ByteArray
            when (atyp) {
                0x01 -> { rawAddr = ByteArray(4); input.readFully(rawAddr) }
                0x04 -> { rawAddr = ByteArray(16); input.readFully(rawAddr) }
                0x03 -> {
                    val len = input.readUnsignedByte()
                    val nameBytes = ByteArray(len)
                    input.readFully(nameBytes)
                    domain = String(nameBytes, Charsets.US_ASCII)
                    rawAddr = nameBytes
                }
                else -> { writeSocksReply(output, 0x08); return }
            }
            val port = input.readUnsignedShort()
            totalConnections.incrementAndGet()

            when (cmd) {
                0x01 -> handleTcpConnect(client, input, output, atyp, domain, rawAddr, port)
                0x03 -> handleUdpAssociate(client, output)
                else -> writeSocksReply(output, 0x07)
            }
        } catch (_: Exception) {
        } finally {
            try { client.close() } catch (_: Exception) {}
        }
    }

    private suspend fun handleTcpConnect(
        client: Socket,
        clientIn: InputStream,
        clientOut: OutputStream,
        atyp: Int,
        domain: String?,
        rawAddr: ByteArray,
        port: Int
    ) {
        val cfg = upstreamRef.get()
        val bp = if (cfg.mode == UpstreamMode.BYEDPI) cfg.port else 0

        if (atyp == 0x03 && domain != null) {
            val isExplicitCustom = isExplicitCustomDomain(domain)
            if (!isExplicitCustom && BypassCatalog.isExcludedDirectDomain(domain)) {
                val direct = connectDirect(domain, port)
                if (direct != null) {
                    directConnections.incrementAndGet()
                    direct.use {
                        writeSocksReply(clientOut, 0x00)
                        relayBidirectional(client, clientIn, clientOut, it)
                    }
                    return
                }
                writeSocksReply(clientOut, 0x05)
                return
            }

            val shouldBypass = cfg.routeAllThroughUpstream || shouldUseByeDpi(domain, null)
            if (!shouldBypass) {
                val direct = connectDirect(domain, port)
                if (direct != null) {
                    directConnections.incrementAndGet()
                    direct.use {
                        writeSocksReply(clientOut, 0x00)
                        relayBidirectional(client, clientIn, clientOut, it)
                    }
                    return
                }
                writeSocksReply(clientOut, 0x05)
                return
            }

            val secPort = secondaryTunnelPort.get()
            if (cfg.mode == UpstreamMode.BYEDPI && secPort > 0 && (bp <= 0 || requiresUnlimitedTunnel(domain, null) || isFailoverHost(domain))) {
                val secUp = connectCustomSocks5("127.0.0.1", secPort, null, null, buildDomainRequest(domain, port))
                if (secUp != null) {
                    proxiedConnections.incrementAndGet()
                    secUp.use {
                        writeSocksReply(clientOut, 0x00)
                        relayBidirectional(client, clientIn, clientOut, it)
                    }
                    return
                }
                if (bp <= 0) {
                    writeSocksReply(clientOut, 0x05)
                    return
                }
            }

            if (cfg.mode != UpstreamMode.BYEDPI) {
                val up = if (cfg.mode == UpstreamMode.SOCKS5) {
                    connectCustomSocks5(cfg.host, cfg.port, cfg.username, cfg.password, buildDomainRequest(domain, port))
                } else {
                    connectHttpProxy(cfg.host, cfg.port, cfg.username, cfg.password, domain, port)
                }
                if (up != null) {
                    proxiedConnections.incrementAndGet()
                    up.use {
                        writeSocksReply(clientOut, 0x00)
                        relayBidirectional(client, clientIn, clientOut, it)
                    }
                    return
                }
                writeSocksReply(clientOut, 0x05)
                return
            }

            val candidates = dnsService.resolveIPv4Candidates(domain, bp).take(3)
            for (ip in candidates) {
                if (dnsService.isKnownAntiSanctionProxyIp(ip)) {
                    val direct = connectDirectIp(ip, port)
                    if (direct != null) {
                        directConnections.incrementAndGet()
                        direct.use {
                            writeSocksReply(clientOut, 0x00)
                            relayBidirectional(client, clientIn, clientOut, it)
                        }
                        return
                    }
                }
            }

            if (bp > 0) {
                for (ip in candidates) {
                    val up = connectViaByeDpi(bp, buildIpRequest(0x01, ip.address, port))
                    if (up != null) {
                        proxiedConnections.incrementAndGet()
                        up.use {
                            writeSocksReply(clientOut, 0x00)
                            relayBidirectional(client, clientIn, clientOut, it)
                        }
                        return
                    } else {
                        dnsService.reportIpFailure(domain, ip)
                    }
                }
                val fallback = connectViaByeDpi(bp, buildDomainRequest(domain, port))
                if (fallback != null) {
                    proxiedConnections.incrementAndGet()
                    fallback.use {
                        writeSocksReply(clientOut, 0x00)
                        relayBidirectional(client, clientIn, clientOut, it)
                    }
                    return
                }
            }
            if (secPort > 0 && autoFailoverToSecondary.get()) {
                val secUp = connectCustomSocks5("127.0.0.1", secPort, null, null, buildDomainRequest(domain, port))
                if (secUp != null) {
                    markHostForTunnelFailover(domain)
                    proxiedConnections.incrementAndGet()
                    secUp.use {
                        writeSocksReply(clientOut, 0x00)
                        relayBidirectional(client, clientIn, clientOut, it)
                    }
                    return
                }
            }
            writeSocksReply(clientOut, 0x05)
            return
        }

        val targetIp = try { InetAddress.getByAddress(rawAddr) } catch (_: Exception) {
            writeSocksReply(clientOut, 0x04)
            return
        }

        val secIpPort = secondaryTunnelPort.get()
        if (cfg.mode == UpstreamMode.BYEDPI && secIpPort > 0 && (telegramActiveProvider() || cfg.routeAllThroughUpstream) && isTelegramDcIp(targetIp)) {
            val secUp = connectCustomSocks5("127.0.0.1", secIpPort, null, null, buildIpRequest(atyp, rawAddr, port))
            if (secUp != null) {
                proxiedConnections.incrementAndGet()
                secUp.use {
                    writeSocksReply(clientOut, 0x00)
                    relayBidirectional(client, clientIn, clientOut, it)
                }
                return
            }
        }

        if (dnsService.isKnownAntiSanctionProxyIp(targetIp)) {
            val direct = connectDirectIp(targetIp, port)
            if (direct != null) {
                directConnections.incrementAndGet()
                direct.use {
                    writeSocksReply(clientOut, 0x00)
                    relayBidirectional(client, clientIn, clientOut, it)
                }
                return
            }
        }

        if (cfg.mode != UpstreamMode.BYEDPI && cfg.port > 0 && (cfg.routeAllThroughUpstream || shouldUseByeDpi(null, targetIp))) {
            val hostStr = targetIp.hostAddress ?: return
            val up = if (cfg.mode == UpstreamMode.SOCKS5) {
                connectCustomSocks5(cfg.host, cfg.port, cfg.username, cfg.password, buildIpRequest(atyp, rawAddr, port))
            } else {
                connectHttpProxy(cfg.host, cfg.port, cfg.username, cfg.password, hostStr, port)
            }
            if (up != null) {
                proxiedConnections.incrementAndGet()
                up.use {
                    writeSocksReply(clientOut, 0x00)
                    relayBidirectional(client, clientIn, clientOut, it)
                }
                return
            }
            writeSocksReply(clientOut, 0x05)
            return
        }

        if (shouldUseByeDpi(null, targetIp) && bp > 0) {
            val up = connectViaByeDpi(bp, buildIpRequest(atyp, rawAddr, port))
            if (up != null) {
                proxiedConnections.incrementAndGet()
                up.use {
                    writeSocksReply(clientOut, 0x00)
                    relayBidirectional(client, clientIn, clientOut, it)
                }
                return
            }
        }

        writeSocksReply(clientOut, 0x00)
        client.soTimeout = 600
        val peek = ByteArray(1536)
        val peekLen = try {
            clientIn.read(peek)
        } catch (_: Exception) {
            0
        }
        client.soTimeout = 0
        if (peekLen < 0) return

        val sniffedHost = if (peekLen > 0) {
            extractTlsSni(peek, peekLen) ?: extractHttpHost(peek, peekLen)
        } else null

        if (sniffedHost != null && !isExplicitCustomDomain(sniffedHost) && BypassCatalog.isExcludedDirectDomain(sniffedHost)) {
            val direct = connectDirectIp(targetIp, port)
            if (direct != null) {
                directConnections.incrementAndGet()
                direct.use {
                    if (peekLen > 0) {
                        it.getOutputStream().write(peek, 0, peekLen)
                        it.getOutputStream().flush()
                    }
                    relayBidirectional(client, clientIn, clientOut, it)
                }
            }
            return
        }

        if (sniffedHost != null && (cfg.routeAllThroughUpstream || shouldUseByeDpi(sniffedHost, targetIp))) {
            if (cfg.mode != UpstreamMode.BYEDPI && cfg.port > 0) {
                val up = if (cfg.mode == UpstreamMode.SOCKS5) {
                    connectCustomSocks5(cfg.host, cfg.port, cfg.username, cfg.password, buildDomainRequest(sniffedHost, port))
                        ?: connectCustomSocks5(cfg.host, cfg.port, cfg.username, cfg.password, buildIpRequest(atyp, rawAddr, port))
                } else {
                    connectHttpProxy(cfg.host, cfg.port, cfg.username, cfg.password, sniffedHost, port)
                }
                if (up != null) {
                    proxiedConnections.incrementAndGet()
                    up.use {
                        if (peekLen > 0) {
                            it.getOutputStream().write(peek, 0, peekLen)
                            it.getOutputStream().flush()
                        }
                        relayBidirectional(client, clientIn, clientOut, it)
                    }
                    return
                }
            }

            if (cfg.mode == UpstreamMode.BYEDPI && secIpPort > 0 && (bp <= 0 || requiresUnlimitedTunnel(sniffedHost, targetIp) || isFailoverHost(sniffedHost))) {
                val secUp = connectCustomSocks5("127.0.0.1", secIpPort, null, null, buildDomainRequest(sniffedHost, port))
                if (secUp != null) {
                    proxiedConnections.incrementAndGet()
                    secUp.use {
                        if (peekLen > 0) {
                            it.getOutputStream().write(peek, 0, peekLen)
                            it.getOutputStream().flush()
                        }
                        relayBidirectional(client, clientIn, clientOut, it)
                    }
                    return
                }
            }

            if (bp > 0) {
                val candidates = dnsService.resolveIPv4Candidates(sniffedHost, bp).take(2)
                for (ip in candidates) {
                    if (dnsService.isKnownAntiSanctionProxyIp(ip)) {
                        val direct = connectDirectIp(ip, port)
                        if (direct != null) {
                            directConnections.incrementAndGet()
                            direct.use {
                                if (peekLen > 0) {
                                    it.getOutputStream().write(peek, 0, peekLen)
                                    it.getOutputStream().flush()
                                }
                                relayBidirectional(client, clientIn, clientOut, it)
                            }
                            return
                        }
                    }
                }
                val up = connectViaByeDpi(bp, buildIpRequest(atyp, rawAddr, port))
                    ?: candidates.firstOrNull()?.let { connectViaByeDpi(bp, buildIpRequest(0x01, it.address, port)) }
                    ?: connectViaByeDpi(bp, buildDomainRequest(sniffedHost, port))
                if (up != null) {
                    proxiedConnections.incrementAndGet()
                    up.use {
                        if (peekLen > 0) {
                            it.getOutputStream().write(peek, 0, peekLen)
                            it.getOutputStream().flush()
                        }
                        relayBidirectional(client, clientIn, clientOut, it)
                    }
                    return
                }
            }

            if (cfg.mode == UpstreamMode.BYEDPI && secIpPort > 0 && autoFailoverToSecondary.get()) {
                val secUp = connectCustomSocks5("127.0.0.1", secIpPort, null, null, buildDomainRequest(sniffedHost, port))
                if (secUp != null) {
                    markHostForTunnelFailover(sniffedHost)
                    proxiedConnections.incrementAndGet()
                    secUp.use {
                        if (peekLen > 0) {
                            it.getOutputStream().write(peek, 0, peekLen)
                            it.getOutputStream().flush()
                        }
                        relayBidirectional(client, clientIn, clientOut, it)
                    }
                    return
                }
            }
        }

        val direct = connectDirectIp(targetIp, port)
        if (direct != null) {
            directConnections.incrementAndGet()
            direct.use {
                if (peekLen > 0) {
                    it.getOutputStream().write(peek, 0, peekLen)
                    it.getOutputStream().flush()
                }
                relayBidirectional(client, clientIn, clientOut, it)
            }
        }
    }

    private suspend fun handleUdpAssociate(client: Socket, clientOut: OutputStream) {
        val relay = udpRelay ?: run { writeSocksReply(clientOut, 0x01); return }
        val localUdp = DatagramSocket(0, InetAddress.getByName("127.0.0.1"))
        val upstreamUdp = DatagramSocket()
        datagramProtector?.invoke(upstreamUdp)

        val boundPort = localUdp.localPort
        val reply = byteArrayOf(
            0x05, 0x00, 0x00, 0x01,
            127, 0, 0, 1,
            ((boundPort shr 8) and 0xFF).toByte(),
            (boundPort and 0xFF).toByte()
        )
        clientOut.write(reply)
        clientOut.flush()

        val s = scope ?: run {
            localUdp.close()
            upstreamUdp.close()
            return
        }

        val lastClientEp = AtomicReference<InetSocketAddress?>(null)
        val jobIn = s.launch {
            val buf = ByteArray(4096)
            while (running.get() && !client.isClosed) {
                try {
                    val pkt = DatagramPacket(buf, buf.size)
                    localUdp.receive(pkt)
                    val ep = InetSocketAddress(pkt.address, pkt.port)
                    lastClientEp.set(ep)
                    relay.handleClientDatagram(localUdp, upstreamUdp, buf.copyOf(pkt.length), pkt.length, ep)
                } catch (_: Exception) {
                    break
                }
            }
        }

        val jobOut = s.launch {
            val buf = ByteArray(4096)
            while (running.get() && !client.isClosed) {
                try {
                    val pkt = DatagramPacket(buf, buf.size)
                    upstreamUdp.receive(pkt)
                    val ep = lastClientEp.get() ?: continue
                    val addrBytes = pkt.address.address
                    val atyp = if (addrBytes.size == 16) 0x04 else 0x01
                    val outPkt = ByteArray(4 + addrBytes.size + 2 + pkt.length)
                    outPkt[3] = atyp.toByte()
                    System.arraycopy(addrBytes, 0, outPkt, 4, addrBytes.size)
                    outPkt[4 + addrBytes.size] = ((pkt.port shr 8) and 0xFF).toByte()
                    outPkt[5 + addrBytes.size] = (pkt.port and 0xFF).toByte()
                    System.arraycopy(buf, 0, outPkt, 6 + addrBytes.size, pkt.length)
                    localUdp.send(DatagramPacket(outPkt, outPkt.size, ep))
                } catch (_: Exception) {
                    break
                }
            }
        }

        try {
            val discard = ByteArray(16)
            val inp = client.getInputStream()
            while (inp.read(discard) >= 0) {
            }
        } catch (_: Exception) {
        } finally {
            jobIn.cancel()
            jobOut.cancel()
            try { localUdp.close() } catch (_: Exception) {}
            try { upstreamUdp.close() } catch (_: Exception) {}
        }
    }

    private fun isExplicitCustomDomain(domain: String): Boolean {
        val custom = customDomainsProvider()
        if (custom.isEmpty()) return false
        return CleanDnsService.matchesAny(domain, custom)
    }

    private fun shouldUseByeDpi(domain: String?, ip: InetAddress?): Boolean {
        if (domain != null) {
            if (isExplicitCustomDomain(domain)) return true
            if (BypassCatalog.isExcludedDirectDomain(domain)) return false
            if (discordEnabledProvider() && CleanDnsService.isDiscordManagedDomain(domain)) return true
            if (CleanDnsService.matchesAny(domain, activeDomainsProvider())) return true
            return routeUnknownNonIrProvider()
        }
        if (ip != null) {
            if (discordEnabledProvider() && CleanDnsService.isKnownDiscordEdgeIp(ip)) return true
            if (telegramActiveProvider() && CleanDnsService.isTelegramDcIp(ip)) return true
        }
        return false
    }

    private fun connectDirect(host: String, port: Int): Socket? {
        val v4 = dnsService.getCachedIPv4(host) ?: try {
            InetAddress.getAllByName(host).filterIsInstance<Inet4Address>().firstOrNull { !CleanDnsService.isPoisonedOrInvalidIPv4(it) }
        } catch (_: Exception) { null }
        if (v4 != null) return connectDirectIp(v4, port)
        return try {
            Socket().apply {
                tcpNoDelay = true
                socketProtector?.invoke(this)
                connect(InetSocketAddress(host, port), 4000)
            }
        } catch (_: Exception) {
            null
        }
    }

    private fun connectDirectIp(ip: InetAddress, port: Int): Socket? {
        val s = Socket()
        return try {
            s.tcpNoDelay = true
            socketProtector?.invoke(s)
            s.connect(InetSocketAddress(ip, port), 4000)
            s
        } catch (_: Exception) {
            try { s.close() } catch (_: Exception) {}
            null
        }
    }

    private fun connectCustomSocks5(
        proxyHost: String,
        proxyPort: Int,
        username: String?,
        password: String?,
        targetReq: ByteArray
    ): Socket? {
        val s = Socket()
        return try {
            s.tcpNoDelay = true
            socketProtector?.invoke(s)
            s.connect(InetSocketAddress(proxyHost, proxyPort), 4000)
            s.soTimeout = 5000
            val out = s.getOutputStream()
            val inp = DataInputStream(s.getInputStream())
            val hasCreds = !username.isNullOrEmpty()
            if (hasCreds) {
                out.write(byteArrayOf(0x05, 0x02, 0x00, 0x02))
            } else {
                out.write(byteArrayOf(0x05, 0x01, 0x00))
            }
            out.flush()
            val ver = inp.readUnsignedByte()
            val method = inp.readUnsignedByte()
            if (ver != 0x05) { s.close(); return null }
            if (method == 0x02 && hasCreds) {
                val uBytes = username!!.toByteArray(StandardCharsets.UTF_8)
                val pBytes = (password ?: "").toByteArray(StandardCharsets.UTF_8)
                val auth = ByteArray(3 + uBytes.size + pBytes.size)
                auth[0] = 0x01
                auth[1] = uBytes.size.toByte()
                System.arraycopy(uBytes, 0, auth, 2, uBytes.size)
                auth[2 + uBytes.size] = pBytes.size.toByte()
                System.arraycopy(pBytes, 0, auth, 3 + uBytes.size, pBytes.size)
                out.write(auth)
                out.flush()
                if (inp.readUnsignedByte() != 0x01 || inp.readUnsignedByte() != 0x00) {
                    s.close(); return null
                }
            } else if (method != 0x00) {
                s.close(); return null
            }
            out.write(targetReq)
            out.flush()
            val rVer = inp.readUnsignedByte()
            val rep = inp.readUnsignedByte()
            inp.readUnsignedByte()
            val atyp = inp.readUnsignedByte()
            val skip = when (atyp) {
                0x01 -> 4
                0x04 -> 16
                0x03 -> inp.readUnsignedByte()
                else -> { s.close(); return null }
            }
            inp.skipBytes(skip + 2)
            if (rVer != 0x05 || rep != 0x00) {
                s.close(); return null
            }
            s.soTimeout = 0
            s
        } catch (_: Exception) {
            try { s.close() } catch (_: Exception) {}
            null
        }
    }

    private fun connectHttpProxy(
        proxyHost: String,
        proxyPort: Int,
        username: String?,
        password: String?,
        dstHost: String,
        dstPort: Int
    ): Socket? {
        val s = Socket()
        return try {
            s.tcpNoDelay = true
            socketProtector?.invoke(s)
            s.connect(InetSocketAddress(proxyHost, proxyPort), 4000)
            s.soTimeout = 5000
            val authority = if (dstHost.contains(':') && !dstHost.startsWith('[')) "[$dstHost]:$dstPort" else "$dstHost:$dstPort"
            val sb = StringBuilder()
            sb.append("CONNECT ").append(authority).append(" HTTP/1.1\r\n")
            sb.append("Host: ").append(authority).append("\r\n")
            if (!username.isNullOrEmpty()) {
                val b64 = Base64.getEncoder().encodeToString("$username:${password ?: ""}".toByteArray(StandardCharsets.UTF_8))
                sb.append("Proxy-Authorization: Basic ").append(b64).append("\r\n")
            }
            sb.append("\r\n")
            val out = s.getOutputStream()
            out.write(sb.toString().toByteArray(StandardCharsets.US_ASCII))
            out.flush()
            val inp = s.getInputStream()
            val buf = ByteArray(4096)
            var total = 0
            while (total < buf.size) {
                val b = inp.read()
                if (b == -1) { s.close(); return null }
                buf[total++] = b.toByte()
                if (total >= 4 && buf[total - 4] == '\r'.code.toByte() && buf[total - 3] == '\n'.code.toByte() && buf[total - 2] == '\r'.code.toByte() && buf[total - 1] == '\n'.code.toByte()) {
                    break
                }
            }
            val code = String(buf, 0, total, StandardCharsets.US_ASCII).lineSequence().firstOrNull()?.split(' ')?.getOrNull(1)?.toIntOrNull() ?: 0
            if (code !in 200..299) {
                s.close(); return null
            }
            s.soTimeout = 0
            s
        } catch (_: Exception) {
            try { s.close() } catch (_: Exception) {}
            null
        }
    }

    private fun connectViaByeDpi(port: Int, socksReq: ByteArray): Socket? {
        val s = Socket()
        return try {
            s.tcpNoDelay = true
            s.connect(InetSocketAddress("127.0.0.1", port), 1500)
            s.soTimeout = 3500
            val out = s.getOutputStream()
            val inp = DataInputStream(s.getInputStream())
            out.write(byteArrayOf(0x05, 0x01, 0x00))
            out.flush()
            if (inp.readUnsignedByte() != 0x05 || inp.readUnsignedByte() != 0x00) {
                s.close(); return null
            }
            out.write(socksReq)
            out.flush()
            val ver = inp.readUnsignedByte()
            val rep = inp.readUnsignedByte()
            inp.readUnsignedByte()
            val atyp = inp.readUnsignedByte()
            val skip = when (atyp) {
                0x01 -> 4
                0x04 -> 16
                0x03 -> inp.readUnsignedByte()
                else -> { s.close(); return null }
            }
            inp.skipBytes(skip + 2)
            if (ver != 0x05 || rep != 0x00) {
                s.close(); return null
            }
            s.soTimeout = 0
            s
        } catch (_: Exception) {
            try { s.close() } catch (_: Exception) {}
            null
        }
    }

    private suspend fun relayBidirectional(client: Socket, cIn: InputStream, cOut: OutputStream, up: Socket) {
        val s = scope ?: return
        val uIn = up.getInputStream()
        val uOut = up.getOutputStream()
        val j1 = s.launch { copyStream(cIn, uOut, up) }
        val j2 = s.launch { copyStream(uIn, cOut, client) }
        j1.join()
        j2.join()
    }

    private fun copyStream(src: InputStream, dst: OutputStream, target: Socket) {
        val buf = ByteArray(16384)
        try {
            while (true) {
                val n = src.read(buf)
                if (n <= 0) break
                dst.write(buf, 0, n)
                dst.flush()
            }
        } catch (_: Exception) {
        } finally {
            try { target.shutdownOutput() } catch (_: Exception) {}
        }
    }

    private fun writeSocksReply(out: OutputStream, code: Int) {
        out.write(byteArrayOf(0x05, code.toByte(), 0x00, 0x01, 0, 0, 0, 0, 0, 0))
        out.flush()
    }

    private fun buildIpRequest(atyp: Int, rawAddr: ByteArray, port: Int): ByteArray {
        val req = ByteArray(4 + rawAddr.size + 2)
        req[0] = 0x05
        req[1] = 0x01
        req[3] = atyp.toByte()
        System.arraycopy(rawAddr, 0, req, 4, rawAddr.size)
        req[4 + rawAddr.size] = ((port shr 8) and 0xFF).toByte()
        req[5 + rawAddr.size] = (port and 0xFF).toByte()
        return req
    }

    private fun buildDomainRequest(host: String, port: Int): ByteArray {
        val hostBytes = host.toByteArray(Charsets.US_ASCII)
        val len = hostBytes.size.coerceAtMost(255)
        val req = ByteArray(4 + 1 + len + 2)
        req[0] = 0x05
        req[1] = 0x01
        req[3] = 0x03
        req[4] = len.toByte()
        System.arraycopy(hostBytes, 0, req, 5, len)
        req[5 + len] = ((port shr 8) and 0xFF).toByte()
        req[6 + len] = (port and 0xFF).toByte()
        return req
    }

    companion object {
        fun extractTlsSni(data: ByteArray, length: Int): String? {
            if (length < 44 || (data[0].toInt() and 0xFF) != 0x16) return null
            val recordLen = ((data[3].toInt() and 0xFF) shl 8) or (data[4].toInt() and 0xFF)
            val end = (5 + recordLen).coerceAtMost(length)
            if (end < 44 || (data[5].toInt() and 0xFF) != 0x01) return null
            var offset = 43
            if (offset + 1 > end) return null
            offset += 1 + (data[offset].toInt() and 0xFF)
            if (offset + 2 > end) return null
            offset += 2 + (((data[offset].toInt() and 0xFF) shl 8) or (data[offset + 1].toInt() and 0xFF))
            if (offset + 1 > end) return null
            offset += 1 + (data[offset].toInt() and 0xFF)
            if (offset + 2 > end) return null
            val extLenTotal = ((data[offset].toInt() and 0xFF) shl 8) or (data[offset + 1].toInt() and 0xFF)
            offset += 2
            val extEnd = (offset + extLenTotal).coerceAtMost(end)
            while (offset + 4 <= extEnd) {
                val extType = ((data[offset].toInt() and 0xFF) shl 8) or (data[offset + 1].toInt() and 0xFF)
                val extLen = ((data[offset + 2].toInt() and 0xFF) shl 8) or (data[offset + 3].toInt() and 0xFF)
                offset += 4
                if (offset + extLen > extEnd) return null
                if (extType == 0x0000) {
                    if (extLen < 2) return null
                    val listLen = ((data[offset].toInt() and 0xFF) shl 8) or (data[offset + 1].toInt() and 0xFF)
                    var pos = offset + 2
                    val listEnd = (pos + listLen).coerceAtMost(offset + extLen)
                    while (pos + 3 <= listEnd) {
                        val nameType = data[pos].toInt() and 0xFF
                        val nameLen = ((data[pos + 1].toInt() and 0xFF) shl 8) or (data[pos + 2].toInt() and 0xFF)
                        pos += 3
                        if (pos + nameLen > listEnd) return null
                        if (nameType == 0 && nameLen > 0) {
                            return String(data, pos, nameLen, Charsets.US_ASCII)
                                .trim().trimEnd('.').lowercase(Locale.US).takeIf { it.isNotEmpty() }
                        }
                        pos += nameLen
                    }
                    return null
                }
                offset += extLen
            }
            return null
        }

        fun extractHttpHost(data: ByteArray, length: Int): String? {
            if (length <= 0) return null
            val raw = String(data, 0, length, Charsets.US_ASCII)
            val headerEnd = raw.indexOf("\r\n\r\n")
            val block = if (headerEnd >= 0) raw.substring(0, headerEnd) else raw
            for (line in block.lineSequence().drop(1)) {
                val clean = line.trimEnd('\r')
                if (clean.startsWith("host:", ignoreCase = true)) {
                    val v = clean.substring(5).trim()
                    if (v.isEmpty()) return null
                    val host = if (v.startsWith("[")) {
                        v.indexOf(']').takeIf { it > 1 }?.let { v.substring(1, it) } ?: return null
                    } else {
                        v.substringBefore(':')
                    }
                    return host.trim().trimEnd('.').lowercase(Locale.US).takeIf { it.isNotEmpty() }
                }
            }
            return null
        }

        private val telegramIpv4Cidrs = listOf(
            0x959AA000L to 0xFFFFF000L,
            0x5B6C0400L to 0xFFFFFC00L,
            0x5B6C0800L to 0xFFFFFC00L,
            0x5B6C0C00L to 0xFFFFFC00L,
            0x5B6C1000L to 0xFFFFFC00L,
            0x5B6C1400L to 0xFFFFFC00L,
            0x5B6C3800L to 0xFFFFFC00L,
            0x5FA14000L to 0xFFFFF000L,
            0xB94C9700L to 0xFFFFFF00L
        )

        private val unlimitedTunnelSuffixes = listOf(
            "telegram.org", "t.me", "telegram.me", "telesco.pe",
            "cdn-telegram.org", "telegram-cdn.org", "telegra.ph", "tx.me", "tg.dev", "tdesktop.com",
            "chatgpt.com", "openai.com", "oaistatic.com", "oaiusercontent.com", "sora.com",
            "claude.ai", "anthropic.com", "claudeusercontent.com",
            "gemini.google.com", "aistudio.google.com", "generativelanguage.googleapis.com",
            "makersuite.google.com", "notebooklm.google.com", "ai.google.dev",
            "alkalimakersuite-pa.clients6.google.com", "proactivebackend-pa.googleapis.com",
            "signaler-pa.clients6.google.com", "bard.google.com",
            "copilot-proxy.githubusercontent.com", "api.githubcopilot.com",
            "cursor.sh", "cursor.com", "api2.cursor.sh",
            "huggingface.co", "registry-1.docker.io", "auth.docker.io",
            "open.spotify.com", "accounts.spotify.com", "login5.spotify.com",
            "spclient.wg.spotify.com", "api-partner.spotify.com"
        )

        fun isTelegramDcIp(ip: InetAddress?): Boolean {
            if (ip == null) return false
            if (ip is Inet4Address) {
                val b = ip.address
                val v = ((b[0].toLong() and 0xFFL) shl 24) or
                    ((b[1].toLong() and 0xFFL) shl 16) or
                    ((b[2].toLong() and 0xFFL) shl 8) or
                    (b[3].toLong() and 0xFFL)
                return telegramIpv4Cidrs.any { (net, mask) -> (v and mask) == net }
            }
            val s = ip.hostAddress?.lowercase(Locale.US).orEmpty()
            return s.startsWith("2001:b28:f23d:") || s.startsWith("2001:b28:f23f:") || s.startsWith("2001:67c:4e8:")
        }

        fun requiresUnlimitedTunnel(host: String?, ip: InetAddress? = null): Boolean {
            if (isTelegramDcIp(ip)) return true
            if (host.isNullOrBlank()) return false
            val h = host.trim().trimEnd('.').lowercase(Locale.US)
            return unlimitedTunnelSuffixes.any { s -> h == s || h.endsWith(".$s") }
        }

        fun reserveFreeLoopbackPort(): Int =
            ServerSocket(0, 1, InetAddress.getByName("127.0.0.1")).use { it.localPort }
    }
}
