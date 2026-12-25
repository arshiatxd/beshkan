package com.beshkan.app.engine

import com.beshkan.app.model.AppSettings
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.awaitAll
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withPermit
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.net.DatagramSocket
import java.net.HttpURLConnection
import java.net.InetSocketAddress
import java.net.Proxy
import java.net.Socket
import java.net.URL
import java.net.URLDecoder
import java.net.URLEncoder
import java.time.Instant
import java.util.Base64
import java.util.Random
import javax.net.ssl.HttpsURLConnection

data class WarpCredentials(
    val privateKey: String,
    val addressV4: String,
    val addressV6: String,
    val reserved: IntArray,
    val peerPublicKey: String
)

data class MtprotoProxyItem(
    val server: String,
    val port: Int,
    val secret: String,
    val isFakeTls: Boolean,
    val latencyMs: Long = 0L
) {
    val tgUri: String
        get() = "tg://proxy?server=${URLEncoder.encode(server, "UTF-8")}&port=$port&secret=${URLEncoder.encode(secret, "UTF-8")}"
}

data class SmartTunnelResult(
    val success: Boolean,
    val tunnelPort: Int,
    val modeLabel: String,
    val latencyMs: Long,
    val updatedSettings: AppSettings,
    val error: String = ""
)

object SmartTunnelManager {
    private const val DEFAULT_WARP_PUBKEY = "bmXOC+F1FxEMF9dyiK2H5/1SUtzH0JuVo51h2wPfgyo="

    private val warpApiHosts = listOf(
        "zero-trust-client.cloudflareclient.com",
        "api.cloudflareclient.com"
    )

    private val mtprotoFeedUrls = listOf(
        "https://raw.githubusercontent.com/SoliSpirit/mtproto/master/verified.txt",
        "https://raw.githubusercontent.com/tgmtproxy/telegram-mtproto-proxy-list/main/proxies.txt",
        "https://raw.githubusercontent.com/SoliSpirit/mtproto/master/all_proxies.txt",
        "https://raw.githubusercontent.com/Grim1313/mtproto-for-telegram/master/all_proxies.txt"
    )

    private val publicFallbackFeedUrls = listOf(
        "https://raw.githubusercontent.com/barry-far/V2ray-Config/main/Sub1.txt",
        "https://raw.githubusercontent.com/barry-far/V2ray-Config/main/Sub2.txt",
        "https://raw.githubusercontent.com/mahdibland/ShadowsocksAggregator/master/sub/sub_merge.txt"
    )

    private val wellKnownWarpEndpoints = listOf(
        "162.159.192.1:2408",
        "162.159.195.1:500",
        "188.114.97.1:4500",
        "162.159.192.5:1701",
        "8.6.112.1:2408",
        "8.34.70.1:4500"
    )

    private val preferredTcpPorts = setOf(443, 8443, 2053, 2083, 2096, 80, 8080)

    suspend fun generateX25519(nativeLibDir: String, cacheDir: File): Pair<String, String>? =
        withContext(Dispatchers.IO) {
            val bin = File(nativeLibDir, "libxray.so")
            if (bin.exists()) {
                try {
                    val proc = ProcessBuilder(bin.absolutePath, "x25519")
                        .directory(cacheDir)
                        .redirectErrorStream(true)
                        .start()
                    val text = proc.inputStream.bufferedReader().use { it.readText() }
                    proc.waitFor()
                    var priv = ""
                    var pub = ""
                    for (raw in text.lineSequence()) {
                        val line = raw.trim()
                        val c = line.indexOf(':')
                        if (c < 0) continue
                        val k = line.substring(0, c).trim()
                        val v = line.substring(c + 1).trim()
                        if (k.contains("Private", ignoreCase = true)) priv = normalizeB64Key(v)
                        else if (k.contains("Public", ignoreCase = true)) pub = normalizeB64Key(v)
                    }
                    if (priv.isNotEmpty() && pub.isNotEmpty()) return@withContext priv to pub
                } catch (_: Exception) {
                }
            }
            try {
                val priv = WarpCrypto.generatePrivateKey()
                val pub = WarpCrypto.x25519Dh(priv, null)
                Base64.getEncoder().encodeToString(priv) to Base64.getEncoder().encodeToString(pub)
            } catch (_: Exception) {
                null
            }
        }

