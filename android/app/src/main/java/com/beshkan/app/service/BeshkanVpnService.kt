package com.beshkan.app.service

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.ComponentName
import android.content.Intent
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.media.MediaPlayer
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.net.VpnService
import android.os.Build
import android.os.ParcelFileDescriptor
import android.service.quicksettings.TileService
import com.beshkan.app.BuildConfig
import com.beshkan.app.MainActivity
import com.beshkan.app.R
import com.beshkan.app.core.ByeDpiNative
import com.beshkan.app.core.TProxyNative
import com.beshkan.app.data.BeshkanStore
import com.beshkan.app.engine.BypassCatalog
import com.beshkan.app.engine.CleanDnsService
import com.beshkan.app.engine.DeviceAppScanner
import com.beshkan.app.engine.DiagnosticTracker
import com.beshkan.app.engine.GatewayVerifier
import com.beshkan.app.engine.IspProfileCatalog
import com.beshkan.app.engine.ProxyTransportKind
import com.beshkan.app.engine.ProxyUriParser
import com.beshkan.app.engine.SmartTunnelManager
import com.beshkan.app.engine.SocksRelayServer
import com.beshkan.app.engine.TelegramMtprotoProbe
import com.beshkan.app.engine.TunnelStallDetector
import com.beshkan.app.engine.WarpRouteBook
import com.beshkan.app.engine.XrayRunner
import com.beshkan.app.model.ConnectionPhase
import com.beshkan.app.model.NetworkProfileMode
import com.beshkan.app.model.TunnelUiState
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.net.InetSocketAddress
import java.net.Socket
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger

class BeshkanVpnService : VpnService() {
    private val serviceScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val dnsService = CleanDnsService(
        socketProtector = { protect(it) },
        datagramProtector = { protect(it) }
    )
    private val verifier = GatewayVerifier(LOCAL_SOCKS_PORT)
    private val diagnostics = DiagnosticTracker()
    private val xrayRunner = XrayRunner()
    private val smartTunnelXray = XrayRunner()
    private val smartTunnelStall = TunnelStallDetector()
    private val rotatingSmartTunnel = AtomicBoolean(false)
    @Volatile private var activeIspProfile = IspProfileCatalog.profiles.first()
    private lateinit var store: BeshkanStore
    private lateinit var scanner: DeviceAppScanner

    private var socksRelay: SocksRelayServer? = null
    private var tunFd: ParcelFileDescriptor? = null
    private var proxyThread: Thread? = null
    private var tunnelThread: Thread? = null
    private var connectJob: Job? = null
    private var pingJob: Job? = null

    @Volatile private var activeDomains: Set<String> = emptySet()
    @Volatile private var customDomains: Set<String> = emptySet()
    @Volatile private var discordActive: Boolean = true
    @Volatile private var telegramActive: Boolean = false
    @Volatile private var routeUnknownNonIr: Boolean = false

