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
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.HttpURLConnection
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Proxy
import java.net.Socket
import java.net.URL
import java.net.URLDecoder
import java.net.URLEncoder
import java.time.Instant
import java.util.Base64
import java.util.Random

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

    private val mtprotoFeedUrls = listOf(
        "https://raw.githubusercontent.com/tgmtproxy/telegram-mtproto-proxy-list/main/proxies.txt",
        "https://raw.githubusercontent.com/SoliSpirit/mtproto/master/all_proxies.txt",
        "https://raw.githubusercontent.com/Grim1313/mtproto-for-telegram/master/all_proxies.txt"
    )

    private val publicFallbackFeedUrls = listOf(
        "https://raw.githubusercontent.com/barry-far/V2ray-Config/main/Sub1.txt",
        "https://raw.githubusercontent.com/barry-far/V2ray-Config/main/Sub2.txt",
        "https://raw.githubusercontent.com/mahdibland/ShadowsocksAggregator/master/sub/sub_merge.txt"
    )

    private val preferredTcpPorts = setOf(443, 8443, 2053, 2083, 2096, 80, 8080)

    suspend fun generateX25519(nativeLibDir: String, cacheDir: File): Pair<String, String>? =
        withContext(Dispatchers.IO) {
            val bin = File(nativeLibDir, "libxray.so")
            if (!bin.exists()) return@withContext null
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
                if (priv.isNotEmpty() && pub.isNotEmpty()) priv to pub else null
            } catch (_: Exception) {
                null
            }
        }

    suspend fun registerWarpAccount(
        nativeLibDir: String,
        cacheDir: File,
        bootstrapSocksPort: Int?
    ): WarpCredentials? {
        val keys = generateX25519(nativeLibDir, cacheDir) ?: return null
        val body = JSONObject().apply {
            put("key", keys.second)
            put("install_id", "")
            put("fcm_token", "")
            put("tos", Instant.now().toString())
            put("model", "Android")
            put("type", "Android")
            put("locale", "en_US")
        }.toString()

        val resp = postWithOptionalProxy("https://api.cloudflareclient.com/v0a2158/reg", body, bootstrapSocksPort)
            ?: return null
        return try {
            val cfg = JSONObject(resp).getJSONObject("config")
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
            WarpCredentials(keys.first, v4, v6, reserved, peerPub)
        } catch (_: Exception) {
            null
        }
    }

    suspend fun scanCleanWarpEndpoints(
        profile: IspProfile,
        maxResults: Int = 4,
        datagramProtector: ((DatagramSocket) -> Unit)? = null,
        socketProtector: ((Socket) -> Unit)? = null
    ): List<Pair<String, Long>> = withContext(Dispatchers.IO) {
        val rng = Random()
        val hosts = intArrayOf(1, 2, 3, 5, 7, 10, 15, 24, 38, 65, 101, 137, 192, 200)
        val candidates = linkedSetOf<String>()
        for (prefix in profile.preferredWarpPrefixes) {
            for (i in 0 until 3) {
                val h = hosts[rng.nextInt(hosts.size)]
                val p = profile.preferredWarpPorts[i % profile.preferredWarpPorts.size]
                candidates.add("$prefix.$h:$p")
            }
        }
        listOf(
            "162.159.192.1:2408",
            "162.159.193.10:1701",
            "162.159.195.1:4500",
            "188.114.96.1:894",
            "188.114.97.2:500",
            "188.114.98.1:908"
        ).forEach { candidates.add(it) }

        val gate = Semaphore(10)
        val results = coroutineScope {
            candidates.take(30).map { ep ->
                async {
                    gate.withPermit {
                        val c = ep.lastIndexOf(':')
                        val ip = ep.substring(0, c)
                        val port = ep.substring(c + 1).toInt()
                        val rtt = probeCloudflareRtt(ip, port, datagramProtector, socketProtector)
                        if (rtt > 0L) ep to rtt else null
                    }
                }
            }.awaitAll().filterNotNull()
        }
        results.sortedBy { it.second }.take(maxResults.coerceAtLeast(1))
    }

    fun buildWarpXrayConfigJson(
        outer: WarpCredentials,
        outerEndpoint: String,
        inner: WarpCredentials?,
        innerEndpoint: String?,
        profile: IspProfile,
        localSocksPort: Int
    ): String {
        val inbound = JSONObject()
            .put("tag", "socks-in")
            .put("listen", "127.0.0.1")
            .put("port", localSocksPort)
            .put("protocol", "socks")
            .put("settings", JSONObject().put("auth", "noauth").put("udp", true))

        val noisesArr = JSONArray()
        for (nr in profile.warpNoises) {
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
            val body = getWithOptionalProxy(url, bootstrapSocksPort) ?: continue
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
            val body = getWithOptionalProxy(url, bootstrapSocksPort) ?: continue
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
        var accA = loadWarp(curSettings.warpAccountAJson)
        var accB = loadWarp(curSettings.warpAccountBJson)

        if (accA == null) {
            accA = registerWarpAccount(nativeLibDir, cacheDir, bootstrapSocksPort)
            if (accA != null) curSettings = curSettings.copy(warpAccountAJson = saveWarp(accA))
        }
        if (accA != null && profile.preferWarpInWarp && accB == null) {
            accB = registerWarpAccount(nativeLibDir, cacheDir, bootstrapSocksPort)
            if (accB != null) curSettings = curSettings.copy(warpAccountBJson = saveWarp(accB))
        }

        val endpoints = mutableListOf<String>()
        curSettings.warpEndpointsByIsp[profile.id]?.takeIf { it.isNotBlank() }?.let { endpoints.add(it) }
        if (accA != null) {
            val scanned = scanCleanWarpEndpoints(profile, 4, datagramProtector, socketProtector)
            for ((ep, _) in scanned) {
                if (endpoints.none { it.equals(ep, ignoreCase = true) }) endpoints.add(ep)
            }
            if (endpoints.isEmpty()) {
                endpoints.add("162.159.192.1:${profile.preferredWarpPorts[0]}")
                endpoints.add("188.114.96.1:${profile.preferredWarpPorts[0]}")
            }
        }

        if (accA != null && profile.preferWarpInWarp && accB != null && endpoints.isNotEmpty()) {
            val tunnelPort = SocksRelayServer.reserveFreeLoopbackPort()
            val outerEp = endpoints[0]
            val innerEp = endpoints.getOrElse(1) { outerEp }
            val cfg = buildWarpXrayConfigJson(accA, outerEp, accB, innerEp, profile, tunnelPort)
            val res = runner.startRawConfig(nativeLibDir, cacheDir, cfg, tunnelPort)
            if (res.isSuccess) {
                val lat = verifyTunnelSocks(tunnelPort)
                if (lat > 0L) {
                    val map = curSettings.warpEndpointsByIsp.toMutableMap()
                    map[profile.id] = outerEp
                    return SmartTunnelResult(true, tunnelPort, "WARP-in-WARP", lat, curSettings.copy(warpEndpointsByIsp = map))
                }
                lastError = "WARP-in-WARP probe failed"
            } else {
                lastError = res.exceptionOrNull()?.message ?: lastError
            }
            runner.stop()
        }

        if (accA != null) {
            for (ep in endpoints.take(3)) {
                val tunnelPort = SocksRelayServer.reserveFreeLoopbackPort()
                val cfg = buildWarpXrayConfigJson(accA, ep, null, null, profile, tunnelPort)
                val res = runner.startRawConfig(nativeLibDir, cacheDir, cfg, tunnelPort)
                if (res.isSuccess) {
                    val lat = verifyTunnelSocks(tunnelPort)
                    if (lat > 0L) {
                        val map = curSettings.warpEndpointsByIsp.toMutableMap()
                        map[profile.id] = ep
                        return SmartTunnelResult(true, tunnelPort, "WARP+Noise", lat, curSettings.copy(warpEndpointsByIsp = map))
                    }
                    lastError = "WARP+Noise probe failed"
                } else {
                    lastError = res.exceptionOrNull()?.message ?: lastError
                }
                runner.stop()
            }
        }

        if (curSettings.publicFallbackEnabled) {
            val fallbacks = fetchPublicTcpFallbackConfigs(bootstrapSocksPort, 6, socketProtector)
            for (entry in fallbacks) {
                val parsed = ProxyUriParser.parse(entry.uriOrJson).getOrNull() ?: continue
                val tunnelPort = SocksRelayServer.reserveFreeLoopbackPort()
                val res = runner.start(nativeLibDir, cacheDir, parsed, tunnelPort)
                if (res.isSuccess) {
                    val lat = verifyTunnelSocks(tunnelPort)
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

    private fun probeCloudflareRtt(
        ip: String,
        port: Int,
        datagramProtector: ((DatagramSocket) -> Unit)?,
        socketProtector: ((Socket) -> Unit)?
    ): Long {
        try {
            DatagramSocket().use { udp ->
                datagramProtector?.invoke(udp)
                udp.soTimeout = 700
                val payload = ByteArray(148)
                payload[0] = 0x01
                Random().nextBytes(payload)
                payload[0] = 0x01
                val addr = InetAddress.getByName(ip)
                val t0 = System.currentTimeMillis()
                udp.send(DatagramPacket(payload, payload.size, addr, port))
                val resp = ByteArray(128)
                udp.receive(DatagramPacket(resp, resp.size))
                return (System.currentTimeMillis() - t0).coerceAtLeast(1L)
            }
        } catch (_: Exception) {
        }
        return probeTcpRtt(ip, 443, 750, socketProtector)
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

    private suspend fun verifyTunnelSocks(socksPort: Int): Long = withContext(Dispatchers.IO) {
        val proxy = Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", socksPort))
        for (url in listOf("https://api.telegram.org/", "https://www.cloudflare.com/cdn-cgi/trace")) {
            try {
                val t0 = System.currentTimeMillis()
                val conn = (URL(url).openConnection(proxy) as HttpURLConnection).apply {
                    connectTimeout = 4500
                    readTimeout = 5000
                    setRequestProperty("User-Agent", "Mozilla/5.0 Beshkan/0.3.0")
                }
                val code = conn.responseCode
                conn.disconnect()
                if (code in 200..499) return@withContext (System.currentTimeMillis() - t0).coerceAtLeast(1L)
            } catch (_: Exception) {
            }
        }
        0L
    }

    private fun getWithOptionalProxy(url: String, socksPort: Int?): String? {
        return httpGet(url, null) ?: if (socksPort != null && socksPort > 0) httpGet(url, socksPort) else null
    }

    private fun httpGet(url: String, socksPort: Int?): String? = try {
        val conn = (if (socksPort != null) {
            URL(url).openConnection(Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", socksPort)))
        } else {
            URL(url).openConnection()
        } as HttpURLConnection).apply {
            connectTimeout = 4500
            readTimeout = 5000
            setRequestProperty("User-Agent", "Beshkan/0.3.0")
        }
        val text = conn.inputStream.bufferedReader().use { it.readText() }
        conn.disconnect()
        text
    } catch (_: Exception) {
        null
    }

    private fun postWithOptionalProxy(url: String, jsonBody: String, socksPort: Int?): String? {
        return httpPost(url, jsonBody, null) ?: if (socksPort != null && socksPort > 0) httpPost(url, jsonBody, socksPort) else null
    }

    private fun httpPost(url: String, jsonBody: String, socksPort: Int?): String? {
        return try {
            val conn = (if (socksPort != null) {
                URL(url).openConnection(Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", socksPort)))
            } else {
                URL(url).openConnection()
            } as HttpURLConnection).apply {
                requestMethod = "POST"
                doOutput = true
                connectTimeout = 5000
                readTimeout = 5500
                setRequestProperty("Content-Type", "application/json")
                setRequestProperty("User-Agent", "okhttp/3.12.1")
                setRequestProperty("CF-Client-Version", "a-6.11-2223")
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