    suspend fun registerWarpAccount(
        nativeLibDir: String,
        cacheDir: File,
        bootstrapSocksPort: Int?,
        socketProtector: ((Socket) -> Unit)? = null
    ): WarpCredentials? {
        val keys = generateX25519(nativeLibDir, cacheDir) ?: return null

        for (host in warpApiHosts) {
            val v0i = tryRegisterV0i(host, keys, bootstrapSocksPort, socketProtector)
            if (v0i != null) return v0i
        }

        val legacyBody = JSONObject().apply {
            put("key", keys.second)
            put("install_id", "")
            put("fcm_token", "")
            put("tos", Instant.now().toString())
            put("model", "Android")
            put("type", "Android")
            put("locale", "en_US")
        }.toString()

        for (host in warpApiHosts) {
            val resp = sendJsonWithStrategies(
                method = "POST",
                url = "https://$host/v0a2158/reg",
                jsonBody = legacyBody,
                bearerToken = null,
                userAgent = "okhttp/3.12.1",
                cfClientVersion = "a-6.11-2223",
                socksPort = bootstrapSocksPort,
                socketProtector = socketProtector
            ) ?: continue
            val parsed = parseWarpConfig(resp, keys.first)
            if (parsed != null) return parsed
        }
        return null
    }

    suspend fun scanCleanWarpEndpoints(
        profile: IspProfile,
        maxResults: Int = 4,
        datagramProtector: ((DatagramSocket) -> Unit)? = null,
        socketProtector: ((Socket) -> Unit)? = null,
        creds: WarpCredentials? = null,
        routeBook: WarpRouteBook? = null,
        preferredDisguise: DisguiseKind? = null
    ): List<Pair<String, Long>> = withContext(Dispatchers.IO) {
        val _ignored = socketProtector
        val rng = Random()
        val orderedPrefixes = linkedSetOf<String>()
        orderedPrefixes.addAll(profile.preferredWarpPrefixes)
        orderedPrefixes.addAll(IspProfileCatalog.ALL_CONSUMER_WARP_PREFIXES)

        val hosts = intArrayOf(1, 2, 3, 5, 7, 10, 15, 24, 38, 65, 101, 137, 192, 200)
        val candidates = linkedSetOf<String>()
        wellKnownWarpEndpoints.forEach { candidates.add(it) }

        for (prefix in orderedPrefixes) {
            for (i in 0 until 2) {
                val h = hosts[rng.nextInt(hosts.size)]
                val p = if (i == 0 && profile.preferredWarpPorts.isNotEmpty()) {
                    profile.preferredWarpPorts[rng.nextInt(profile.preferredWarpPorts.size)]
                } else {
                    IspProfileCatalog.ALL_WARP_PORTS[rng.nextInt(IspProfileCatalog.ALL_WARP_PORTS.size)]
                }
                candidates.add("$prefix.$h:$p")
            }
        }

        val privKey = try {
            val raw = creds?.privateKey?.takeIf { it.isNotBlank() }?.let { Base64.getDecoder().decode(normalizeB64Key(it)) }
            if (raw != null && raw.size == 32) raw else WarpCrypto.generatePrivateKey()
        } catch (_: Exception) {
            WarpCrypto.generatePrivateKey()
        }
        val staticPub = WarpCrypto.x25519Dh(privKey, null)
        val peerPub = try {
            val raw = Base64.getDecoder().decode(normalizeB64Key(creds?.peerPublicKey?.ifBlank { DEFAULT_WARP_PUBKEY } ?: DEFAULT_WARP_PUBKEY))
            if (raw.size == 32) raw else Base64.getDecoder().decode(DEFAULT_WARP_PUBKEY)
        } catch (_: Exception) {
            Base64.getDecoder().decode(DEFAULT_WARP_PUBKEY)
        }

        val disguise = preferredDisguise ?: profile.preferredDisguises.firstOrNull() ?: DisguiseKind.QUIC
        val gate = Semaphore(16)
        val results = coroutineScope {
            candidates.take(34).map { ep ->
                async {
                    gate.withPermit {
                        val c = ep.lastIndexOf(':')
                        val ip = ep.substring(0, c)
                        val port = ep.substring(c + 1).toInt()
                        val rtt = WarpHandshakeScanner.probeEndpoint(ip, port, privKey, staticPub, peerPub, disguise, 1100, datagramProtector)
                        if (rtt > 0L) ep to rtt else null
                    }
                }
            }.awaitAll().filterNotNull()
        }

        val book = routeBook ?: WarpRouteBook()
        book.attemptOrder(results, System.currentTimeMillis()).take(maxResults.coerceAtLeast(1))
    }