    override fun onCreate() {
        super.onCreate()
        store = BeshkanStore(this)
        scanner = DeviceAppScanner(this)
        ensureNotificationChannel()
        lastDiagnosticsProvider = { diagnostics.buildReport() }
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_CONNECT -> {
                startForegroundWithNotification("Connecting...", "Initializing Beshkan engine", includeDisconnect = true)
                beginConnect()
            }
            ACTION_DISCONNECT -> disconnect("Traffic is direct")
            ACTION_CANCEL -> {
                connectJob?.cancel()
                disconnect("Connection cancelled")
            }
        }
        return START_NOT_STICKY
    }

    override fun onRevoke() {
        disconnect("VPN permission revoked")
        super.onRevoke()
    }

    override fun onDestroy() {
        pingJob?.cancel()
        connectJob?.cancel()
        stopEnginesSync()
        serviceScope.cancel()
        super.onDestroy()
    }

    private fun detectIsCellular(mode: NetworkProfileMode): Boolean {
        return when (mode) {
            NetworkProfileMode.CELLULAR -> true
            NetworkProfileMode.HOME_WIFI -> false
            NetworkProfileMode.AUTO -> try {
                val cm = getSystemService(ConnectivityManager::class.java) ?: return false
                val active = cm.activeNetwork ?: return false
                val caps = cm.getNetworkCapabilities(active) ?: return false
                caps.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) &&
                    !caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)
            } catch (_: Exception) {
                false
            }
        }
    }

    private fun beginConnect() {
        if (connectJob?.isActive == true) return
        pingJob?.cancel()

        val settings = store.loadSettings()
        val isEn = settings.language.equals("en", ignoreCase = true)
        val isCellular = detectIsCellular(settings.networkProfileMode)
        val networkLabel = if (isCellular) {
            if (isEn) "Cellular ISP" else "اینترنت سیم‌کارت"
        } else {
            if (isEn) "Home / Wi-Fi" else "اینترنت خانگی / Wi-Fi"
        }

        val customGames = store.loadCustomEntries(isSocial = false)
        val customSocial = store.loadCustomEntries(isSocial = true)
        val allGames = scanner.scanGames(customGames)
        val allSocial = scanner.scanSocialApps(customSocial)

        val selectedGames = allGames.filter { settings.selectedGameIds.contains(it.id) }
        val selectedSocial = allSocial.filter { settings.selectedSocialIds.contains(it.id) }

        val targetDomains = linkedSetOf<String>()
        if (settings.discordEnabled) targetDomains.addAll(BypassCatalog.discordDomains)
        for (g in selectedGames) targetDomains.addAll(g.domains)
        for (s in selectedSocial) targetDomains.addAll(s.domains)

        val explicitCustomDomains = linkedSetOf<String>()
        for (g in selectedGames) if (g.isCustom) explicitCustomDomains.addAll(g.domains)
        for (s in selectedSocial) if (s.isCustom) explicitCustomDomains.addAll(s.domains)

        val hasDomainOnlySelection = selectedGames.any { it.domains.isNotEmpty() && it.packageNames.isEmpty() } ||
            selectedSocial.any { it.domains.isNotEmpty() && it.packageNames.isEmpty() }

        val targetPackages = linkedSetOf<String>()
        if (settings.discordEnabled) targetPackages.addAll(BypassCatalog.discordPackages)
        for (g in selectedGames) targetPackages.addAll(g.packageNames)
        for (s in selectedSocial) targetPackages.addAll(s.packageNames)
        if (settings.includeBrowsers || hasDomainOnlySelection) {
            targetPackages.addAll(scanner.getInstalledBrowserPackages())
        }

        if (!settings.customProxyEnabled && !settings.allAppsMode && !settings.discordEnabled &&
            selectedGames.isEmpty() && selectedSocial.isEmpty()
        ) {
            _uiState.update {
                it.copy(
                    phase = ConnectionPhase.FAILED,
                    statusText = if (isEn) "Connection failed" else "اتصال ناموفق",
                    subStatusText = if (isEn) "Enable Discord or select a game, app, or website first" else "ابتدا دیسکورد را روشن کنید یا یک بازی، برنامه یا سایت انتخاب کنید",
                    latencyMs = 0L,
                    canCancel = false,
                    isBusy = false
                )
            }
            requestTileRefresh()
            stopForegroundAndSelf()
            return
        }

        activeDomains = targetDomains
        customDomains = explicitCustomDomains
        discordActive = settings.discordEnabled
        telegramActive = selectedSocial.any { it.id == "telegram" }
        routeUnknownNonIr = settings.allAppsMode ||
            selectedGames.any { it.routeAllAppTraffic || it.domains.isEmpty() } ||
            selectedSocial.any { it.routeAllAppTraffic || it.domains.isEmpty() }

        val routingDesc = if (settings.allAppsMode) "AllApps" else "Split(pkgs=${targetPackages.size}, domains=${targetDomains.size}, custom=${explicitCustomDomains.size})"
        val targetsDesc = buildString {
            if (settings.discordEnabled) append("Discord ")
            if (selectedGames.isNotEmpty()) append("Games(${selectedGames.joinToString(",") { it.name }}) ")
            if (selectedSocial.isNotEmpty()) append("Social(${selectedSocial.joinToString(",") { it.name }})")
            if (isEmpty()) append("AllApps")
        }.trim()

        _uiState.update {
            it.copy(
                phase = ConnectionPhase.CONNECTING,
                statusText = if (isEn) "Connecting..." else "در حال اتصال...",
                subStatusText = networkLabel,
                networkLabel = networkLabel,
                isCellular = isCellular,
                canCancel = true,
                isBusy = true,
                warningDetail = ""
            )
        }
        requestTileRefresh()

        connectJob = serviceScope.launch {
            try {
                stopEnginesSync()
                dnsService.clearCache()
                diagnostics.beginSession(
                    appVersion = BuildConfig.VERSION_NAME,
                    network = if (isCellular) "Cellular" else "Wi-Fi",
                    routingMode = routingDesc,
                    targets = targetsDesc,
                    configsCount = settings.proxyConfigs.size
                )

                val probeJob = launch {
                    try { dnsService.probeAntiSanctionDns() } catch (_: Exception) {}
                }

                val relay = ensureRelayStarted()
                var connected = false
                var latency = 0L
                var activeLabel = ""
                var activeId = ""
                var failure = if (isEn) "Target unreachable on current network" else "اتصال روی این شبکه برقرار نشد"

                if (settings.customProxyEnabled) {
                    if (settings.proxyConfigs.isEmpty()) {
                        stopEnginesSync()
                        _uiState.update {
                            it.copy(
                                phase = ConnectionPhase.FAILED,
                                statusText = if (isEn) "Connection failed" else "اتصال ناموفق",
                                subStatusText = if (isEn) "No configs added" else "هیچ کانفیگی اضافه نشده است",
                                latencyMs = 0L,
                                canCancel = false,
                                isBusy = false
                            )
                        }
                        requestTileRefresh()
                        stopForegroundAndSelf()
                        return@launch
                    }

                    val primaryCfg = settings.proxyConfigs.firstOrNull { it.id == settings.activeProxyId }
                        ?: settings.proxyConfigs.first()
                    val candidates = if (settings.proxyAutoSwitch) {
                        listOf(primaryCfg) + settings.proxyConfigs.filter { it.id != primaryCfg.id }
                    } else {
                        listOf(primaryCfg)
                    }

                    for ((idx, cfg) in candidates.withIndex()) {
                        _uiState.update {
                            it.copy(
                                subStatusText = if (isEn) {
                                    "Testing config (${idx + 1}/${candidates.size}): ${cfg.name}"
                                } else {
                                    "تست کانفیگ (${idx + 1}/${candidates.size}): ${cfg.name}"
                                },
                                activeStrategyShort = cfg.name,
                                activeStrategyId = cfg.id
                            )
                        }

                        val stepStart = System.currentTimeMillis()
                        val parseRes = ProxyUriParser.parse(cfg.uriOrJson)
                        val parsed = parseRes.getOrNull()
                        if (parsed == null) {
                            failure = parseRes.exceptionOrNull()?.message ?: "Invalid config"
                            diagnostics.recordStep(cfg.name, false, 0L, false, failure)
                            continue
                        }

                        xrayRunner.stop()
                        var ready = true
                        when (parsed.kind) {
                            ProxyTransportKind.XRAY -> {
                                val xrayPort = SocksRelayServer.reserveFreeLoopbackPort()
                                val startRes = xrayRunner.start(applicationInfo.nativeLibraryDir, cacheDir, parsed, xrayPort)
                                if (startRes.isFailure) {
                                    ready = false
                                    failure = startRes.exceptionOrNull()?.message ?: "Xray start failed"
                                    diagnostics.recordStep(cfg.name, false, System.currentTimeMillis() - stepStart, false, failure)
                                } else {
                                    relay.setUpstream(
                                        SocksRelayServer.UpstreamConfig(
                                            mode = SocksRelayServer.UpstreamMode.SOCKS5,
                                            host = "127.0.0.1",
                                            port = xrayPort,
                                            routeAllThroughUpstream = settings.allAppsMode
                                        )
                                    )
                                }
                            }
                            ProxyTransportKind.SOCKS5 -> {
                                relay.setUpstream(
                                    SocksRelayServer.UpstreamConfig(
                                        mode = SocksRelayServer.UpstreamMode.SOCKS5,
                                        host = parsed.host,
                                        port = parsed.port,
                                        username = parsed.username,
                                        password = parsed.password,
                                        routeAllThroughUpstream = settings.allAppsMode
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
                                        password = parsed.password,
                                        routeAllThroughUpstream = settings.allAppsMode
                                    )
                                )
                            }
                        }

                        if (!ready) continue

                        val result = verifier.verify(
                            discordEnabled = settings.discordEnabled,
                            activeSocialIds = selectedSocial.map { it.id }.toSet(),
                            fallbackDomains = targetDomains.toList(),
                            maxAttempts = 1,
                            customDomains = explicitCustomDomains.toList()
                        )
                        diagnostics.recordStep(cfg.name, true, System.currentTimeMillis() - stepStart, result.success, result.detail, parsed.protocolLabel)
                        recordRelayDiagnostics(relay)

                        if (result.success) {
                            connected = true
                            latency = result.latencyMs
                            activeLabel = "${cfg.name} (${parsed.protocolLabel})"
                            activeId = cfg.id
                            store.saveSettings(settings.copy(activeProxyId = cfg.id))
                            break
                        } else {
                            failure = result.detail
                            xrayRunner.stop()
                            delay(150L)
                        }
                    }

                    if (!connected) {
                        stopEnginesSync()
                        val errMsg = if (isEn) "None of the configs connected: $failure" else "هیچ‌یک از کانفیگ‌ها متصل نشدند: $failure"
                        _uiState.update {
                            it.copy(
                                phase = ConnectionPhase.FAILED,
                                statusText = if (isEn) "Connection failed" else "اتصال ناموفق",
                                subStatusText = errMsg,
                                latencyMs = 0L,
                                canCancel = false,
                                isBusy = false
                            )
                        }
                        requestTileRefresh()
                        stopForegroundAndSelf()
                        return@launch
                    }
                } else {
                    val lastWorking = if (isCellular) settings.lastWorkingCellularStrategy else settings.lastWorkingWifiStrategy
                    val activeIsp = if (settings.selectedIspId.equals("auto", ignoreCase = true)) {
                        IspProfileCatalog.detectIsp(this@BeshkanVpnService, isCellular)
                    } else {
                        IspProfileCatalog.getProfile(settings.selectedIspId)
                    }
                    activeIspProfile = activeIsp
                    diagnostics.setIsp("${activeIsp.shortName} (selected=${settings.selectedIspId})")
                    smartTunnelStall.reset()
                    relay.setAutoFailoverToSecondary(settings.autoFailoverToTunnel)
                    relay.clearTunnelFailoverHosts()
                    relay.setSecondaryTunnelPort(0)
                    _uiState.update { it.copy(activeIspLabel = activeIsp.shortName) }

                    val queue = IspProfileCatalog.orderedStrategiesForIsp(activeIsp.id, isCellular, lastWorking)
                    val aiOrSpotifySelected = selectedSocial.any { it.id in setOf("chatgpt", "gemini", "claude", "devapis", "spotify") }
                    var curSettings = settings

                    probeJob.join()

                    var winningStrategy = queue.first()
                    for ((idx, strategy) in queue.withIndex()) {
                        _uiState.update {
                            it.copy(
                                subStatusText = if (isEn) {
                                    "Testing (${idx + 1}/${queue.size}): ${strategy.shortLabel}"
                                } else {
                                    "تست (${idx + 1}/${queue.size}): ${strategy.shortLabel}"
                                },
                                activeStrategyShort = strategy.shortLabel,
                                activeStrategyId = strategy.id
                            )
                        }

                        val stepStart = System.currentTimeMillis()
                        val backendPort = SocksRelayServer.reserveFreeLoopbackPort()
                        relay.setBackendPort(backendPort)

                        val fragSpec = strategy.xrayFragment
                        val engineKind = if (fragSpec != null) "Xray-Fragment" else "ByeDPI"
                        if (fragSpec != null) {
                            stopByeDpiSync()
                            xrayRunner.stop()
                            val fragJson = SmartTunnelManager.buildFreedomFragmentXrayConfigJson(fragSpec, backendPort)
                            val startRes = xrayRunner.startRawConfig(applicationInfo.nativeLibraryDir, cacheDir, fragJson, backendPort)
                            if (startRes.isFailure) {
                                val err = startRes.exceptionOrNull()?.message ?: "Xray fragment failed"
                                diagnostics.recordStep(strategy.shortLabel, false, System.currentTimeMillis() - stepStart, false, err, engineKind)
                                xrayRunner.stop()
                                continue
                            }
                        } else {
                            xrayRunner.stop()
                            val args = buildList {
                                add(strategy.proxyArgs.first())
                                add("-i"); add("127.0.0.1")
                                add("-p"); add(backendPort.toString())
                                addAll(strategy.proxyArgs.drop(1))
                            }.toTypedArray()

                            startByeDpi(args)
                            val alive = waitForLoopbackPort(backendPort, 1500L)
                            if (!alive) {
                                diagnostics.recordStep(strategy.shortLabel, false, System.currentTimeMillis() - stepStart, false, "ByeDPI exited", engineKind)
                                stopByeDpiSync()
                                continue
                            }
                        }

                        val result = verifier.verify(
                            discordEnabled = settings.discordEnabled,
                            activeSocialIds = selectedSocial.map { it.id }.toSet(),
                            fallbackDomains = targetDomains.toList(),
                            maxAttempts = 1,
                            customDomains = explicitCustomDomains.toList()
                        )
                        diagnostics.recordStep(strategy.shortLabel, true, System.currentTimeMillis() - stepStart, result.success, result.detail, engineKind)
                        recordRelayDiagnostics(relay)

                        if (result.success) {
                            connected = true
                            latency = result.latencyMs
                            winningStrategy = strategy
                            break
                        } else {
                            failure = result.detail
                            if (fragSpec != null) xrayRunner.stop() else stopByeDpiSync()
                            delay(180L)
                        }
                    }

                    if (!connected && curSettings.smartHybridTunnelEnabled && curSettings.autoFailoverToTunnel) {
                        _uiState.update {
                            it.copy(
                                subStatusText = if (isEn) "Starting WARP / Fallback tunnel..." else "راه‌اندازی تونل هوشمند WARP / پشتیبان...",
                                activeStrategyShort = "${activeIsp.shortName} \u2022 WARP"
                            )
                        }
                        val tRes = SmartTunnelManager.startSmartTunnel(
                            nativeLibDir = applicationInfo.nativeLibraryDir,
                            cacheDir = cacheDir,
                            settings = curSettings,
                            profile = activeIsp,
                            bootstrapSocksPort = null,
                            runner = smartTunnelXray,
                            datagramProtector = { protect(it) },
                            socketProtector = { protect(it) }
                        )
                        curSettings = tRes.updatedSettings
                        if (tRes.success) {
                            relay.setBackendPort(0)
                            relay.setSecondaryTunnelPort(tRes.tunnelPort)
                            connected = true
                            latency = tRes.latencyMs
                            activeLabel = "${activeIsp.shortName} \u2022 ${tRes.modeLabel}"
                            activeId = "smart-tunnel"
                            diagnostics.setSmartTunnel("Failover OK: ${tRes.modeLabel} (${latency}ms)")
                            store.saveSettings(curSettings)
                        } else {
                            diagnostics.setSmartTunnel("Failover FAIL: ${tRes.error}")
                            failure = "$failure (${tRes.error})"
                        }
                    }

                    if (!connected) {
                        diagnostics.setStatus("Failed: $failure")
                        stopEnginesSync()
                        _uiState.update {
                            it.copy(
                                phase = ConnectionPhase.FAILED,
                                statusText = if (isEn) "Connection failed" else "اتصال ناموفق",
                                subStatusText = failure,
                                latencyMs = 0L,
                                canCancel = false,
                                isBusy = false
                            )
                        }
                        requestTileRefresh()
                        stopForegroundAndSelf()
                        return@launch
                    }

                    if (activeId != "smart-tunnel") {
                        activeLabel = winningStrategy.shortLabel
                        activeId = winningStrategy.id
                        if (curSettings.smartHybridTunnelEnabled && (telegramActive || aiOrSpotifySelected)) {
                            _uiState.update {
                                it.copy(subStatusText = if (isEn) "Attaching WARP / Fallback for Telegram & AI..." else "اتصال تونل نامحدود برای تلگرام و AI...")
                            }
                            val tRes = SmartTunnelManager.startSmartTunnel(
                                nativeLibDir = applicationInfo.nativeLibraryDir,
                                cacheDir = cacheDir,
                                settings = curSettings,
                                profile = activeIsp,
                                bootstrapSocksPort = LOCAL_SOCKS_PORT,
                                runner = smartTunnelXray,
                                datagramProtector = { protect(it) },
                                socketProtector = { protect(it) }
                            )
                            curSettings = tRes.updatedSettings
                            if (tRes.success) {
                                relay.setSecondaryTunnelPort(tRes.tunnelPort)
                                diagnostics.setSmartTunnel("Hybrid OK: ${tRes.modeLabel}")
                                activeLabel = "${winningStrategy.shortLabel} + ${tRes.modeLabel}"
                            } else {
                                diagnostics.setSmartTunnel("Hybrid skipped: ${tRes.error}")
                            }
                        }
                        val updatedSettings = if (isCellular) {
                            curSettings.copy(lastWorkingCellularStrategy = winningStrategy.id)
                        } else {
                            curSettings.copy(lastWorkingWifiStrategy = winningStrategy.id)
                        }
                        store.saveSettings(updatedSettings)
                    }
                }

                startVpnTunnel(settings.allAppsMode, targetPackages)
                diagnostics.setStatus("Connected (${latency}ms)", activeLabel)
                recordRelayDiagnostics(relay)

                if (settings.soundEnabled) {
                    playSnapSound()
                }

                _uiState.update {
                    it.copy(
                        phase = ConnectionPhase.CONNECTED,
                        statusText = if (isEn) "Connected" else "متصل",
                        subStatusText = if (isEn) "Direct DPI bypass active \u2022 No VPN" else "عبور مستقیم فعال \u2022 بدون VPN",
                        latencyMs = latency,
                        activeStrategyShort = activeLabel,
                        activeStrategyId = activeId,
                        networkLabel = networkLabel,
                        isCellular = isCellular,
                        canCancel = false,
                        isBusy = false
                    )
                }
                updateNotification(
                    "Connected \u2022 $latency ms",
                    "$activeLabel \u2022 $networkLabel",
                    includeDisconnect = true
                )
                requestTileRefresh()
                startBackgroundPing(activeLabel, networkLabel, settings.discordEnabled)
            } catch (_: CancellationException) {
                stopEnginesSync()
                _uiState.update {
                    it.copy(
                        phase = ConnectionPhase.DISCONNECTED,
                        statusText = "",
                        subStatusText = "",
                        latencyMs = 0L,
                        canCancel = false,
                        isBusy = false
                    )
                }
                requestTileRefresh()
                stopForegroundAndSelf()
            } catch (e: Exception) {
                stopEnginesSync()
                diagnostics.recordStep("init", false, 0L, false, e.message ?: "error")
                _uiState.update {
                    it.copy(
                        phase = ConnectionPhase.FAILED,
                        statusText = if (isEn) "Connection failed" else "اتصال ناموفق",
                        subStatusText = e.message ?: "VPN setup failed",
                        latencyMs = 0L,
                        canCancel = false,
                        isBusy = false
                    )
                }
                requestTileRefresh()
                stopForegroundAndSelf()
            }
        }
    }

    private suspend fun waitForLoopbackPort(port: Int, timeoutMs: Long): Boolean {
        val deadline = System.currentTimeMillis() + timeoutMs
        var sawRunning = false
        while (System.currentTimeMillis() < deadline) {
            val running = ByeDpiNative.jniIsRunning()
            if (running) {
                sawRunning = true
                val ready = try {
                    Socket().use { s ->
                        s.connect(InetSocketAddress("127.0.0.1", port), 150)
                        true
                    }
                } catch (_: Exception) {
                    false
                }
                if (ready) return true
            } else if (sawRunning) {
                return false
            }
            delay(45L)
        }
        return ByeDpiNative.jniIsRunning()
    }

    private suspend fun startVpnTunnel(allApps: Boolean, allowedPackages: Set<String>) {
        val builder = Builder()
            .setSession("Beshkan")
            .setMtu(TUN_MTU)
            .addAddress(TUN_IPV4, 32)
            .addRoute("0.0.0.0", 0)
            .addAddress(TUN_IPV6, 128)
            .addRoute("::", 0)
            .addDnsServer(MAPDNS_IPV4)
            .setConfigureIntent(openAppPendingIntent())

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            builder.setMetered(false)
        }

        if (!allApps) {
            var addedCount = 0
            for (pkg in allowedPackages) {
                if (pkg == packageName) continue
                if (isPackageInstalled(pkg)) {
                    try {
                        builder.addAllowedApplication(pkg)
                        addedCount++
                    } catch (_: PackageManager.NameNotFoundException) {
                    }
                }
            }
            if (addedCount == 0) {
                try { builder.addDisallowedApplication(packageName) } catch (_: PackageManager.NameNotFoundException) {}
            }
        } else {
            try { builder.addDisallowedApplication(packageName) } catch (_: PackageManager.NameNotFoundException) {}
        }

        val pfd = builder.establish() ?: throw IllegalStateException("VPN permission denied by Android")
        tunFd = pfd

        val config = buildString {
            appendLine("tunnel:")
            appendLine("  mtu: $TUN_MTU")
            appendLine("  ipv4: $TUN_IPV4")
            appendLine("  ipv6: '$TUN_IPV6'")
            appendLine("socks5:")
            appendLine("  port: $LOCAL_SOCKS_PORT")
            appendLine("  address: 127.0.0.1")
            appendLine("  udp: 'udp'")
            appendLine("mapdns:")
            appendLine("  address: $MAPDNS_IPV4")
            appendLine("  port: 53")
            appendLine("  network: 198.18.128.0")
            appendLine("  netmask: 255.255.128.0")
            appendLine("  cache-size: 10000")
            appendLine("misc:")
            appendLine("  task-stack-size: 86016")
        }

        val libPath = File(applicationInfo.nativeLibraryDir, "libhev-socks5-tunnel.so").absolutePath
        val fdNum = pfd.fd
        val rcHolder = AtomicInteger(0)
        val thread = Thread({
            rcHolder.set(TProxyNative.startTunnel(libPath, config, fdNum))
        }, "Beshkan-HevTunnel").apply {
            isDaemon = true
            start()
        }
        tunnelThread = thread

        val deadline = System.currentTimeMillis() + 500L
        while (System.currentTimeMillis() < deadline) {
            if (TProxyNative.isTunnelRunning()) return
            if (!thread.isAlive) break
            delay(25L)
        }
        if (!thread.isAlive && rcHolder.get() != 0) {
            val err = try { TProxyNative.getLastError() } catch (_: Throwable) { "" }
            try { tunFd?.close() } catch (_: Exception) {}
            tunFd = null
            tunnelThread = null
            throw IllegalStateException("TUN tunnel failed (rc=${rcHolder.get()}: $err)")
        }
    }

    private fun playSnapSound() {
        serviceScope.launch(Dispatchers.Main) {
            try {
                val mp = MediaPlayer.create(this@BeshkanVpnService, R.raw.silky_snap)
                mp?.setOnCompletionListener { it.release() }
                mp?.start()
            } catch (_: Exception) {
            }
        }
    }

    private fun recordRelayDiagnostics(relay: SocksRelayServer) {
        val tunStats = try { TProxyNative.getTunnelStats() } catch (_: Throwable) { LongArray(4) }
        val tunErr = try { TProxyNative.getLastError() } catch (_: Throwable) { "" }
        val tx = if (tunStats.isNotEmpty()) tunStats[0] else 0L
        val rx = if (tunStats.size >= 3) tunStats[2] else 0L
        diagnostics.setStats(
            doh = dnsService.lastDohSummary,
            antiSanction = dnsService.hasWorkingAntiSanctionDns,
            connections = relay.connectionCount(),
            proxied = relay.proxiedCount(),
            direct = relay.directCount(),
            dohOk = dnsService.dohCount(),
            edgeFallback = dnsService.edgeCount(),
            voice = relay.voiceStats(),
            tx = tx,
            rx = rx,
            tunErr = tunErr
        )
    }

    private fun startBackgroundPing(strategyShort: String, networkLabel: String, discordEnabled: Boolean) {
        pingJob?.cancel()
        pingJob = serviceScope.launch {
            while (true) {
                delay(15_000L)
                if (_uiState.value.phase != ConnectionPhase.CONNECTED) break
                val ms = verifier.ping(discordEnabled)
                socksRelay?.let { recordRelayDiagnostics(it) }
                if (ms > 0L) {
                    _uiState.update {
                        if (it.phase != ConnectionPhase.CONNECTED) it else it.copy(latencyMs = ms)
                    }
                    updateNotification("Connected \u2022 $ms ms", "$strategyShort \u2022 $networkLabel", includeDisconnect = true)
                }

                val relay = socksRelay
                if (relay != null && smartTunnelXray.isRunning() && relay.getSecondaryTunnelPort() > 0) {
                    val tunStats = try { TProxyNative.getTunnelStats() } catch (_: Throwable) { LongArray(4) }
                    val tx = if (tunStats.isNotEmpty()) tunStats[0] else 0L
                    val rx = if (tunStats.size >= 3) tunStats[2] else 0L
                    val trafficStalled = smartTunnelStall.updateTraffic(System.currentTimeMillis(), rx, tx)
                    val tgProbe = TelegramMtprotoProbe.probeAnyDcViaSocks5(relay.getSecondaryTunnelPort(), 3000)
                    val probeStalled = smartTunnelStall.recordProbeResult(tgProbe > 0L)

                    if ((trafficStalled || probeStalled) && rotatingSmartTunnel.compareAndSet(false, true)) {
                        try {
                            val curSettings = store.loadSettings()
                            val isp = activeIspProfile
                            val book = WarpRouteBook.fromJson(curSettings.routeBookByIsp[isp.id])
                            val prevEp = curSettings.warpEndpointsByIsp[isp.id]
                            val primaryDisguise = isp.preferredDisguises.firstOrNull() ?: com.beshkan.app.engine.DisguiseKind.QUIC
                            if (!prevEp.isNullOrBlank()) {
                                book.recordFailure(prevEp, primaryDisguise)
                            }
                            val rbMap = curSettings.routeBookByIsp.toMutableMap()
                            rbMap[isp.id] = book.toJson()
                            val nextSettings = curSettings.copy(routeBookByIsp = rbMap)
                            smartTunnelXray.stop()
                            val bootstrap = if (relay.getBackendPort() > 0) LOCAL_SOCKS_PORT else null
                            val tRes = SmartTunnelManager.startSmartTunnel(
                                nativeLibDir = applicationInfo.nativeLibraryDir,
                                cacheDir = cacheDir,
                                settings = nextSettings,
                                profile = isp,
                                bootstrapSocksPort = bootstrap,
                                runner = smartTunnelXray,
                                datagramProtector = { protect(it) },
                                socketProtector = { protect(it) }
                            )
                            store.saveSettings(tRes.updatedSettings)
                            if (tRes.success && _uiState.value.phase == ConnectionPhase.CONNECTED) {
                                relay.setSecondaryTunnelPort(tRes.tunnelPort)
                            }
                            smartTunnelStall.reset()
                        } finally {
                            rotatingSmartTunnel.set(false)
                        }
                    }
                }
            }
        }
    }

    private fun disconnect(reason: String) {
        pingJob?.cancel()
        connectJob?.cancel()
        serviceScope.launch {
            stopEnginesSync()
            _uiState.update {
                it.copy(
                    phase = ConnectionPhase.DISCONNECTED,
                    statusText = "",
                    subStatusText = reason,
                    latencyMs = 0L,
                    canCancel = false,
                    isBusy = false
                )
            }
            requestTileRefresh()
            withContext(Dispatchers.Main) { stopForegroundAndSelf() }
        }
    }

    private fun ensureRelayStarted(): SocksRelayServer {
        socksRelay?.let { return it }
        return SocksRelayServer(
            dnsService = dnsService,
            listenPort = LOCAL_SOCKS_PORT,
            activeDomainsProvider = { activeDomains },
            telegramActiveProvider = { telegramActive },
            routeUnknownNonIrProvider = { routeUnknownNonIr },
            quicDecoy = loadAssetOrFallback("drover-packet.bin", 1200),
            stunDecoy = loadAssetOrFallback("stun.bin", 100),
            dtlsDecoy = loadAssetOrFallback("dtls_clienthello_w3_org.bin", 226),
            socketProtector = { protect(it) },
            datagramProtector = { protect(it) },
            discordEnabledProvider = { discordActive },
            customDomainsProvider = { customDomains }
        ).also {
            it.start()
            socksRelay = it
        }
    }

    private fun loadAssetOrFallback(name: String, size: Int): ByteArray = try {
        assets.open(name).use { it.readBytes() }
    } catch (_: Exception) {
        ByteArray(size)
    }

    private fun startByeDpi(args: Array<String>) {
        stopByeDpiSync()
        proxyThread = Thread({ ByeDpiNative.jniStartProxy(args) }, "Beshkan-ByeDPI").apply {
            isDaemon = true
            start()
        }
    }

    private fun stopByeDpiSync() {
        try { ByeDpiNative.jniStopProxy() } catch (_: Throwable) {}
        proxyThread?.let { try { it.join(1200L) } catch (_: InterruptedException) {} }
        proxyThread = null
    }

    private fun stopEnginesSync() {
        try { TProxyNative.stopTunnel() } catch (_: Throwable) {}
        tunnelThread?.let { try { it.join(1000L) } catch (_: InterruptedException) {} }
        tunnelThread = null
        try { tunFd?.close() } catch (_: Exception) {}
        tunFd = null
        socksRelay?.stop()
        socksRelay = null
        xrayRunner.stop()
        smartTunnelXray.stop()
        stopByeDpiSync()
    }

    private fun isPackageInstalled(pkg: String): Boolean = try {
        packageManager.getPackageInfo(pkg, 0)
        true
    } catch (_: Exception) {
        false
    }

    private fun requestTileRefresh() {
        try {
            TileService.requestListeningState(this, ComponentName(this, BeshkanTileService::class.java))
        } catch (_: Exception) {
        }
    }

    private fun ensureNotificationChannel() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val manager = getSystemService(NotificationManager::class.java)
            val channel = NotificationChannel(CHANNEL_ID, getString(R.string.vpn_channel_name), NotificationManager.IMPORTANCE_LOW).apply {
                setShowBadge(false)
                description = "Persistent status notification while Beshkan is active"
            }
            manager.createNotificationChannel(channel)
        }
    }

    private fun startForegroundWithNotification(title: String, body: String, includeDisconnect: Boolean) {
        val notification = buildNotification(title, body, includeDisconnect)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
            startForeground(NOTIFICATION_ID, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
        } else {
            startForeground(NOTIFICATION_ID, notification)
        }
    }

    private fun updateNotification(title: String, body: String, includeDisconnect: Boolean) {
        val manager = getSystemService(NotificationManager::class.java)
        manager.notify(NOTIFICATION_ID, buildNotification(title, body, includeDisconnect))
    }

    private fun buildNotification(title: String, body: String, includeDisconnect: Boolean): Notification {
        val builder = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            Notification.Builder(this, CHANNEL_ID)
        } else {
            @Suppress("DEPRECATION")
            Notification.Builder(this)
        }
        builder
            .setSmallIcon(R.drawable.ic_beshkan_notification)
            .setContentTitle("Beshkan \u2022 $title")
            .setContentText(body)
            .setContentIntent(openAppPendingIntent())
            .setOngoing(true)
            .setOnlyAlertOnce(true)

        if (includeDisconnect) {
            val stopIntent = Intent(this, BeshkanVpnService::class.java).apply { action = ACTION_DISCONNECT }
            val stopPending = PendingIntent.getService(this, 10, stopIntent, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)
            builder.addAction(Notification.Action.Builder(null, "Disconnect", stopPending).build())
        }
        return builder.build()
    }

    private fun openAppPendingIntent(): PendingIntent {
        val intent = Intent(this, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        return PendingIntent.getActivity(this, 0, intent, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)
    }

    private fun stopForegroundAndSelf() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.N) {
            stopForeground(STOP_FOREGROUND_REMOVE)
        } else {
            @Suppress("DEPRECATION")
            stopForeground(true)
        }
        stopSelf()
    }

    companion object {
        const val ACTION_CONNECT = "com.beshkan.app.CONNECT"
        const val ACTION_DISCONNECT = "com.beshkan.app.DISCONNECT"
        const val ACTION_CANCEL = "com.beshkan.app.CANCEL"

        const val LOCAL_SOCKS_PORT = 1080
        private const val TUN_MTU = 1400
        private const val TUN_IPV4 = "198.18.0.1"
        private const val TUN_IPV6 = "fc00::1"
        private const val MAPDNS_IPV4 = "198.18.0.2"
        private const val CHANNEL_ID = "beshkan_vpn_channel"
        private const val NOTIFICATION_ID = 2001

        private val _uiState = MutableStateFlow(TunnelUiState())
        val uiState: StateFlow<TunnelUiState> = _uiState.asStateFlow()

        @Volatile
        private var lastDiagnosticsProvider: (() -> String)? = null

        fun buildCurrentDiagnostics(fallbackVersion: String): String =
            lastDiagnosticsProvider?.invoke() ?: "Beshkan Android v$fallbackVersion\nAndroid ${Build.VERSION.RELEASE} (SDK ${Build.VERSION.SDK_INT})\nStatus: ${_uiState.value.phase}"
    }
}
