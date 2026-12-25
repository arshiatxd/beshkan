package com.beshkan.app.engine

import com.beshkan.app.model.ProxyConfigEntry
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Deferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.awaitAll
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withPermit
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.net.InetSocketAddress
import java.net.Socket
import java.util.Locale
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicInteger

object ProxyPingEngine {
    const val DEFAULT_TIMEOUT_MS = 1800
    const val DEFAULT_MAX_CONCURRENCY = 40

    fun extractHostPort(uriOrJson: String?): Pair<String, Int>? {
        if (uriOrJson.isNullOrBlank()) return null
        val parsed = ProxyUriParser.parse(uriOrJson).getOrNull() ?: return null
        if (parsed.host.isNotBlank() && parsed.port in 1..65535) {
            return parsed.host.trim() to parsed.port
        }
        val rawJson = parsed.rawXrayConfigJson ?: parsed.xrayOutboundJson
        if (!rawJson.isNullOrBlank()) {
            return extractFromXrayJson(rawJson)
        }
        return null
    }

    private fun extractFromXrayJson(json: String): Pair<String, Int>? {
        return try {
            val root = JSONObject(json)
            var outbound: JSONObject? = null
            if (root.has("outbounds")) {
                val arr = root.optJSONArray("outbounds")
                if (arr != null) {
                    for (i in 0 until arr.length()) {
                        val ob = arr.optJSONObject(i) ?: continue
                        val proto = ob.optString("protocol").lowercase(Locale.US)
                        if (proto.isNotEmpty() && proto !in setOf("freedom", "blackhole", "dns", "loopback")) {
                            outbound = ob
                            break
                        }
                    }
                }
            } else if (root.has("protocol")) {
                outbound = root
            }
            val settings = outbound?.optJSONObject("settings") ?: return null
            val target = settings.optJSONArray("vnext")?.optJSONObject(0)
                ?: settings.optJSONArray("servers")?.optJSONObject(0)
                ?: settings
            val host = target.optString("address").trim()
            val port = target.optInt("port", 0)
            if (host.isNotEmpty() && port in 1..65535) host to port else null
        } catch (_: Exception) {
            null
        }
    }

    suspend fun pingAll(
        configs: List<ProxyConfigEntry>,
        timeoutMs: Int = DEFAULT_TIMEOUT_MS,
        maxConcurrency: Int = DEFAULT_MAX_CONCURRENCY,
        socketProtector: ((Socket) -> Unit)? = null,
        onProgress: ((done: Int, total: Int) -> Unit)? = null
    ): List<ProxyConfigEntry> = withContext(Dispatchers.IO) {
        val total = configs.size
        if (total == 0) return@withContext emptyList()

        val gate = Semaphore(maxConcurrency.coerceAtLeast(1))
        val probeMap = ConcurrentHashMap<String, Deferred<Long>>()
        val doneCount = AtomicInteger(0)

        coroutineScope {
            configs.map { entry ->
                async {
                    val ping = try {
                        val hp = extractHostPort(entry.uriOrJson)
                        if (hp != null) {
                            val key = "${hp.first.lowercase(Locale.US)}:${hp.second}"
                            val deferred = probeMap.computeIfAbsent(key) {
                                async {
                                    gate.withPermit {
                                        probeTcp(hp.first, hp.second, timeoutMs, socketProtector)
                                    }
                                }
                            }
                            deferred.await()
                        } else {
                            -1L
                        }
                    } catch (ce: CancellationException) {
                        throw ce
                    } catch (_: Exception) {
                        -1L
                    }

                    val cur = doneCount.incrementAndGet()
                    if (cur == total || cur % 10 == 0 || total <= 60) {
                        onProgress?.invoke(cur, total)
                    }
                    entry.copy(pingMs = ping)
                }
            }.awaitAll()
        }
    }

    suspend fun pingAllAndSort(
        configs: List<ProxyConfigEntry>,
        socketProtector: ((Socket) -> Unit)? = null,
        timeoutMs: Int = DEFAULT_TIMEOUT_MS,
        onProgress: ((done: Int, total: Int) -> Unit)? = null
    ): List<ProxyConfigEntry> =
        sortByPing(pingAll(configs, timeoutMs, DEFAULT_MAX_CONCURRENCY, socketProtector, onProgress))

    fun sortByPing(configs: List<ProxyConfigEntry>): List<ProxyConfigEntry> =
        configs.sortedWith(
            compareBy<ProxyConfigEntry> {
                val p = it.pingMs
                when {
                    p != null && p > 0L -> 0
                    p == null || p == 0L -> 1
                    else -> 2
                }
            }
                .thenBy { val p = it.pingMs; if (p != null && p > 0L) p else Long.MAX_VALUE }
                .thenBy { it.name.lowercase(Locale.US) }
        )

    private fun probeTcp(
        host: String,
        port: Int,
        timeoutMs: Int,
        socketProtector: ((Socket) -> Unit)?
    ): Long {
        return try {
            Socket().use { s ->
                s.tcpNoDelay = true
                socketProtector?.invoke(s)
                val t0 = System.currentTimeMillis()
                s.connect(InetSocketAddress(host, port), timeoutMs.coerceAtLeast(300))
                (System.currentTimeMillis() - t0).coerceAtLeast(1L)
            }
        } catch (_: Exception) {
            -1L
        }
    }
}