    fun buildFreedomFragmentXrayConfigJson(
        spec: com.beshkan.app.model.XrayFragmentSpec,
        localSocksPort: Int
    ): String {
        val inbound = JSONObject()
            .put("tag", "socks-in")
            .put("listen", "127.0.0.1")
            .put("port", localSocksPort)
            .put("protocol", "socks")
            .put("settings", JSONObject().put("auth", "noauth").put("udp", true))

        val fragmentObj = JSONObject()
            .put("packets", spec.packets.ifBlank { "tlshello" })
            .put("length", spec.length.ifBlank { "10-20" })
            .put("interval", spec.interval.ifBlank { "10-20" })

        val fragmentOut = JSONObject()
            .put("tag", "fragment-out")
            .put("protocol", "freedom")
            .put("settings", JSONObject().put("domainStrategy", "AsIs").put("fragment", fragmentObj))
            .put("streamSettings", JSONObject().put("sockopt", JSONObject().put("tcpNoDelay", true)))

        val rule = JSONObject()
            .put("type", "field")
            .put("inboundTag", JSONArray().put("socks-in"))
            .put("outboundTag", "fragment-out")

        return JSONObject()
            .put("log", JSONObject().put("loglevel", "warning"))
            .put("inbounds", JSONArray().put(inbound))
            .put("outbounds", JSONArray().put(fragmentOut))
            .put("routing", JSONObject().put("rules", JSONArray().put(rule)))
            .toString()
    }

    fun buildWarpXrayConfigJson(
        outer: WarpCredentials,
        outerEndpoint: String,
        inner: WarpCredentials?,
        innerEndpoint: String?,
        profile: IspProfile,
        localSocksPort: Int,
        disguise: DisguiseKind? = null
    ): String {
        val inbound = JSONObject()
            .put("tag", "socks-in")
            .put("listen", "127.0.0.1")
            .put("port", localSocksPort)
            .put("protocol", "socks")
            .put("settings", JSONObject().put("auth", "noauth").put("udp", true))

        val activeDisguise = disguise ?: profile.preferredDisguises.firstOrNull() ?: DisguiseKind.QUIC
        val noiseRules = PacketDisguise.buildXrayNoises(activeDisguise)
        val noisesArr = JSONArray()
        for (nr in noiseRules) {
            noisesArr.put(
                JSONObject()
                    .put("type", nr.type)
                    .put("packet", nr.packet)
                    .put("delay", nr.delay)
            )
        }
        val noiseOut = JSONObject()
            .put("tag", "noise-out")
            .put("protocol", "freedom")
            .put("settings", JSONObject().put("domainStrategy", "AsIs").put("noises", noisesArr))

        val outerOut = buildWgOutbound("warp-outer", outer, outerEndpoint, "noise-out")
        val outbounds = JSONArray()
        var targetTag = "warp-outer"
        if (inner != null && !innerEndpoint.isNullOrBlank()) {
            outbounds.put(buildWgOutbound("warp-inner", inner, innerEndpoint, "warp-outer"))
            targetTag = "warp-inner"
        }
        outbounds.put(outerOut)
        outbounds.put(noiseOut)
        outbounds.put(JSONObject().put("tag", "direct").put("protocol", "freedom"))

        val rule = JSONObject()
            .put("type", "field")
            .put("inboundTag", JSONArray().put("socks-in"))
            .put("outboundTag", targetTag)

        return JSONObject()
            .put("log", JSONObject().put("loglevel", "warning"))
            .put("inbounds", JSONArray().put(inbound))
            .put("outbounds", outbounds)
            .put("routing", JSONObject().put("rules", JSONArray().put(rule)))
            .toString()
    }

