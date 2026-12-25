package com.beshkan.app.engine

import android.content.Context
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext
import java.io.File
import java.net.InetSocketAddress
import java.net.Socket
import java.util.concurrent.TimeUnit

class XrayRunner {
    @Volatile private var process: Process? = null
    @Volatile private var configFile: File? = null
    @Volatile var lastError: String = ""
        private set

    fun isRunning(): Boolean = process?.isAlive == true

    suspend fun start(
        nativeLibDir: String,
        cacheDir: File,
        parsed: ParsedCustomProxy,
        localPort: Int
    ): Result<Unit> {
        val cfg = try {
            ProxyUriParser.buildXrayConfig(parsed, localPort)
        } catch (e: Exception) {
            val msg = e.message ?: "Invalid Xray configuration."
            lastError = msg
            return Result.failure(IllegalArgumentException(msg, e))
        }
        return startRawConfig(nativeLibDir, cacheDir, cfg, localPort)
    }

    suspend fun startRawConfig(
        nativeLibDir: String,
        cacheDir: File,
        cfg: String,
        localPort: Int
    ): Result<Unit> = withContext(Dispatchers.IO) {
        stop()
        lastError = ""

        val bin = File(nativeLibDir, "libxray.so")
        if (!bin.exists()) {
            val msg = "Xray native binary (libxray.so) is missing."
            lastError = msg
            return@withContext Result.failure(IllegalStateException(msg))
        }

        val tempCfg = File(cacheDir, "xray_$localPort.json")
        try {
            tempCfg.writeText(cfg, Charsets.UTF_8)
            configFile = tempCfg

            val proc = ProcessBuilder(bin.absolutePath, "run", "-c", tempCfg.absolutePath)
                .directory(cacheDir)
                .redirectErrorStream(true)
                .start()
            process = proc

            val readerThread = Thread({
                try {
                    proc.inputStream.bufferedReader().useLines { lines ->
                        for (line in lines) {
                            val trimmed = line.trim()
                            if (trimmed.isEmpty()) continue
                            if (trimmed.contains("error", ignoreCase = true) ||
                                trimmed.contains("failed", ignoreCase = true) ||
                                trimmed.contains("panic", ignoreCase = true)
                            ) {
                                lastError = formatConciseError(trimmed)
                            }
                        }
                    }
                } catch (_: Exception) {
                }
            }, "Beshkan-XrayLog").apply {
                isDaemon = true
                start()
            }

            val deadline = System.currentTimeMillis() + 3500L
            while (System.currentTimeMillis() < deadline) {
                if (!proc.isAlive) {
                    readerThread.join(250L)
                    val exitCode = runCatching { proc.exitValue() }.getOrDefault(-1)
                    val msg = lastError.ifBlank { "Xray exited with code $exitCode" }
                    stop()
                    return@withContext Result.failure(IllegalStateException(msg))
                }
                val ready = try {
                    Socket().use { s ->
                        s.connect(InetSocketAddress("127.0.0.1", localPort), 150)
                        true
                    }
                } catch (_: Exception) {
                    false
                }
                if (ready) {
                    return@withContext Result.success(Unit)
                }
                delay(50L)
            }

            if (!proc.isAlive) {
                readerThread.join(250L)
                val exitCode = runCatching { proc.exitValue() }.getOrDefault(-1)
                val msg = lastError.ifBlank { "Xray failed to start (code $exitCode)." }
                stop()
                return@withContext Result.failure(IllegalStateException(msg))
            }
            Result.success(Unit)
        } catch (e: Exception) {
            val msg = formatConciseError(e.message ?: "Failed to launch Xray core.")
            lastError = msg
            stop()
            Result.failure(IllegalStateException(msg, e))
        }
    }

    fun stop() {
        val proc = process
        process = null
        if (proc != null) {
            try { proc.destroy() } catch (_: Exception) {}
            try {
                if (!proc.waitFor(400L, TimeUnit.MILLISECONDS)) {
                    proc.destroyForcibly()
                }
            } catch (_: Exception) {
            }
        }
        val cfg = configFile
        configFile = null
        try {
            if (cfg != null && cfg.exists()) cfg.delete()
        } catch (_: Exception) {
        }
    }

    companion object {
        fun formatConciseError(rawLine: String): String {
            var cleaned = rawLine.trim()
            if (cleaned.contains(" > ")) {
                cleaned = cleaned.substringAfterLast(" > ").trim()
            }
            cleaned = cleaned
                .removePrefix("infra/conf:")
                .removePrefix("main:")
                .removePrefix("Failed to start:")
                .trim()
            return if (cleaned.length > 200) cleaned.take(200).trimEnd() + "\u2026" else cleaned
        }

        suspend fun testCustomProxy(context: Context, uri: String): Pair<Boolean, String> {
            val parsed = ProxyUriParser.parse(uri).getOrElse {
                return false to (it.message ?: "Invalid proxy URI")
            }

            val xrayRunner = XrayRunner()
            val relayPort = SocksRelayServer.reserveFreeLoopbackPort()
            val relay = SocksRelayServer(
                dnsService = CleanDnsService(),
                listenPort = relayPort,
                activeDomainsProvider = { emptySet() },
                telegramActiveProvider = { false },
                routeUnknownNonIrProvider = { false },
                quicDecoy = ByteArray(0),
                stunDecoy = ByteArray(0),
                dtlsDecoy = ByteArray(0)
            )
            return try {
                when (parsed.kind) {
                    ProxyTransportKind.XRAY -> {
                        val xrayPort = SocksRelayServer.reserveFreeLoopbackPort()
                        val startRes = xrayRunner.start(
                            context.applicationInfo.nativeLibraryDir,
                            context.cacheDir,
                            parsed,
                            xrayPort
                        )
                        if (startRes.isFailure) {
                            return false to (startRes.exceptionOrNull()?.message ?: "Xray failed to start")
                        }
                        relay.setUpstream(
                            SocksRelayServer.UpstreamConfig(
                                mode = SocksRelayServer.UpstreamMode.SOCKS5,
                                host = "127.0.0.1",
                                port = xrayPort
                            )
                        )
                    }
                    ProxyTransportKind.SOCKS5 -> {
                        relay.setUpstream(
                            SocksRelayServer.UpstreamConfig(
                                mode = SocksRelayServer.UpstreamMode.SOCKS5,
                                host = parsed.host,
                                port = parsed.port,
                                username = parsed.username,
                                password = parsed.password
                            )
                        )
                    }
                    ProxyTransportKind.HTTP -> {
                        relay.setUpstream(
                            SocksRelayServer.UpstreamConfig(
                                mode = SocksRelayServer.UpstreamMode.HTTP,
                                host = parsed.host,
                                port = parsed.port,
                                username = parsed.username,
                                password = parsed.password
                            )
                        )
                    }
                }
                relay.start()
                val verifier = GatewayVerifier(relayPort)
                val result = verifier.verify(
                    discordEnabled = true,
                    activeSocialIds = emptySet(),
                    fallbackDomains = emptyList(),
                    maxAttempts = 1
                )
                if (result.success) {
                    true to "${result.latencyMs} ms"
                } else {
                    false to result.detail
                }
            } catch (e: Exception) {
                false to (e.message ?: "Test failed")
            } finally {
                relay.stop()
                xrayRunner.stop()
            }
        }
    }
}
