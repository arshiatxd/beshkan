package com.beshkan.app.engine

import android.os.Build
import java.util.concurrent.CopyOnWriteArrayList

class DiagnosticTracker {
    private val steps = CopyOnWriteArrayList<String>()

    @Volatile private var version = ""
    @Volatile private var networkLabel = ""
    @Volatile private var modeLabel = ""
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

    fun beginSession(appVersion: String, network: String, routingMode: String) {
        steps.clear()
        version = appVersion
        networkLabel = network
        modeLabel = routingMode
        dohSummary = "pending"
        tunnelErr = ""
    }

    fun recordStep(strategy: String, started: Boolean, elapsedMs: Long, ok: Boolean, detail: String) {
        val mark = if (ok) "OK" else if (started) "FAIL" else "EXIT"
        steps.add("[$mark] $strategy (${elapsedMs}ms): $detail")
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

    fun buildReport(): String = buildString {
        appendLine("Beshkan Android Diagnostics")
        appendLine("Version: v$version")
        appendLine("Android: ${Build.VERSION.RELEASE} (SDK ${Build.VERSION.SDK_INT})")
        appendLine("Network: $networkLabel | Mode: $modeLabel")
        appendLine("DNS: $dohSummary (resolved=$dohCount, fallback=$edgeCount, antiSanction=$antiSanctionReady)")
        appendLine("TCP: total=$totalConns proxied=$proxiedConns direct=$directConns")
        appendLine("UDP Voice: desync=$voicePackets stun=$voiceStun dtls=$voiceDtls dns=$voiceDns")
        appendLine("TUN: tx=$txPackets rx=$rxPackets err=${tunnelErr.ifBlank { "none" }}")
        if (steps.isNotEmpty()) {
            appendLine("Attempts:")
            for (s in steps) appendLine("  $s")
        }
    }.trimEnd()
}