    suspend fun fetchBestMtprotoProxies(
        profile: IspProfile,
        bootstrapSocksPort: Int?,
        maxResults: Int = 3,
        socketProtector: ((Socket) -> Unit)? = null
    ): List<MtprotoProxyItem> = withContext(Dispatchers.IO) {
        val raw = mutableListOf<MtprotoProxyItem>()
        val seen = HashSet<String>()
        for (url in mtprotoFeedUrls) {
            val body = getWithOptionalProxy(url, bootstrapSocksPort, socketProtector) ?: continue
            for (line in body.lineSequence()) {
                val item = parseMtprotoLine(line.trim()) ?: continue
                if (seen.add("${item.server}:${item.port}")) raw.add(item)
            }
            if (raw.size >= 50) break
        }
        if (raw.isEmpty()) return@withContext emptyList()

        val candidates = raw
            .sortedWith(
                compareByDescending<MtprotoProxyItem> { it.isFakeTls }
                    .thenByDescending { profile.preferredMtprotoPorts.contains(it.port) }
            )
            .take(28)

        val gate = Semaphore(10)
        val alive = coroutineScope {
            candidates.map { item ->
                async {
                    gate.withPermit {
                        val rtt = probeTcpRtt(item.server, item.port, 1500, socketProtector)
                        if (rtt > 0L) item.copy(latencyMs = rtt) else null
                    }
                }
            }.awaitAll().filterNotNull()
        }
        alive.sortedWith(compareByDescending<MtprotoProxyItem> { it.isFakeTls }.thenBy { it.latencyMs })
            .take(maxResults.coerceAtLeast(1))
    }

    suspend fun fetchPublicTcpFallbackConfigs(
        bootstrapSocksPort: Int?,
        maxCandidates: Int = 6,
        socketProtector: ((Socket) -> Unit)? = null
    ): List<ImportedProxyEntry> = withContext(Dispatchers.IO) {
        val pool = mutableListOf<Triple<ImportedProxyEntry, String, Int>>()
        val seen = HashSet<String>()
        for (url in publicFallbackFeedUrls) {
            val body = getWithOptionalProxy(url, bootstrapSocksPort, socketProtector) ?: continue
            val imported = ProxyFileImporter.importText(body, "fallback.txt").getOrNull() ?: continue
            for (entry in imported.entries) {
                if (!seen.add(entry.uriOrJson)) continue
                val parsed = ProxyUriParser.parse(entry.uriOrJson).getOrNull() ?: continue
                if (parsed.kind != ProxyTransportKind.XRAY) continue
                if (!preferredTcpPorts.contains(parsed.port) || parsed.host.isBlank()) continue
                pool.add(Triple(entry, parsed.host, parsed.port))
                if (pool.size >= 36) break
            }
            if (pool.size >= 36) break
        }
        if (pool.isEmpty()) return@withContext emptyList()

        val gate = Semaphore(10)
        val alive = coroutineScope {
            pool.take(24).map { (entry, host, port) ->
                async {
                    gate.withPermit {
                        val rtt = probeTcpRtt(host, port, 1400, socketProtector)
                        if (rtt > 0L) entry to rtt else null
                    }
                }
            }.awaitAll().filterNotNull()
        }
        alive.sortedBy { it.second }.take(maxCandidates.coerceAtLeast(1)).map { it.first }
    }

