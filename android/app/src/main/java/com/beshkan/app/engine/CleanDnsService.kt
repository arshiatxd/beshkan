package com.beshkan.app.engine

import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.awaitAll
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import java.io.ByteArrayOutputStream
import java.io.Closeable
import java.io.DataInputStream
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.HttpURLConnection
import java.net.Inet4Address
import java.net.Inet6Address
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Proxy
import java.net.Socket
import java.net.URL
import java.util.Locale
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.atomic.AtomicInteger
import java.util.concurrent.atomic.AtomicLong

class CleanDnsService(
    private val socketProtector: ((Socket) -> Unit)? = null,
    private val datagramProtector: ((DatagramSocket) -> Unit)? = null
) {
    private data class CacheEntry(val ips: List<Inet4Address>, val expiresAtMs: Long, val isAntiSanction: Boolean)

    private val cache = ConcurrentHashMap<String, CacheEntry>()
    private val inFlight = ConcurrentHashMap<String, CompletableDeferred<List<Inet4Address>>>()
    private val antiSanctionProxyIps = ConcurrentHashMap<Int, Boolean>()
    private val dohResolutionCount = AtomicLong(0L)
    private val edgeFallbackCount = AtomicLong(0L)
    private val queryIdSeq = AtomicInteger(1)
    private val edgeRoundRobin = AtomicInteger(0)

    @Volatile
    private var workingGamingAntiSanction: List<Pair<String, Int>> = emptyList()

    @Volatile
    private var workingGeneralAntiSanction: List<Pair<String, Int>> = emptyList()

    @Volatile
    private var antiSanctionDohAvailable: Boolean = false

    @Volatile
    var lastDohSummary: String = "pending"
        private set

    val hasWorkingAntiSanctionDns: Boolean
        get() = workingGamingAntiSanction.isNotEmpty() || workingGeneralAntiSanction.isNotEmpty() || antiSanctionDohAvailable

    fun dohCount(): Long = dohResolutionCount.get()
    fun edgeCount(): Long = edgeFallbackCount.get()

    fun clearCache() {
        cache.clear()
        inFlight.clear()
        antiSanctionProxyIps.clear()
    }

    fun isKnownAntiSanctionProxyIp(ip: InetAddress?): Boolean {
        val v4 = ip as? Inet4Address ?: return false
        return antiSanctionProxyIps.containsKey(ipv4ToInt(v4))
    }

    fun getCachedIPv4(host: String): Inet4Address? {
        val normalized = normalizeHost(host) ?: return null
        val entry = cache[normalized] ?: return null
        if (entry.expiresAtMs <= System.currentTimeMillis()) return null
        return entry.ips.firstOrNull()
    }

    suspend fun probeAntiSanctionDns() {
        coroutineScope {
            val probeQuery = buildDnsQuery("api.openai.com", nextTxId())
            val gameProbeQuery = buildDnsQuery("playvalorant.com", nextTxId())

            val gamingTask = async(Dispatchers.IO) {
                probeEndpointList(gamingAntiSanctionEndpoints, gameProbeQuery)
            }
            val generalTask = async(Dispatchers.IO) {
                probeEndpointList(generalAntiSanctionEndpoints, probeQuery)
            }
            val dohTask = async(Dispatchers.IO) {
                withTimeoutOrNull(1800L) {
                    val res = querySingleDoh(ANTI_SANCTION_DOH, probeQuery, Proxy.NO_PROXY, null, antiSanction = true)
                    res.isNotEmpty()
                } ?: false
            }

            workingGamingAntiSanction = gamingTask.await()
            workingGeneralAntiSanction = generalTask.await()
            antiSanctionDohAvailable = dohTask.await()
        }
    }

    private suspend fun probeEndpointList(
        endpoints: List<Pair<String, Int>>,
        query: ByteArray
    ): List<Pair<String, Int>> = coroutineScope {
        val txId = ((query[0].toInt() and 0xFF) shl 8) or (query[1].toInt() and 0xFF)
        endpoints.map { ep ->
            async(Dispatchers.IO) {
                val start = System.currentTimeMillis()
                val ok = queryUdpResolver(ep.first, ep.second, query, txId, null, antiSanction = true).isNotEmpty()
                if (ok) ep to (System.currentTimeMillis() - start) else null
            }
        }.awaitAll().filterNotNull().sortedBy { it.second }.map { it.first }
    }

    suspend fun resolveIPv4Candidates(host: String, backendSocksPort: Int): List<Inet4Address> {
        val normalized = normalizeHost(host) ?: return emptyList()

        parseLiteralIPv4(normalized)?.let { ip ->
            return if (!isPoisonedOrInvalidIPv4(ip)) listOf(ip) else emptyList()
        }

        val now = System.currentTimeMillis()
        cache[normalized]?.let { cached ->
            if (cached.expiresAtMs > now) return cached.ips
        }

        val mine = CompletableDeferred<List<Inet4Address>>()
        val existing = inFlight.putIfAbsent(normalized, mine)
        if (existing != null) {
            return existing.await()
        }

        return try {
            val isSanction = isSanctionBypassDomain(normalized)
            val resolved: List<Inet4Address>
            var usedAntiSanction = false

            if (isSanction) {
                val anti = resolveSanctionDomain(normalized, backendSocksPort)
                if (anti.isNotEmpty()) {
                    resolved = anti
                    usedAntiSanction = true
                    for (ip in anti) {
                        antiSanctionProxyIps[ipv4ToInt(ip)] = true
                    }
                } else {
                    resolved = resolveUncensoredDomain(normalized, backendSocksPort)
                }
            } else {
                resolved = resolveUncensoredDomain(normalized, backendSocksPort)
            }

            val finalResult = if (resolved.isNotEmpty()) {
                dohResolutionCount.incrementAndGet()
                val ttlMs = if (usedAntiSanction) 180_000L else 600_000L
                cache[normalized] = CacheEntry(resolved, System.currentTimeMillis() + ttlMs, usedAntiSanction)
                resolved
            } else {
                val fallback = getFallbackPool(normalized)
                if (fallback.isNotEmpty()) {
                    edgeFallbackCount.incrementAndGet()
                    lastDohSummary = "edge-fallback"
                    cache[normalized] = CacheEntry(fallback, System.currentTimeMillis() + 30_000L, false)
                    fallback
                } else {
                    lastDohSummary = "failed"
                    emptyList()
                }
            }
            mine.complete(finalResult)
            finalResult
        } catch (t: Throwable) {
            mine.complete(emptyList())
            throw t
        } finally {
            inFlight.remove(normalized, mine)
        }
    }

    fun reportIpFailure(host: String, failed: Inet4Address) {
        val normalized = normalizeHost(host) ?: return
        val entry = cache[normalized] ?: return
        if (entry.ips.size <= 1) {
            if (entry.ips.firstOrNull() == failed) cache.remove(normalized)
            return
        }
        val rotated = entry.ips.filter { it != failed } + failed
        cache[normalized] = entry.copy(ips = rotated)
    }

    private suspend fun resolveSanctionDomain(host: String, backendSocksPort: Int): List<Inet4Address> {
        val txId = nextTxId()
        val query = buildDnsQuery(host, txId)
        val preferred = if (isGamingSanctionDomain(host)) {
            workingGamingAntiSanction.ifEmpty { gamingAntiSanctionEndpoints }
        } else {
            workingGeneralAntiSanction.ifEmpty { generalAntiSanctionEndpoints }
        }

        val racers = mutableListOf<suspend ((Closeable) -> Unit) -> List<Inet4Address>>()
        for ((ip, port) in preferred.take(6)) {
            racers.add { reg -> queryUdpResolver(ip, port, query, txId, reg, antiSanction = true) }
        }
        racers.add { reg -> querySingleDoh(ANTI_SANCTION_DOH, query, Proxy.NO_PROXY, reg, antiSanction = true) }

        val first = raceResolversWithCloseables(2000L, racers)
        if (first.isNotEmpty()) return first

        if (backendSocksPort > 0) {
            val proxy = Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", backendSocksPort))
            return querySingleDoh(ANTI_SANCTION_DOH, query, proxy, null, antiSanction = true)
        }
        return emptyList()
    }

    private suspend fun resolveUncensoredDomain(host: String, backendSocksPort: Int): List<Inet4Address> {
        val txId = nextTxId()
        val query = buildDnsQuery(host, txId)

        val isManagedCensored = isIranCensoredDomain(host)
        val wave1 = mutableListOf<suspend ((Closeable) -> Unit) -> List<Inet4Address>>()
        if (!isManagedCensored) {
            wave1.add { querySystemDns(host) }
        }
        for ((ip, port) in nonStandardUdpResolvers) {
            wave1.add { reg -> queryUdpResolver(ip, port, query, txId, reg, antiSanction = false) }
        }
        for ((ip, port) in publicTcpResolvers.take(4)) {
            wave1.add { reg -> queryTcpResolver(ip, port, query, txId, reg) }
        }
        for (endpoint in dohEndpoints.take(5)) {
            wave1.add { reg -> querySingleDoh(endpoint, query, Proxy.NO_PROXY, reg, antiSanction = false) }
        }

        val first = raceResolversWithCloseables(2000L, wave1)
        if (first.isNotEmpty()) return first

        val splitWave = splitHelloDohEndpoints.map<String, suspend ((Closeable) -> Unit) -> List<Inet4Address>> { ep ->
            { reg -> querySingleDoh(ep, query, Proxy.NO_PROXY, reg, antiSanction = false, useSplitHello = true) }
        }
        val splitRes = raceResolversWithCloseables(2200L, splitWave)
        if (splitRes.isNotEmpty()) return splitRes

        if (backendSocksPort > 0) {
            val proxy = Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", backendSocksPort))
            val wave2 = mutableListOf<suspend ((Closeable) -> Unit) -> List<Inet4Address>>()
            for (endpoint in dohEndpoints) {
                wave2.add { reg -> querySingleDoh(endpoint, query, proxy, reg, antiSanction = false) }
            }
            for ((ip, port) in publicTcpResolvers) {
                wave2.add { reg -> queryTcpResolver(ip, port, query, txId, reg) }
            }
            return raceResolversWithCloseables(2600L, wave2)
        }
        return emptyList()
    }

    private fun nextTxId(): Int = (queryIdSeq.getAndIncrement() and 0xFFFF) or 1

    private fun querySystemDns(host: String): List<Inet4Address> {
        return try {
            val addresses = InetAddress.getAllByName(host)
            val parsed = mutableListOf<Inet4Address>()
            for (addr in addresses) {
                if (addr is Inet4Address && !isPoisonedOrInvalidIPv4(addr) && !parsed.contains(addr)) {
                    parsed.add(addr)
                    if (parsed.size >= 8) break
                }
            }
            if (parsed.isNotEmpty() && (lastDohSummary == "pending" || lastDohSummary == "failed" || lastDohSummary == "edge-fallback")) {
                lastDohSummary = "sys-dns"
            }
            parsed
        } catch (_: Exception) {
            emptyList()
        }
    }

    private fun queryUdpResolver(
        ip: String,
        port: Int,
        query: ByteArray,
        expectedId: Int,
        registerCloseable: ((Closeable) -> Unit)?,
        antiSanction: Boolean
    ): List<Inet4Address> {
        return try {
            DatagramSocket().use { socket ->
                registerCloseable?.invoke(socket)
                datagramProtector?.invoke(socket)
                socket.soTimeout = if (antiSanction) 1100 else 1300
                val addr = InetAddress.getByName(ip)
                socket.send(DatagramPacket(query, query.size, addr, port))
                val buf = ByteArray(1500)
                val reply = DatagramPacket(buf, buf.size)
                socket.receive(reply)
                if (reply.address.hostAddress != ip) return emptyList()
                val parsed = parseCleanIPv4List(buf.copyOf(reply.length), expectedId, antiSanction)
                if (parsed.isNotEmpty()) {
                    lastDohSummary = if (antiSanction) "anti-sanction ($ip)" else "dns ($ip:$port)"
                }
                parsed
            }
        } catch (_: Exception) {
            emptyList()
        }
    }

    private fun queryTcpResolver(
        ip: String,
        port: Int,
        query: ByteArray,
        expectedId: Int,
        registerCloseable: ((Closeable) -> Unit)?
    ): List<Inet4Address> {
        return try {
            Socket().use { socket ->
                registerCloseable?.invoke(socket)
                socketProtector?.invoke(socket)
                socket.connect(InetSocketAddress(ip, port), 1200)
                socket.soTimeout = 1300
                val out = socket.getOutputStream()
                out.write(byteArrayOf(((query.size shr 8) and 0xFF).toByte(), (query.size and 0xFF).toByte()))
                out.write(query)
                out.flush()
                val input = DataInputStream(socket.getInputStream())
                val msgLen = input.readUnsignedShort()
                if (msgLen !in 12..4096) return emptyList()
                val body = ByteArray(msgLen)
                input.readFully(body)
                val parsed = parseCleanIPv4List(body, expectedId, antiSanction = false)
                if (parsed.isNotEmpty()) lastDohSummary = "dns-tcp ($ip:$port)"
                parsed
            }
        } catch (_: Exception) {
            emptyList()
        }
    }

    private fun querySingleDoh(
        endpoint: String,
        query: ByteArray,
        proxy: Proxy,
        registerCloseable: ((Closeable) -> Unit)?,
        antiSanction: Boolean,
        useSplitHello: Boolean = false
    ): List<Inet4Address> {
        var conn: HttpURLConnection? = null
        return try {
            conn = (URL(endpoint).openConnection(proxy) as HttpURLConnection).apply {
                connectTimeout = 1800
                readTimeout = 2000
                requestMethod = "POST"
                doOutput = true
                useCaches = false
                setRequestProperty("Content-Type", "application/dns-message")
                setRequestProperty("Accept", "application/dns-message")
                setRequestProperty("User-Agent", "Beshkan-Android/0.4.0")
                if (useSplitHello && this is javax.net.ssl.HttpsURLConnection) {
                    sslSocketFactory = SplitHelloSslSocketFactory(socketProtector)
                }
            }
            val activeConn = conn
            registerCloseable?.invoke(Closeable { activeConn.disconnect() })
            activeConn.outputStream.use { it.write(query) }
            if (activeConn.responseCode !in 200..299) return emptyList()
            val body = activeConn.inputStream.use { it.readBytes() }
            val expectedId = ((query[0].toInt() and 0xFF) shl 8) or (query[1].toInt() and 0xFF)
            val parsed = parseCleanIPv4List(body, expectedId, antiSanction)
            if (parsed.isNotEmpty()) {
                lastDohSummary = when {
                    antiSanction -> "anti-sanction-doh"
                    useSplitHello -> "split-doh"
                    else -> "doh"
                }
            }
            parsed
        } catch (_: Exception) {
            emptyList()
        } finally {
            try { conn?.disconnect() } catch (_: Exception) {}
        }
    }

    private suspend fun raceResolversWithCloseables(
        timeoutMs: Long,
        tasks: List<suspend ((Closeable) -> Unit) -> List<Inet4Address>>
    ): List<Inet4Address> {
        if (tasks.isEmpty()) return emptyList()
        val closeables = CopyOnWriteArrayList<Closeable>()
        val result = CompletableDeferred<List<Inet4Address>>()
        val remaining = AtomicInteger(tasks.size)

        val winner = withTimeoutOrNull(timeoutMs) {
            coroutineScope {
                val jobs = tasks.map { task ->
                    launch(Dispatchers.IO) {
                        val res = try {
                            task { c -> closeables.add(c) }
                        } catch (_: CancellationException) {
                            emptyList()
                        } catch (_: Exception) {
                            emptyList()
                        }
                        if (res.isNotEmpty()) {
                            result.complete(res)
                        } else if (remaining.decrementAndGet() == 0) {
                            result.complete(emptyList())
                        }
                    }
                }
                val found = result.await()
                jobs.forEach { it.cancel() }
                closeables.forEach { c -> try { c.close() } catch (_: Exception) {} }
                found
            }
        }
        if (winner == null) {
            closeables.forEach { c -> try { c.close() } catch (_: Exception) {} }
        }
        return winner ?: emptyList()
    }

    private fun getFallbackPool(host: String): List<Inet4Address> {
        val raw = when {
            matchesAny(host, discordDomains) -> discordEdgeIps
            matchesAny(host, telegramDomains) -> telegramIps
            matchesAny(host, youtubeDomains) -> youtubeIps
            matchesAny(host, steamDomains) -> steamIps
            matchesAny(host, robloxDomains) -> robloxIps
            matchesAny(host, twitterCdnDomains) -> twitterCdnIps
            matchesAny(host, twitterDomains) -> twitterIps
            matchesAny(host, twitchDomains) -> twitchIps
            matchesAny(host, spotifyImageFastlyDomains) -> spotifyImageFastlyIps
            matchesAny(host, redditDomains) -> redditIps
            matchesAny(host, soundCloudDomains) -> soundCloudIps
            matchesAny(host, pinterestDomains) -> pinterestIps
            else -> return emptyList()
        }
        if (raw.isEmpty()) return emptyList()
        val start = (edgeRoundRobin.getAndIncrement() and 0x7FFFFFFF) % raw.size
        return List(raw.size) { idx -> raw[(start + idx) % raw.size] }
    }

    data class DnsQuestion(val qname: String, val qtype: Int, val qclass: Int, val endOffset: Int)

    companion object {
        private const val ANTI_SANCTION_DOH = "https://dns.403.online/dns-query"

        private val nonStandardUdpResolvers = listOf(
            "208.67.220.220" to 443,
            "208.67.222.222" to 443,
            "77.88.8.8" to 1253,
            "77.88.8.1" to 1253,
            "208.67.222.222" to 5353,
            "208.67.220.220" to 5353,
            "94.140.14.14" to 5353
        )

        private val publicTcpResolvers = listOf(
            "208.67.220.220" to 5353,
            "94.140.14.14" to 5353,
            "208.67.222.222" to 5353,
            "77.88.8.8" to 1253,
            "77.88.8.1" to 1253,
            "1.1.1.1" to 53,
            "8.8.8.8" to 53
        )

        private val dohEndpoints = listOf(
            "https://1.1.1.1/dns-query",
            "https://1.0.0.1/dns-query",
            "https://8.8.8.8/dns-query",
            "https://8.8.4.4/dns-query",
            "https://9.9.9.9/dns-query",
            "https://94.140.14.14/dns-query",
            "https://dns.google/dns-query",
            "https://dns.adguard-dns.com/dns-query",
            "https://doh.dns.sb/dns-query",
            "https://dns.quad9.net/dns-query",
            "https://freedns.controld.com/p0"
        )

        private val splitHelloDohEndpoints = listOf(
            "https://1.1.1.1/dns-query",
            "https://8.8.8.8/dns-query",
            "https://94.140.14.14/dns-query",
            "https://dns.google/dns-query"
        )

        private val gamingAntiSanctionEndpoints = listOf(
            "78.157.42.100" to 53,
            "78.157.42.101" to 53,
            "10.202.10.10" to 53,
            "10.202.10.11" to 53,
            "94.103.125.157" to 53,
            "94.103.125.158" to 53,
            "91.92.255.160" to 53,
            "10.202.10.202" to 53,
            "10.202.10.102" to 53,
            "178.22.122.100" to 53,
            "185.51.200.2" to 53,
            "185.55.226.26" to 53,
            "185.55.225.25" to 53,
            "85.15.1.14" to 53,
            "85.15.1.15" to 53
        )

        private val generalAntiSanctionEndpoints = listOf(
            "10.202.10.202" to 53,
            "10.202.10.102" to 53,
            "178.22.122.100" to 53,
            "185.51.200.2" to 53,
            "185.55.226.26" to 53,
            "185.55.225.25" to 53,
            "91.92.255.160" to 53,
            "78.157.42.100" to 53,
            "78.157.42.101" to 53,
            "10.202.10.10" to 53,
            "10.202.10.11" to 53,
            "94.103.125.157" to 53,
            "94.103.125.158" to 53
        )

        private val discordDomains = listOf(
            "discord.com", "discord.gg", "discordapp.com", "discordapp.net", "discord.media",
            "discordcdn.com", "discord.co", "discord.gift", "discord.new", "discord.design",
            "discord.dev", "discordstatus.com", "dis.gd", "inv.wtf", "discordsays.com"
        )
        private val telegramDomains = listOf(
            "telegram.org", "t.me", "telegram.me", "telesco.pe", "cdn-telegram.org",
            "telegram-cdn.org", "telegra.ph", "tx.me", "tg.dev", "tdesktop.com"
        )
        private val youtubeDomains = listOf(
            "youtube.com", "youtu.be", "googlevideo.com", "ytimg.com", "ggpht.com",
            "googleusercontent.com", "youtubei.googleapis.com", "youtube.googleapis.com",
            "youtube-nocookie.com", "gvt1.com"
        )
        private val steamDomains = listOf(
            "steamcommunity.com", "steampowered.com", "steamstatic.com", "steamcontent.com",
            "steamgames.com", "steam-chat.com", "steamusercontent.com", "valvesoftware.com"
        )
        private val robloxDomains = listOf("roblox.com", "rbxcdn.com")
        private val twitterCdnDomains = listOf("twimg.com")
        private val twitterDomains = listOf("x.com", "twitter.com", "t.co")
        private val twitchDomains = listOf("twitch.tv", "jtvnw.net", "ttvnw.net", "twitchcdn.net")
        private val spotifyImageFastlyDomains = listOf(
            "i.scdn.co", "mosaic.scdn.co", "daily-mix.scdn.co", "newjams-images.scdn.co",
            "audio-fa.scdn.co", "audio4-fa.scdn.co", "heads-fa.scdn.co",
            "seeded-session-images.scdn.co", "thisis-images.scdn.co", "lineup-images.scdn.co",
            "charts-images.scdn.co", "canvaz.scdn.co", "encore.scdn.co", "misc.scdn.co",
            "profile-images.scdn.co", "t.scdn.co", "p.scdn.co", "pl.scdn.co",
            "heads-ak.scdn.co", "audio-ak.scdn.co", "scdn.co", "spotifycdn.com",
            "audio-ak-spotify-com.akamaized.net", "audio4-ak-spotify-com.akamaized.net",
            "audio-akp-bbr-spotify-com.akamaized.net", "heads-ak-spotify-com.akamaized.net"
        )
        private val redditDomains = listOf("reddit.com", "redd.it", "redditstatic.com", "redditmedia.com")
        private val soundCloudDomains = listOf("soundcloud.com", "sndcdn.com")
        private val pinterestDomains = listOf("pinterest.com", "pinimg.com", "pin.it")

        private val iranCensoredExclusionDomains = listOf(
            "discord.com", "discord.gg", "discordapp.com", "discordapp.net", "discord.media", "discordcdn.com",
            "discord.co", "discord.gift", "discord.new", "discord.design", "discord.dev", "discordstatus.com",
            "dis.gd", "inv.wtf", "discordsays.com", "cloudflare-ech.com",
            "youtube.com", "youtu.be", "googlevideo.com", "ytimg.com", "ggpht.com", "googleusercontent.com",
            "youtubei.googleapis.com", "youtube-nocookie.com", "youtube.googleapis.com", "gvt1.com",
            "instagram.com", "cdninstagram.com", "threads.net", "threads.com",
            "whatsapp.com", "whatsapp.net", "wa.me",
            "telegram.org", "t.me", "telegram.me", "telesco.pe", "cdn-telegram.org", "telegram-cdn.org",
            "telegra.ph", "tx.me", "tg.dev", "tdesktop.com",
            "x.com", "twitter.com", "twimg.com", "t.co",
            "twitch.tv", "jtvnw.net", "ttvnw.net", "twitchcdn.net",
            "reddit.com", "redd.it", "redditstatic.com", "redditmedia.com",
            "facebook.com", "messenger.com", "fbcdn.net", "fbsbx.com", "facebook.net",
            "soundcloud.com", "sndcdn.com",
            "pinterest.com", "pinimg.com", "pin.it",
            "tiktok.com", "tiktokcdn.com", "tiktokv.com", "ttwstatic.com", "musical.ly",
            "kick.com", "ivschannels.net", "pusher.com",
            "roblox.com", "rbxcdn.com",
            "steamcommunity.com", "steampowered.com", "steamstatic.com", "steamcontent.com", "steamgames.com",
            "steam-chat.com", "steamusercontent.com", "valvesoftware.com"
        ) + spotifyImageFastlyDomains

        private val gamingSanctionDomains = listOf(
            "riotgames.com", "riotcdn.net", "pvp.net", "playvalorant.com", "valorant.com",
            "leagueoflegends.com", "lolesports.com", "rgpub.io",
            "epicgames.com", "epicgames.dev", "epicgamescdn.com", "unrealengine.com",
            "epicgames-download1.akamaized.net", "egdownload.fastly-edge.com",
            "fortnite.com", "rocketleague.com", "psyonix.com", "easy.ac", "eac-cdn.com",
            "rockstargames.com", "rsg.sc", "take2games.com",
            "gamedownloads-rockstargames-com.akamaized.net", "media-rockstargames-com.akamaized.net",
            "ea.com", "origin.com", "respawn.com", "electronicarts.com", "tnt-ea.com",
            "battlefield.com", "origin-a.akamaihd.net", "eaassets-a.akamaihd.net",
            "battle.net", "blizzard.com", "activision.com", "callofduty.com", "overwatch.com",
            "demonware.net", "blzddist1-a.akamaihd.net",
            "ubisoft.com", "ubi.com", "uplay.com", "rainbow6.com", "battleye.com",
            "xboxlive.com", "xbox.com", "playfabapi.com",
            "minecraft.net", "mojang.com", "minecraftservices.com",
            "pubg.com", "pubgmobile.com", "krafton.com", "battlegrounds.com",
            "supercell.com", "supercell.net", "brawlstarsgame.com", "clashroyale.com", "clashofclans.com",
            "warframe.com", "digitalextremes.com", "deadbydaylight.com", "bhvr.com",
            "pathofexile.com", "pathofexile2.com", "faceit.com", "faceit-cdn.net",
            "gog.com", "gogalaxy.com", "hoyoverse.com", "mihoyo.com", "hoyolab.com", "starrail.com",
            "kurogames.com", "curseforge.com", "modrinth.com", "fivem.net", "cfx.re"
        )

        private val generalSanctionDomains = listOf(
            "chatgpt.com", "openai.com", "oaistatic.com", "oaiusercontent.com", "sora.com",
            "gemini.google.com", "aistudio.google.com", "generativelanguage.googleapis.com",
            "makersuite.google.com", "notebooklm.google.com", "ai.google.dev",
            "alkalimakersuite-pa.clients6.google.com", "proactivebackend-pa.googleapis.com",
            "signaler-pa.clients6.google.com", "bard.google.com",
            "claude.ai", "anthropic.com", "claudeusercontent.com",
            "docker.io", "docker.com", "ghcr.io",
            "api.githubcopilot.com", "copilot-proxy.githubusercontent.com",
            "cursor.sh", "cursor.com", "huggingface.co", "cdn-lfs.huggingface.co",
            "npmjs.org", "pypi.org", "files.pythonhosted.org",
            "gitlab.com", "developers.google.com", "marketplace.visualstudio.com",
            "open.spotify.com", "spotify.com", "accounts.spotify.com",
            "api.spotify.com", "api-partner.spotify.com", "spclient.wg.spotify.com",
            "gew1-spclient.spotify.com", "gae2-spclient.spotify.com", "guc3-spclient.spotify.com",
            "gew4-spclient.spotify.com", "apresolve.spotify.com", "ap.spotify.com",
            "resolve.spotify.com", "login5.spotify.com", "clienttoken.spotify.com",
            "dealer.spotify.com", "gew1-dealer.spotify.com", "xpui.app.spotify.com", "spoti.fi"
        )

        private val discordEdgeIps = listOf(
            "162.159.135.232", "162.159.136.232", "162.159.137.232", "162.159.138.232"
        ).mapNotNull { parseLiteralIPv4(it) }
        private val telegramIps = listOf("149.154.167.99", "149.154.166.110", "149.154.175.209").mapNotNull { parseLiteralIPv4(it) }
        private val youtubeIps = listOf("142.251.153.4", "142.251.152.4", "172.217.171.78", "142.250.185.14").mapNotNull { parseLiteralIPv4(it) }
        private val steamIps = listOf("23.214.122.40", "104.96.143.153", "155.133.248.100").mapNotNull { parseLiteralIPv4(it) }
        private val robloxIps = listOf("128.116.102.3", "128.116.114.3", "128.116.127.3").mapNotNull { parseLiteralIPv4(it) }
        private val twitterCdnIps = listOf("146.75.120.159", "146.75.116.159").mapNotNull { parseLiteralIPv4(it) }
        private val twitterIps = listOf("172.66.0.227", "162.159.140.229").mapNotNull { parseLiteralIPv4(it) }
        private val twitchIps = listOf("151.101.2.214", "151.101.66.214").mapNotNull { parseLiteralIPv4(it) }
        private val spotifyImageFastlyIps = listOf("199.232.210.248", "199.232.214.248").mapNotNull { parseLiteralIPv4(it) }
        private val redditIps = listOf("151.101.1.140", "151.101.65.140").mapNotNull { parseLiteralIPv4(it) }
        private val soundCloudIps = listOf("18.66.112.74", "52.84.150.57").mapNotNull { parseLiteralIPv4(it) }
        private val pinterestIps = listOf("151.101.0.84", "151.101.64.84").mapNotNull { parseLiteralIPv4(it) }

        fun normalizeHost(host: String?): String? {
            val clean = host?.trim()?.trimEnd('.')?.lowercase(Locale.US) ?: return null
            return clean.takeIf { it.isNotEmpty() }
        }

        fun matchesAny(host: String, suffixes: Collection<String>): Boolean {
            val h = normalizeHost(host) ?: return false
            for (s in suffixes) {
                val clean = s.trim().trimEnd('.').lowercase(Locale.US)
                if (clean.isNotEmpty() && (h == clean || h.endsWith(".$clean"))) return true
            }
            return false
        }

        fun isIranCensoredDomain(host: String): Boolean = matchesAny(host, iranCensoredExclusionDomains)

        fun isGamingSanctionDomain(host: String): Boolean {
            val h = normalizeHost(host) ?: return false
            if (isIranCensoredDomain(h)) return false
            return matchesAny(h, gamingSanctionDomains)
        }

        fun isSanctionBypassDomain(host: String): Boolean {
            val h = normalizeHost(host) ?: return false
            if (isIranCensoredDomain(h)) return false
            return matchesAny(h, gamingSanctionDomains) || matchesAny(h, generalSanctionDomains)
        }

        fun isDiscordManagedDomain(host: String): Boolean = matchesAny(host, discordDomains)

        fun isKnownDiscordEdgeIp(ip: InetAddress): Boolean {
            if (ip !is Inet4Address) return false
            val b = ip.address
            val o0 = b[0].toInt() and 0xFF
            val o1 = b[1].toInt() and 0xFF
            val o2 = b[2].toInt() and 0xFF
            return o0 == 162 && o1 == 159 && o2 in 128..143
        }

        fun isTelegramDcIp(ip: InetAddress): Boolean {
            if (ip !is Inet4Address) return false
            val b = ip.address
            val o0 = b[0].toInt() and 0xFF
            val o1 = b[1].toInt() and 0xFF
            val o2 = b[2].toInt() and 0xFF
            return (o0 == 149 && o1 == 154 && o2 in 160..175) ||
                (o0 == 91 && o1 == 108 && (o2 in 4..11 || o2 in 56..59))
        }

        fun isPoisonedOrInvalidIPv4(ip: Inet4Address): Boolean {
            val b = ip.address
            val o0 = b[0].toInt() and 0xFF
            val o1 = b[1].toInt() and 0xFF
            val o2 = b[2].toInt() and 0xFF
            val o3 = b[3].toInt() and 0xFF
            if (o0 == 0 || o0 == 127 || o0 >= 224) return true
            if (o0 == 10) return true
            if (o0 == 172 && o1 in 16..31) return true
            if (o0 == 192 && o1 == 168) return true
            if (o0 == 169 && o1 == 254) return true
            if (o0 == 198 && (o1 == 18 || o1 == 19)) return true
            if (o0 == 195 && o1 == 175 && o2 == 254 && (o3 == 2 || o3 == 3)) return true
            return false
        }

        fun isValidAntiSanctionIPv4(ip: Inet4Address): Boolean {
            val b = ip.address
            val o0 = b[0].toInt() and 0xFF
            val o1 = b[1].toInt() and 0xFF
            val o2 = b[2].toInt() and 0xFF
            val o3 = b[3].toInt() and 0xFF
            if (o0 == 10 && o1 == 202) return true
            if (o0 == 10 && o1 == 10 && o2 == 34) return false
            if (o0 == 195 && o1 == 175 && o2 == 254 && (o3 == 2 || o3 == 3)) return false
            return !isPoisonedOrInvalidIPv4(ip)
        }

        fun isPoisonedIPv6(ip: Inet6Address): Boolean {
            val b = ip.address
            return (b[0].toInt() and 0xFF) == 0x2A &&
                (b[1].toInt() and 0xFF) == 0x01 &&
                (b[2].toInt() and 0xFF) == 0x03 &&
                (b[3].toInt() and 0xFF) == 0x58 &&
                (b[4].toInt() and 0xFF) == 0x40 &&
                (b[5].toInt() and 0xFF) == 0x14 &&
                (b[6].toInt() and 0xFF) == 0x0A &&
                (b[7].toInt() and 0xFF) == 0x00 &&
                (b[15].toInt() and 0xFF) == 0x03
        }

        fun parseLiteralIPv4(value: String): Inet4Address? {
            val parts = value.split('.')
            if (parts.size != 4) return null
            val bytes = ByteArray(4)
            for (i in 0 until 4) {
                val n = parts[i].toIntOrNull() ?: return null
                if (n !in 0..255) return null
                bytes[i] = n.toByte()
            }
            return InetAddress.getByAddress(bytes) as? Inet4Address
        }

        private fun ipv4ToInt(ip: Inet4Address): Int {
            val b = ip.address
            return ((b[0].toInt() and 0xFF) shl 24) or
                ((b[1].toInt() and 0xFF) shl 16) or
                ((b[2].toInt() and 0xFF) shl 8) or
                (b[3].toInt() and 0xFF)
        }

        fun buildDnsQuery(host: String, txId: Int): ByteArray {
            val out = ByteArrayOutputStream()
            out.write((txId shr 8) and 0xFF)
            out.write(txId and 0xFF)
            out.write(0x01); out.write(0x00)
            out.write(0x00); out.write(0x01)
            out.write(0x00); out.write(0x00)
            out.write(0x00); out.write(0x00)
            out.write(0x00); out.write(0x00)
            for (label in host.trim('.').split('.')) {
                val bytes = label.toByteArray(Charsets.US_ASCII)
                if (bytes.isEmpty() || bytes.size > 63) continue
                out.write(bytes.size)
                out.write(bytes)
            }
            out.write(0x00)
            out.write(0x00); out.write(0x01)
            out.write(0x00); out.write(0x01)
            return out.toByteArray()
        }

        fun tryExtractQuestion(packet: ByteArray): DnsQuestion? {
            if (packet.size < 17) return null
            val qdCount = readU16(packet, 4)
            if (qdCount < 1) return null
            var pos = 12
            val labels = mutableListOf<String>()
            while (pos < packet.size) {
                val len = packet[pos].toInt() and 0xFF
                if (len == 0) {
                    pos++
                    break
                }
                if ((len and 0xC0) != 0) return null
                pos++
                if (pos + len > packet.size) return null
                labels.add(String(packet, pos, len, Charsets.US_ASCII))
                pos += len
            }
            if (pos + 4 > packet.size) return null
            val qtype = readU16(packet, pos)
            val qclass = readU16(packet, pos + 2)
            return DnsQuestion(labels.joinToString(".").lowercase(Locale.US), qtype, qclass, pos + 4)
        }

        fun buildDnsResponse(query: ByteArray, ips: List<Inet4Address>, emptyNoError: Boolean): ByteArray? {
            val q = tryExtractQuestion(query) ?: return null
            val out = ByteArrayOutputStream()
            out.write(query, 0, 2)
            out.write(0x81); out.write(0x80)
            out.write(0x00); out.write(0x01)
            val anCount = if (emptyNoError) 0 else ips.size.coerceAtMost(8)
            out.write((anCount shr 8) and 0xFF); out.write(anCount and 0xFF)
            out.write(0x00); out.write(0x00)
            out.write(0x00); out.write(0x00)
            out.write(query, 12, q.endOffset - 12)
            if (!emptyNoError) {
                for (ip in ips.take(8)) {
                    out.write(0xC0); out.write(0x0C)
                    out.write(0x00); out.write(0x01)
                    out.write(0x00); out.write(0x01)
                    out.write(0x00); out.write(0x00); out.write(0x00); out.write(0x3C)
                    out.write(0x00); out.write(0x04)
                    out.write(ip.address)
                }
            }
            return out.toByteArray()
        }

        fun parseCleanIPv4List(body: ByteArray, expectedId: Int, antiSanction: Boolean = false): List<Inet4Address> {
            if (body.size < 12) return emptyList()
            if (readU16(body, 0) != (expectedId and 0xFFFF)) return emptyList()
            val flags = readU16(body, 2)
            if ((flags and 0x8000) == 0 || (flags and 0x000F) != 0) return emptyList()
            val qdCount = readU16(body, 4)
            val anCount = readU16(body, 6)
            var pos = 12
            repeat(qdCount) {
                pos = skipDnsName(body, pos) ?: return emptyList()
                pos += 4
                if (pos > body.size) return emptyList()
            }
            val result = mutableListOf<Inet4Address>()
            repeat(anCount) {
                pos = skipDnsName(body, pos) ?: return result
                if (pos + 10 > body.size) return result
                val type = readU16(body, pos)
                val clazz = readU16(body, pos + 2)
                val rdLen = readU16(body, pos + 8)
                pos += 10
                if (pos + rdLen > body.size) return result
                if (type == 1 && clazz == 1 && rdLen == 4) {
                    val ip = InetAddress.getByAddress(body.copyOfRange(pos, pos + 4)) as? Inet4Address
                    if (ip != null) {
                        val valid = if (antiSanction) isValidAntiSanctionIPv4(ip) else !isPoisonedOrInvalidIPv4(ip)
                        if (valid && !result.contains(ip)) result.add(ip)
                    }
                }
                pos += rdLen
            }
            return result
        }

        private fun skipDnsName(data: ByteArray, start: Int): Int? {
            var pos = start
            var steps = 0
            while (pos < data.size && steps < 128) {
                val len = data[pos].toInt() and 0xFF
                if (len == 0) return pos + 1
                if ((len and 0xC0) == 0xC0) {
                    return if (pos + 1 < data.size) pos + 2 else null
                }
                pos += 1 + len
                steps++
            }
            return null
        }

        private fun readU16(data: ByteArray, offset: Int): Int =
            ((data[offset].toInt() and 0xFF) shl 8) or (data[offset + 1].toInt() and 0xFF)
    }
}
