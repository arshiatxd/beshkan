package com.beshkan.app.engine

import com.beshkan.app.BuildConfig
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext
import java.net.HttpURLConnection
import java.net.InetSocketAddress
import java.net.Proxy
import java.net.URL

class GatewayVerifier(private val socksPort: Int = 1080) {
    data class VerifyResult(val success: Boolean, val latencyMs: Long, val detail: String)

    suspend fun verify(
        discordEnabled: Boolean,
        activeSocialIds: Set<String>,
        fallbackDomains: List<String>,
        maxAttempts: Int = 2,
        customDomains: List<String> = emptyList()
    ): VerifyResult {
        var lastDetail = "Network unreachable"
        for (attempt in 1..maxAttempts) {
            val result = if (discordEnabled) {
                verifyDiscord()
            } else {
                verifyFallbackTarget(activeSocialIds, fallbackDomains, customDomains)
            }
            if (result.success) return result
            lastDetail = result.detail
            if (attempt < maxAttempts) delay(280L)
        }
        return VerifyResult(false, 0L, lastDetail)
    }

    suspend fun ping(discordEnabled: Boolean, fallbackUrl: String? = null): Long = withContext(Dispatchers.IO) {
        if (discordEnabled) measureDiscordGateway() else measureHttp(fallbackUrl ?: "https://www.youtube.com/generate_204")
    }

    private suspend fun verifyDiscord(): VerifyResult = coroutineScope {
        val gw = async(Dispatchers.IO) { measureDiscordGateway() }
        val upd = async(Dispatchers.IO) { checkReachable("https://stable.dl2.discordapp.net/") }
        val latency = gw.await()
        val updOk = upd.await()
        when {
            latency > 0 && updOk -> VerifyResult(true, latency, "Discord Gateway & Updater verified (${latency}ms)")
            latency > 0 -> VerifyResult(true, latency, "Discord Gateway verified (${latency}ms)")
            else -> VerifyResult(false, 0L, "Discord Gateway unreachable")
        }
    }

    private suspend fun verifyFallbackTarget(
        activeSocialIds: Set<String>,
        fallbackDomains: List<String>,
        customDomains: List<String>
    ): VerifyResult = withContext(Dispatchers.IO) {
        val candidates = mutableListOf<String>()
        for (d in customDomains.take(3)) {
            candidates.add("https://$d/")
        }
        if (activeSocialIds.contains("youtube")) candidates.add("https://www.youtube.com/generate_204")
        if (activeSocialIds.contains("telegram")) {
            val mtpMs = TelegramMtprotoProbe.probeAnyDcViaSocks5(socksPort, 3000)
            if (mtpMs > 0L) return@withContext VerifyResult(true, mtpMs, "Telegram MTProto DC verified (${mtpMs}ms)")
            candidates.add("https://web.telegram.org/")
        }
        if (activeSocialIds.contains("instagram")) candidates.add("https://www.instagram.com/")
        if (activeSocialIds.contains("spotify")) candidates.add("https://i.scdn.co/")
        for (d in fallbackDomains.take(4)) {
            candidates.add("https://$d/")
        }
        if (candidates.isEmpty()) candidates.add("https://www.youtube.com/generate_204")

        for (url in candidates.distinct()) {
            val ms = measureHttp(url)
            if (ms > 0) return@withContext VerifyResult(true, ms, "Verified via $url (${ms}ms)")
        }
        VerifyResult(false, 0L, "Selected service unreachable (probed ${candidates.distinct().take(3).joinToString()})")
    }

    private fun measureDiscordGateway(): Long {
        return try {
            val proxy = Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", socksPort))
            val start = System.currentTimeMillis()
            val conn = URL(GATEWAY_URL).openConnection(proxy) as HttpURLConnection
            conn.connectTimeout = 4200
            conn.readTimeout = 5000
            conn.setRequestProperty("User-Agent", USER_AGENT)
            val code = conn.responseCode
            if (code !in 200..299) {
                conn.disconnect()
                return 0L
            }
            val body = conn.inputStream.bufferedReader().use { it.readText() }
            conn.disconnect()
            val elapsed = (System.currentTimeMillis() - start).coerceAtLeast(1L)
            if (body.contains("gateway.discord.gg") || body.contains("\"url\"")) elapsed else 0L
        } catch (_: Exception) {
            0L
        }
    }

    private fun measureHttp(url: String): Long {
        return try {
            val proxy = Proxy(Proxy.Type.SOCKS, InetSocketAddress("127.0.0.1", socksPort))
            val start = System.currentTimeMillis()
            val conn = URL(url).openConnection(proxy) as HttpURLConnection
            conn.connectTimeout = 4000
            conn.readTimeout = 4500
            conn.instanceFollowRedirects = false
            conn.requestMethod = "HEAD"
            conn.setRequestProperty("User-Agent", USER_AGENT)
            val code = conn.responseCode
            conn.disconnect()
            if (code in 200..499 && code != 451) (System.currentTimeMillis() - start).coerceAtLeast(1L) else 0L
        } catch (_: Exception) {
            0L
        }
    }

    private fun checkReachable(url: String): Boolean = measureHttp(url) > 0L

    companion object {
        private const val GATEWAY_URL = "https://discord.com/api/v9/gateway"
        private val USER_AGENT = "Mozilla/5.0 (Linux; Android 14) Beshkan/${BuildConfig.VERSION_NAME}"
    }
}