    suspend fun startSmartTunnel(
        nativeLibDir: String,
        cacheDir: File,
        settings: AppSettings,
        profile: IspProfile,
        bootstrapSocksPort: Int?,
        runner: XrayRunner,
        datagramProtector: ((DatagramSocket) -> Unit)? = null,
        socketProtector: ((Socket) -> Unit)? = null
    ): SmartTunnelResult {
        var curSettings = settings
        var lastError = "Smart tunnel could not connect."
        val routeBook = WarpRouteBook.fromJson(curSettings.routeBookByIsp[profile.id])
        val nowMs = System.currentTimeMillis()
        val primaryDisguise = profile.preferredDisguises.firstOrNull() ?: DisguiseKind.QUIC

        var accA = loadWarp(curSettings.warpAccountAJson)
        var accB = loadWarp(curSettings.warpAccountBJson)

        if (accA == null) {
            accA = registerWarpAccount(nativeLibDir, cacheDir, bootstrapSocksPort, socketProtector)
            if (accA != null) curSettings = curSettings.copy(warpAccountAJson = saveWarp(accA))
        }
        if (accA != null && profile.preferWarpInWarp && accB == null) {
            accB = registerWarpAccount(nativeLibDir, cacheDir, bootstrapSocksPort, socketProtector)
            if (accB != null) curSettings = curSettings.copy(warpAccountBJson = saveWarp(accB))
        }

        val candidateRoutes = mutableListOf<Pair<String, DisguiseKind>>()
        val seenRoutes = HashSet<String>()

        for (known in routeBook.knownGood(nowMs)) {
            if (seenRoutes.add("${known.endpoint.lowercase()}|${known.disguise.name}")) {
                candidateRoutes.add(known.endpoint to known.disguise)
            }
        }
        curSettings.warpEndpointsByIsp[profile.id]
            ?.takeIf { it.isNotBlank() && !it.contains("162.159.193.") }
            ?.let { ep ->
                if (seenRoutes.add("${ep.lowercase()}|${primaryDisguise.name}")) {
                    candidateRoutes.add(ep to primaryDisguise)
                }
            }

        if (accA != null) {
            val scanDisguises = profile.preferredDisguises.take(2).ifEmpty { listOf(primaryDisguise) }
            for (d in scanDisguises) {
                val scanned = scanCleanWarpEndpoints(profile, 4, datagramProtector, socketProtector, accA, routeBook, d)
                for ((ep, _) in scanned) {
                    if (seenRoutes.add("${ep.lowercase()}|${d.name}")) {
                        candidateRoutes.add(ep to d)
                    }
                }
                if (candidateRoutes.size >= 4) break
            }
            if (candidateRoutes.isEmpty()) {
                wellKnownWarpEndpoints.take(2).forEach { ep ->
                    if (seenRoutes.add("${ep.lowercase()}|${primaryDisguise.name}")) {
                        candidateRoutes.add(ep to primaryDisguise)
                    }
                }
            }
        }

        var degraded: Triple<Pair<String, DisguiseKind>, String, Long>? = null

        fun saveBook(selectedEp: String? = null): AppSettings {
            val rbMap = curSettings.routeBookByIsp.toMutableMap()
            rbMap[profile.id] = routeBook.toJson()
            val epMap = curSettings.warpEndpointsByIsp.toMutableMap()
            if (!selectedEp.isNullOrBlank()) epMap[profile.id] = selectedEp
            curSettings = curSettings.copy(routeBookByIsp = rbMap, warpEndpointsByIsp = epMap)
            return curSettings
        }

        if (accA != null && profile.preferWarpInWarp && accB != null && candidateRoutes.isNotEmpty()) {
            val outer = candidateRoutes[0]
            val innerEp = candidateRoutes.getOrElse(1) { outer }.first
            val tunnelPort = SocksRelayServer.reserveFreeLoopbackPort()
            val cfg = buildWarpXrayConfigJson(accA, outer.first, accB, innerEp, profile, tunnelPort, outer.second)
            val res = runner.startRawConfig(nativeLibDir, cacheDir, cfg, tunnelPort)
            if (res.isSuccess) {
                val (lat, tgOk) = verifyTunnelSocks(tunnelPort)
                if (lat > 0L && tgOk) {
                    routeBook.recordSuccess(outer.first, outer.second, true, nowMs)
                    return SmartTunnelResult(true, tunnelPort, "WARP-in-WARP", lat, saveBook(outer.first))
                }
                if (lat > 0L) {
                    routeBook.recordSuccess(outer.first, outer.second, false, nowMs)
                    degraded = Triple(outer, "WARP-in-WARP", lat)
                } else {
                    routeBook.recordFailure(outer.first, outer.second)
                    lastError = "WARP-in-WARP probe failed"
                }
            } else {
                routeBook.recordFailure(outer.first, outer.second)
                lastError = res.exceptionOrNull()?.message ?: lastError
            }
            runner.stop()
        }

        if (accA != null) {
            for (cand in candidateRoutes.take(4)) {
                val tunnelPort = SocksRelayServer.reserveFreeLoopbackPort()
                val cfg = buildWarpXrayConfigJson(accA, cand.first, null, null, profile, tunnelPort, cand.second)
                val res = runner.startRawConfig(nativeLibDir, cacheDir, cfg, tunnelPort)
                if (res.isSuccess) {
                    val (lat, tgOk) = verifyTunnelSocks(tunnelPort)
                    if (lat > 0L && tgOk) {
                        routeBook.recordSuccess(cand.first, cand.second, true, nowMs)
                        return SmartTunnelResult(true, tunnelPort, "WARP+Noise", lat, saveBook(cand.first))
                    }
                    if (lat > 0L) {
                        routeBook.recordSuccess(cand.first, cand.second, false, nowMs)
                        if (degraded == null) degraded = Triple(cand, "WARP+Noise", lat)
                    } else {
                        routeBook.recordFailure(cand.first, cand.second)
                        lastError = "WARP+Noise probe failed"
                    }
                } else {
                    routeBook.recordFailure(cand.first, cand.second)
                    lastError = res.exceptionOrNull()?.message ?: lastError
                }
                runner.stop()
            }
        }

        if (degraded != null && accA != null) {
            val (cand, modeLabel, lat) = degraded
            val tunnelPort = SocksRelayServer.reserveFreeLoopbackPort()
            val cfg = if (modeLabel == "WARP-in-WARP" && accB != null) {
                buildWarpXrayConfigJson(accA, cand.first, accB, cand.first, profile, tunnelPort, cand.second)
            } else {
                buildWarpXrayConfigJson(accA, cand.first, null, null, profile, tunnelPort, cand.second)
            }
            val res = runner.startRawConfig(nativeLibDir, cacheDir, cfg, tunnelPort)
            if (res.isSuccess) {
                return SmartTunnelResult(true, tunnelPort, modeLabel, lat, saveBook(cand.first))
            }
            runner.stop()
        }

        saveBook(null)

        if (curSettings.publicFallbackEnabled) {
            val fallbacks = fetchPublicTcpFallbackConfigs(bootstrapSocksPort, 6, socketProtector)
            for (entry in fallbacks) {
                val parsed = ProxyUriParser.parse(entry.uriOrJson).getOrNull() ?: continue
                val tunnelPort = SocksRelayServer.reserveFreeLoopbackPort()
                val res = runner.start(nativeLibDir, cacheDir, parsed, tunnelPort)
                if (res.isSuccess) {
                    val (lat, _) = verifyTunnelSocks(tunnelPort)
                    if (lat > 0L) {
                        return SmartTunnelResult(true, tunnelPort, "Fallback (${parsed.protocolLabel})", lat, curSettings)
                    }
                    lastError = "Fallback node probe failed"
                } else {
                    lastError = res.exceptionOrNull()?.message ?: lastError
                }
                runner.stop()
            }
        }

        return SmartTunnelResult(false, 0, "", 0L, curSettings, lastError)
    }

