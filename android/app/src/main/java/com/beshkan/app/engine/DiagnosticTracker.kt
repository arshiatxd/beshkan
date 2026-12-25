package com.beshkan.app.engine

import android.os.Build
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.concurrent.CopyOnWriteArrayList

class DiagnosticTracker {
    private val steps = CopyOnWriteArrayList<String>()
    private val events = CopyOnWriteArrayList<String>()

    @Volatile private var version = ""
    @Volatile private var networkLabel = ""
    @Volatile private var modeLabel = ""
    @Volatile private var ispLabel = "Auto"
    @Volatile private var targetsLabel = "none"
    @Volatile private var activeStrategyLabel = "none"
    @Volatile private var smartTunnelLabel = "idle"
    @Volatile private var statusLabel = "Disconnected"
    @Volatile private var dohSummary = "pending"
    @Volatile private var totalConns = 0L
    @Volatile private var proxiedConns = 0L
    @Volatile private var directConns = 0L
    @Volatile private var dohCount = 0L
    @Volatile private var edgeCount = 0L
    @Volatile private var voicePackets = 0L
    @Volatile private var voiceStun = 0L
    @Volatile private var voiceDtls = 0L
    @Volatile private var voiceDns = 0L
    @Volatile private var txPackets = 0L
    @Volatile private var rxPackets = 0L
    @Volatile private var tunnelErr = ""
    @Volatile private var antiSanctionReady = false
    @Volatile private var storedConfigsCount = 0

    fun beginSession(
        appVersion: String,
        network: String,
        routingMode: String,
        targets: String = "default",
        configsCount: Int = 0
    ) {
        steps.clear()
        version = appVersion
        networkLabel = network
        modeLabel = routingMode
        targetsLabel = targets
        storedConfigsCount = configsCount
        ispLabel = "Auto"
        activeStrategyLabel = "none"
        smartTunnelLabel = "idle"
        statusLabel = "Connecting"
        dohSummary = "pending"
        tunnelErr = ""
        log("SESSION", "Start net=$network | mode=$routingMode | targets=$targets")
    }

    fun setIsp(summary: String) {
        ispLabel = summary
        log("ISP", summary)
    }

    fun setSmartTunnel(summary: String) {
        smartTunnelLabel = summary
        log("TUNNEL", summary)
    }

    fun setStatus(status: String, activeStrategy: String? = null) {
        statusLabel = status
        if (!activeStrategy.isNullOrBlank()) {
            activeStrategyLabel = activeStrategy
        }
        log("STATE", if (activeStrategy.isNullOrBlank()) status else "$status ($activeStrategy)")
    }

    fun log(category: String, message: String) {
        val line = "[${nowTime()}] [$category] ${scrubSecrets(message)}"
        events.add(line)
        while (events.size > MAX_EVENTS) {
            events.removeAt(0)
        }
    }

    fun recordStep(strategy: String, started: Boolean, elapsedMs: Long, ok: Boolean, detail: String, engineKind: String = "ByeDPI") {
        val mark = if (ok) "OK" else if (started) "FAIL" else "EXIT"
        val clean = scrubSecrets(detail)
        val line = "[${nowTime()}] [$mark] $strategy [$engineKind] (${elapsedMs}ms): $clean"
        steps.add(line)
        while (steps.size > MAX_STEPS) {
            steps.removeAt(0)
        }
        log("TRY", "$mark $strategy [$engineKind] ${elapsedMs}ms -> $clean")
    }

    fun setStats(
        doh: String,
        antiSanction: Boolean,
        connections: Long,
        proxied: Long,
        direct: Long,
        dohOk: Long,
        edgeFallback: Long,
        voice: UdpVoiceRelay.VoiceStats,
        tx: Long,
        rx: Long,
        tunErr: String
    ) {
        dohSummary = doh
        antiSanctionReady = antiSanction
        totalConns = connections
        proxiedConns = proxied
        directConns = direct
        dohCount = dohOk
        edgeCount = edgeFallback
        voicePackets = voice.packets
        voiceStun = voice.stun
        voiceDtls = voice.dtls
        voiceDns = voice.dnsAnswered
        txPackets = tx
        rxPackets = rx
        tunnelErr = tunErr
    }

    fun buildReport(): String = scrubSecrets(buildString {
        appendLine("=== Beshkan Android Diagnostics v$version ===")
        appendLine("Device: ${Build.MANUFACTURER} ${Build.MODEL} | Android ${Build.VERSION.RELEASE} (SDK ${Build.VERSION.SDK_INT})")
        appendLine("Status: $statusLabel | Network: $networkLabel | ISP: $ispLabel")
        appendLine("Routing: $modeLabel | Configs: $storedConfigsCount")
        appendLine("Active Strategy: $activeStrategyLabel")
        appendLine("Smart Tunnel: $smartTunnelLabel")
        appendLine("Targets: $targetsLabel")
        appendLine("DNS: $dohSummary (resolved=$dohCount, fallback=$edgeCount, antiSanction=$antiSanctionReady)")
        appendLine("TCP Relay: total=$totalConns proxied=$proxiedConns direct=$directConns")
        appendLine("UDP Voice: desync=$voicePackets stun=$voiceStun dtls=$voiceDtls dns=$voiceDns")
        appendLine("TUN: tx=$txPackets rx=$rxPackets err=${tunnelErr.ifBlank { "none" }}")
        if (steps.isNotEmpty()) {
            appendLine()
            appendLine("--- Strategy / Config Attempts ---")
            for (s in steps) appendLine(s)
        }
        if (events.isNotEmpty()) {
            appendLine()
            appendLine("--- Recent Events ---")
            val tail = events.takeLast(60)
            for (e in tail) appendLine(e)
        }
    }.trimEnd())

    private fun nowTime(): String =
        SimpleDateFormat("HH:mm:ss", Locale.US).format(Date())

    companion object {
        private const val MAX_EVENTS = 200
        private const val MAX_STEPS = 64
        private val URI_AUTH_REGEX = Regex("(?i)([a-z0-9+.-]+://)([^/\\s@]+)@")
        private val SECRET_PARAM_REGEX = Regex("(?i)((?:password|secret|privateKey|private_key|pbk|sid|token|auth|uuid)=)([^&\\s\"']+)")
        private val JSON_SECRET_REGEX = Regex("(?i)(\"(?:password|secret|privateKey|private_key|id|uuid|token)\"\\s*:\\s*\")([^\"]+)(\")")

        fun scrubSecrets(input: String): String {
            if (input.isEmpty()) return ""
            var s = URI_AUTH_REGEX.replace(input, "$1***@")
            s = SECRET_PARAM_REGEX.replace(s, "$1***")
            s = JSON_SECRET_REGEX.replace(s, "$1***$3")
            return s
        }
    }
}