    fun parseMtprotoLine(line: String): MtprotoProxyItem? {
        if (line.isBlank() || line.startsWith("#") || !line.contains("proxy?", ignoreCase = true)) return null
        return try {
            val qIdx = line.indexOf('?')
            if (qIdx < 0) return null
            val query = line.substring(qIdx + 1)
            var server = ""
            var port = 0
            var secret = ""
            for (part in query.split('&')) {
                val eq = part.indexOf('=')
                if (eq <= 0) continue
                val k = part.substring(0, eq).lowercase()
                val v = URLDecoder.decode(part.substring(eq + 1), "UTF-8").trim()
                when (k) {
                    "server" -> server = v
                    "port" -> port = v.toIntOrNull() ?: 0
                    "secret" -> secret = v
                }
            }
            if (server.isEmpty() || port !in 1..65535 || secret.isEmpty()) return null
            MtprotoProxyItem(server, port, secret, secret.startsWith("ee", ignoreCase = true), 0L)
        } catch (_: Exception) {
            null
        }
    }

    private fun tryRegisterV0i(
        host: String,
        keys: Pair<String, String>,
        bootstrapSocksPort: Int?,
        socketProtector: ((Socket) -> Unit)?
    ): WarpCredentials? {
        val regBody = JSONObject().apply {
            put("install_id", "")
            put("tos", Instant.now().toString())
            put("key", keys.second)
            put("fcm_token", "")
            put("type", "ios")
            put("locale", "en_US")
        }.toString()

        val regResp = sendJsonWithStrategies(
            method = "POST",
            url = "https://$host/v0i1909051800/reg",
            jsonBody = regBody,
            bearerToken = null,
            userAgent = "CloudflareWarp/1.0",
            cfClientVersion = null,
            socksPort = bootstrapSocksPort,
            socketProtector = socketProtector
        ) ?: return null

        return try {
            val parsedRoot = JSONObject(regResp)
            val root = parsedRoot.optJSONObject("result") ?: parsedRoot
            val id = root.optString("id", "")
            val token = root.optString("token", "")
            if (id.isNotBlank() && token.isNotBlank()) {
                val patchResp = sendJsonWithStrategies(
                    method = "PATCH",
                    url = "https://$host/v0i1909051800/reg/$id",
                    jsonBody = "{\"warp_enabled\":true}",
                    bearerToken = token,
                    userAgent = "CloudflareWarp/1.0",
                    cfClientVersion = null,
                    socksPort = bootstrapSocksPort,
                    socketProtector = socketProtector
                )
                if (!patchResp.isNullOrBlank()) {
                    parseWarpConfig(patchResp, keys.first)?.let { return it }
                }
            }
            parseWarpConfig(regResp, keys.first)
        } catch (_: Exception) {
            null
        }
    }

    private fun parseWarpConfig(resp: String, privateKey: String): WarpCredentials? = try {
        val parsedRoot = JSONObject(resp)
        val root = parsedRoot.optJSONObject("result") ?: parsedRoot
        val cfg = root.getJSONObject("config")
        val cid = cfg.optString("client_id", "")
        val addrs = cfg.getJSONObject("interface").getJSONObject("addresses")
        val v4 = addrs.optString("v4", "172.16.0.2")
        val v6 = addrs.optString("v6", "2606:4700:110:8a88::2")
        val peers = cfg.optJSONArray("peers")
        val peerPub = if (peers != null && peers.length() > 0) {
            peers.getJSONObject(0).optString("public_key", DEFAULT_WARP_PUBKEY)
        } else DEFAULT_WARP_PUBKEY
        val reserved = if (cid.isNotEmpty()) {
            val raw = Base64.getDecoder().decode(cid)
            if (raw.size >= 3) intArrayOf(raw[0].toInt() and 0xFF, raw[1].toInt() and 0xFF, raw[2].toInt() and 0xFF)
            else intArrayOf(0, 0, 0)
        } else intArrayOf(0, 0, 0)
        WarpCredentials(privateKey, v4, v6, reserved, peerPub)
    } catch (_: Exception) {
        null
    }

    private fun buildWgOutbound(tag: String, creds: WarpCredentials, endpoint: String, dialerProxy: String): JSONObject {
        val reservedArr = JSONArray()
        creds.reserved.forEach { reservedArr.put(it) }
        return JSONObject()
            .put("tag", tag)
            .put("protocol", "wireguard")
            .put(
                "settings",
                JSONObject()
                    .put("secretKey", creds.privateKey)
                    .put("address", JSONArray().put("${creds.addressV4}/32").put("${creds.addressV6}/128"))
                    .put(
                        "peers",
                        JSONArray().put(
                            JSONObject()
                                .put("publicKey", creds.peerPublicKey.ifBlank { DEFAULT_WARP_PUBKEY })
                                .put("endpoint", endpoint)
                                .put("allowedIPs", JSONArray().put("0.0.0.0/0").put("::/0"))
                        )
                    )
                    .put("mtu", 1280)
                    .put("reserved", reservedArr)
            )
            .put("streamSettings", JSONObject().put("sockopt", JSONObject().put("dialerProxy", dialerProxy)))
    }

    private fun probeTcpRtt(host: String, port: Int, timeoutMs: Int, socketProtector: ((Socket) -> Unit)?): Long {
        return try {
            Socket().use { s ->
                socketProtector?.invoke(s)
                val t0 = System.currentTimeMillis()
                s.connect(InetSocketAddress(host, port), timeoutMs)
                (System.currentTimeMillis() - t0).coerceAtLeast(1L)
            }
        } catch (_: Exception) {
            0L
        }
    }

    private suspend fun verifyTunnelSocks(socksPort: Int): Pair<Long, Boolean> = coroutineScope {
        val mtp = async(Dispatchers.IO) { TelegramMtprotoProbe.probeAnyDcViaSocks5(socksPort, 3500) }
        val https = async(Dispatchers.IO) { probeTunnelHttps(socksPort) }
        val mtpMs = mtp.await()
        val httpsMs = https.await()
        val best = if (mtpMs > 0L) mtpMs else httpsMs
        best to (mtpMs > 0L)
    }

    private fun probeTunnelHttps(socksPort: Int): Long {
        val proxy = Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", socksPort))
        for (url in listOf("https://api.telegram.org/", "https://www.cloudflare.com/cdn-cgi/trace")) {
            try {
                val t0 = System.currentTimeMillis()
                val conn = (URL(url).openConnection(proxy) as HttpURLConnection).apply {
                    connectTimeout = 4500
                    readTimeout = 5000
                    setRequestProperty("User-Agent", "Mozilla/5.0 Beshkan/0.4.0")
                }
                val code = conn.responseCode
                conn.disconnect()
                if (code in 200..499) return (System.currentTimeMillis() - t0).coerceAtLeast(1L)
            } catch (_: Exception) {
            }
        }
        return 0L
    }

    private fun getWithOptionalProxy(
        url: String,
        socksPort: Int?,
        socketProtector: ((Socket) -> Unit)?
    ): String? {
        return httpGet(url, null, useSplit = false, socketProtector = socketProtector)
            ?: httpGet(url, null, useSplit = true, socketProtector = socketProtector)
            ?: if (socksPort != null && socksPort > 0) httpGet(url, socksPort, useSplit = false, socketProtector = null) else null
    }

    private fun httpGet(
        url: String,
        socksPort: Int?,
        useSplit: Boolean,
        socketProtector: ((Socket) -> Unit)?
    ): String? = try {
        val conn = (if (socksPort != null) {
            URL(url).openConnection(Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", socksPort)))
        } else {
            URL(url).openConnection()
        } as HttpURLConnection).apply {
            connectTimeout = 4500
            readTimeout = 5000
            setRequestProperty("User-Agent", "Beshkan/0.4.0")
            if (useSplit && this is HttpsURLConnection) {
                sslSocketFactory = SplitHelloSslSocketFactory(socketProtector)
            }
        }
        val text = conn.inputStream.bufferedReader().use { it.readText() }
        conn.disconnect()
        text
    } catch (_: Exception) {
        null
    }

    private fun sendJsonWithStrategies(
        method: String,
        url: String,
        jsonBody: String,
        bearerToken: String?,
        userAgent: String,
        cfClientVersion: String?,
        socksPort: Int?,
        socketProtector: ((Socket) -> Unit)?
    ): String? {
        return httpSendJson(method, url, jsonBody, bearerToken, userAgent, cfClientVersion, null, false, socketProtector)
            ?: httpSendJson(method, url, jsonBody, bearerToken, userAgent, cfClientVersion, null, true, socketProtector)
            ?: if (socksPort != null && socksPort > 0) {
                httpSendJson(method, url, jsonBody, bearerToken, userAgent, cfClientVersion, socksPort, false, null)
            } else null
    }

    private fun httpSendJson(
        method: String,
        url: String,
        jsonBody: String,
        bearerToken: String?,
        userAgent: String,
        cfClientVersion: String?,
        socksPort: Int?,
        useSplit: Boolean,
        socketProtector: ((Socket) -> Unit)?
    ): String? {
        return try {
            val conn = (if (socksPort != null) {
                URL(url).openConnection(Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", socksPort)))
            } else {
                URL(url).openConnection()
            } as HttpURLConnection).apply {
                requestMethod = method
                doOutput = true
                connectTimeout = 5000
                readTimeout = 6000
                setRequestProperty("Content-Type", "application/json")
                setRequestProperty("User-Agent", userAgent)
                if (!cfClientVersion.isNullOrBlank()) setRequestProperty("CF-Client-Version", cfClientVersion)
                if (!bearerToken.isNullOrBlank()) setRequestProperty("Authorization", "Bearer $bearerToken")
                if (useSplit && this is HttpsURLConnection) {
                    sslSocketFactory = SplitHelloSslSocketFactory(socketProtector)
                }
            }
            conn.outputStream.use { it.write(jsonBody.toByteArray(Charsets.UTF_8)) }
            val code = conn.responseCode
            if (code !in 200..299) {
                conn.disconnect()
                return null
            }
            val text = conn.inputStream.bufferedReader().use { it.readText() }
            conn.disconnect()
            text
        } catch (_: Exception) {
            null
        }
    }

    private fun saveWarp(c: WarpCredentials): String = JSONObject().apply {
        put("priv", c.privateKey)
        put("v4", c.addressV4)
        put("v6", c.addressV6)
        put("pub", c.peerPublicKey)
        val r = JSONArray()
        c.reserved.forEach { r.put(it) }
        put("res", r)
    }.toString()

    private fun loadWarp(json: String): WarpCredentials? {
        if (json.isBlank()) return null
        return try {
            val o = JSONObject(json)
            val priv = o.optString("priv", "")
            val v4 = o.optString("v4", "")
            if (priv.isEmpty() || v4.isEmpty()) return null
            val rArr = o.optJSONArray("res")
            val res = if (rArr != null && rArr.length() >= 3) {
                intArrayOf(rArr.optInt(0), rArr.optInt(1), rArr.optInt(2))
            } else intArrayOf(0, 0, 0)
            WarpCredentials(priv, v4, o.optString("v6", "2606:4700:110:8a88::2"), res, o.optString("pub", DEFAULT_WARP_PUBKEY))
        } catch (_: Exception) {
            null
        }
    }

    private fun normalizeB64Key(raw: String): String {
        var s = raw.trim().replace('-', '+').replace('_', '/')
        while (s.length % 4 != 0) s += "="
        return s
    }
}
