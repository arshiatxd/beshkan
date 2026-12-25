package com.beshkan.app

import android.Manifest
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.BitmapFactory
import android.net.Uri
import android.net.VpnService
import android.os.Build
import android.os.Bundle
import android.provider.OpenableColumns
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import androidx.core.content.FileProvider
import androidx.core.view.WindowCompat
import com.beshkan.app.data.BeshkanStore
import com.beshkan.app.engine.DeviceAppScanner
import com.beshkan.app.engine.IspProfile
import com.beshkan.app.engine.IspProfileCatalog
import com.beshkan.app.engine.MtprotoProxyItem
import com.beshkan.app.engine.ProfileSyncCodec
import com.beshkan.app.engine.ProxyFileImporter
import com.beshkan.app.engine.ProxyPingEngine
import com.beshkan.app.engine.SmartTunnelManager
import com.beshkan.app.engine.UpdateInfo
import com.beshkan.app.engine.UpdateService
import com.beshkan.app.engine.XrayRunner
import com.beshkan.app.model.AppSettings
import com.beshkan.app.model.ConnectionPhase
import com.beshkan.app.model.InstalledAppInfo
import com.beshkan.app.model.ManagedAppEntry
import com.beshkan.app.model.ProxyConfigEntry
import com.beshkan.app.model.ThemePalette
import com.beshkan.app.service.BeshkanVpnService
import com.beshkan.app.ui.BeshkanStrings
import com.beshkan.app.ui.components.ActionPillButton
import com.beshkan.app.ui.components.BoltIcon
import com.beshkan.app.ui.components.CheckmarkIcon
import com.beshkan.app.ui.components.ConfigIcon
import com.beshkan.app.ui.components.GlobeIcon
import com.beshkan.app.ui.components.MoreDotsIcon
import com.beshkan.app.ui.components.QrSyncOverlay
import com.beshkan.app.ui.components.SearchIcon
import com.beshkan.app.ui.components.SettingsIcon
import com.beshkan.app.ui.screens.AddAppModalOverlay
import com.beshkan.app.ui.screens.AddConfigModalOverlay
import com.beshkan.app.ui.screens.ConfigsScreen
import com.beshkan.app.ui.screens.ConnectScreen
import com.beshkan.app.ui.screens.LogViewerModalOverlay
import com.beshkan.app.ui.screens.ManagedAppListScreen
import com.beshkan.app.ui.screens.PrivacyModalOverlay
import com.beshkan.app.ui.screens.QuickSelectOverlay
import com.beshkan.app.ui.screens.SettingsScreen
import com.beshkan.app.ui.screens.UpdateModalOverlay
import com.beshkan.app.ui.theme.BeshkanTheme
import com.beshkan.app.ui.theme.LocalBeshkanColors
import com.beshkan.app.ui.theme.LocalBeshkanFont
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.util.UUID

class MainActivity : ComponentActivity() {
    private lateinit var store: BeshkanStore
    private lateinit var scanner: DeviceAppScanner
    private val updateService = UpdateService(BuildConfig.VERSION_NAME)

    private var onSettingsChangedCallback: ((AppSettings) -> Unit)? = null
    private var onSyncStatusCallback: ((String, Boolean) -> Unit)? = null
    private var onCameraPermissionCallback: ((Boolean) -> Unit)? = null
    private var onConfigImportCallback: ((String, String?, Boolean) -> Unit)? = null
    private var onIncomingIntentCallback: ((Intent) -> Unit)? = null
    private var pendingExportJson: String = ""

    private val importConfigFileLauncher = registerForActivityResult(
        ActivityResultContracts.OpenDocument()
    ) { uri: Uri? ->
        if (uri != null) {
            onIncomingIntentCallback?.invoke(Intent(Intent.ACTION_VIEW, uri))
        }
    }

    private val vpnPermissionLauncher = registerForActivityResult(
        ActivityResultContracts.StartActivityForResult()
    ) { result ->
        if (result.resultCode == RESULT_OK) {
            startVpnConnect()
        }
    }

    private val notifPermissionLauncher = registerForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) { }

    private val cameraPermissionLauncher = registerForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) { granted ->
        onCameraPermissionCallback?.invoke(granted)
    }

    private val exportJsonLauncher = registerForActivityResult(
        ActivityResultContracts.CreateDocument("application/json")
    ) { uri: Uri? ->
        if (uri != null && pendingExportJson.isNotEmpty()) {
            try {
                contentResolver.openOutputStream(uri)?.use { out ->
                    out.write(pendingExportJson.toByteArray(Charsets.UTF_8))
                }
            } catch (_: Exception) {
            }
        }
    }

    private val importJsonLauncher = registerForActivityResult(
        ActivityResultContracts.OpenDocument()
    ) { uri: Uri? ->
        if (uri != null) {
            try {
                val text = contentResolver.openInputStream(uri)?.bufferedReader()?.use { it.readText() }.orEmpty()
                handleSyncImport(text)
            } catch (_: Exception) {
                onSyncStatusCallback?.invoke("Failed to read file", true)
            }
        }
    }

    private val pickQrImageLauncher = registerForActivityResult(
        ActivityResultContracts.GetContent()
    ) { uri: Uri? ->
        if (uri != null) {
            try {
                val bitmap = contentResolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it) }
                val decoded = bitmap?.let { ProfileSyncCodec.decodeQrFromBitmap(it) }
                if (decoded != null) {
                    handleSyncImport(decoded)
                } else {
                    onSyncStatusCallback?.invoke("No valid QR code found in image", true)
                }
            } catch (_: Exception) {
                onSyncStatusCallback?.invoke("Failed to decode QR image", true)
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        onIncomingIntentCallback?.invoke(intent)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        store = BeshkanStore(this)
        scanner = DeviceAppScanner(this)
        UpdateService.cleanupStaleDownloads(this)

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            if (ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
                notifPermissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
            }
        }

        setContent {
            val scope = rememberCoroutineScope()
            var settings by remember { mutableStateOf(store.loadSettings()) }
            var customGames by remember { mutableStateOf(store.loadCustomEntries(isSocial = false)) }
            var customSocial by remember { mutableStateOf(store.loadCustomEntries(isSocial = true)) }
            var games by remember { mutableStateOf<List<ManagedAppEntry>>(emptyList()) }
            var socialApps by remember { mutableStateOf<List<ManagedAppEntry>>(emptyList()) }
            var installedApps by remember { mutableStateOf<List<InstalledAppInfo>>(emptyList()) }

            var activeTab by remember { mutableIntStateOf(0) }
            var showMenu by remember { mutableStateOf(false) }
            var showQuickGames by remember { mutableStateOf(false) }
            var showQuickSocial by remember { mutableStateOf(false) }
            var showAddGameModal by remember { mutableStateOf(false) }
            var showAddSocialModal by remember { mutableStateOf(false) }
            var showAddConfigModal by remember { mutableStateOf(false) }
            var showSyncModal by remember { mutableStateOf(false) }
            var showPrivacyModal by remember { mutableStateOf(false) }
            var showLogModal by remember { mutableStateOf(false) }
            var showIspModal by remember { mutableStateOf(false) }
            var smartTunnelStatus by remember { mutableStateOf("") }
            var smartTunnelBusy by remember { mutableStateOf(false) }
            var mtprotoItems by remember { mutableStateOf<List<MtprotoProxyItem>>(emptyList()) }
            var configTestResults by remember { mutableStateOf<Map<String, Pair<Boolean, String>>>(emptyMap()) }
            var configTestingIds by remember { mutableStateOf<Set<String>>(emptySet()) }
            var configStatusText by remember { mutableStateOf("") }
            var configStatusErr by remember { mutableStateOf(false) }
            var isPingingAll by remember { mutableStateOf(false) }
            var pingCompleted by remember { mutableIntStateOf(0) }
            var pingTotal by remember { mutableIntStateOf(0) }
            var pingJob by remember { mutableStateOf<Job?>(null) }

            var gameScanStatus by remember { mutableStateOf("") }
            var socialScanStatus by remember { mutableStateOf("") }
            var settingsBanner by remember { mutableStateOf("") }
            var syncStatus by remember { mutableStateOf("") }
            var syncStatusErr by remember { mutableStateOf(false) }
            var hasCamPerm by remember {
                mutableStateOf(
                    ContextCompat.checkSelfPermission(this, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED
                )
            }

            var updateInfo by remember { mutableStateOf<UpdateInfo?>(null) }
            var showUpdateModal by remember { mutableStateOf(false) }
            var updateDownloading by remember { mutableStateOf(false) }
            var updateProgress by remember { mutableStateOf(0f) }
            var updateStatusText by remember { mutableStateOf("") }

            val uiState by BeshkanVpnService.uiState.collectAsState()
            val isLocked = uiState.phase == ConnectionPhase.CONNECTED || uiState.phase == ConnectionPhase.CONNECTING
            val strings = remember(settings.language) { BeshkanStrings(settings.language.equals("en", ignoreCase = true)) }

            fun applySettings(next: AppSettings) {
                settings = next
                store.saveSettings(next)
                val p = ThemePalette.fromSettings(next)
                window.statusBarColor = p.titleBar.toArgb()
                window.navigationBarColor = p.sidebar.toArgb()
                val lightStatus = ThemePalette.luminance(p.titleBar) > 0.5
                val lightNav = ThemePalette.luminance(p.sidebar) > 0.5
                val ctrl = WindowCompat.getInsetsController(window, window.decorView)
                ctrl.isAppearanceLightStatusBars = lightStatus
                ctrl.isAppearanceLightNavigationBars = lightNav
            }

            onSettingsChangedCallback = { updated -> applySettings(updated) }
            onSyncStatusCallback = { msg, err -> syncStatus = msg; syncStatusErr = err }
            onCameraPermissionCallback = { granted ->
                hasCamPerm = granted
                if (!granted) {
                    syncStatus = strings.cameraDenied
                    syncStatusErr = true
                }
            }

            fun addConfigsAsync(raw: String, sourceLabel: String?, jumpToConfigs: Boolean) {
                scope.launch {
                    if (raw.startsWith("__ERR__:")) {
                        configStatusText = raw.removePrefix("__ERR__:")
                        configStatusErr = true
                        if (jumpToConfigs) activeTab = 3
                        return@launch
                    }
                    val parsedRes = withContext(Dispatchers.IO) {
                        ProxyFileImporter.importText(raw, sourceLabel ?: "Pasted")
                    }
                    if (parsedRes.isFailure) {
                        configStatusText = parsedRes.exceptionOrNull()?.message ?: "Invalid config"
                        configStatusErr = true
                        if (jumpToConfigs) activeTab = 3
                        return@launch
                    }
                    val existingUris = settings.proxyConfigs.map { it.uriOrJson.trim() }.toMutableSet()
                    val capacityLeft = (BeshkanStore.MAX_STORED_CONFIGS - settings.proxyConfigs.size).coerceAtLeast(0)
                    val added = mutableListOf<ProxyConfigEntry>()
                    var hitCap = false
                    for (item in parsedRes.getOrThrow().entries) {
                        val u = item.uriOrJson.trim()
                        if (u.isEmpty() || !existingUris.add(u)) continue
                        if (added.size >= capacityLeft) {
                            hitCap = true
                            break
                        }
                        added.add(
                            ProxyConfigEntry(
                                id = "px-${UUID.randomUUID().toString().take(8)}",
                                name = item.label.ifBlank { item.protocolLabel },
                                protocolLabel = item.protocolLabel,
                                uriOrJson = u
                            )
                        )
                    }
                    if (added.isNotEmpty()) {
                        val merged = settings.proxyConfigs + added
                        val nextActive = settings.activeProxyId.ifBlank { added.first().id }
                        applySettings(settings.copy(proxyConfigs = merged, activeProxyId = nextActive))
                        configStatusText = if (hitCap) {
                            "${added.size} ${strings.configAddedCount} (${strings.configCapReached})"
                        } else {
                            "${added.size} ${strings.configAddedCount}"
                        }
                        configStatusErr = false
                    } else if (hitCap) {
                        configStatusText = strings.configCapReached
                        configStatusErr = true
                    }
                    if (jumpToConfigs) activeTab = 3
                }
            }

            fun processIncomingIntentAsync(incoming: Intent?) {
                if (incoming == null) return
                scope.launch {
                    val extracted = withContext(Dispatchers.IO) {
                        extractConfigsFromIntent(incoming)
                    } ?: return@launch
                    addConfigsAsync(extracted.first, extracted.second, jumpToConfigs = true)
                }
            }

            onConfigImportCallback = { raw, src, jump -> addConfigsAsync(raw, src, jump) }
            onIncomingIntentCallback = { inc -> processIncomingIntentAsync(inc) }

            suspend fun rescanAll(
                gamesCustom: List<ManagedAppEntry> = customGames,
                socialCustom: List<ManagedAppEntry> = customSocial
            ) {
                val (g, s, all) = withContext(Dispatchers.IO) {
                    Triple(
                        scanner.scanGames(gamesCustom),
                        scanner.scanSocialApps(socialCustom),
                        scanner.listAllLaunchableApps()
                    )
                }
                games = g
                socialApps = s
                installedApps = all
            }

            LaunchedEffect(Unit) {
                applySettings(settings)
                rescanAll(customGames, customSocial)
                processIncomingIntentAsync(intent)
                val found = updateService.checkForUpdate()
                if (found != null) {
                    updateInfo = found
                    showUpdateModal = true
                }
            }

            val selectedGameIds = settings.selectedGameIds.toSet()
            val selectedSocialIds = settings.selectedSocialIds.toSet()
            val selectedGames = remember(games, selectedGameIds) { games.filter { selectedGameIds.contains(it.id) } }
            val selectedSocial = remember(socialApps, selectedSocialIds) { socialApps.filter { selectedSocialIds.contains(it.id) } }

            val customDomains = remember(customGames, customSocial) {
                (customGames + customSocial).flatMap { it.domains }.distinct()
            }
            val syncProfile = remember(settings, customDomains) {
                ProfileSyncCodec.fromSettings(settings, customDomains)
            }
            val exportCode = remember(syncProfile) { ProfileSyncCodec.encodeCompact(syncProfile) }
            val exportQrBitmap = remember(exportCode, showSyncModal) {
                if (showSyncModal) ProfileSyncCodec.generateQrBitmap(exportCode, 560) else null
            }

            BeshkanTheme(settings = settings) {
                val colors = LocalBeshkanColors.current
                val font = LocalBeshkanFont.current

                Box(
                    modifier = Modifier
                        .fillMaxSize()
                        .background(colors.mainBg)
                        .safeDrawingPadding()
                ) {
                    Column(modifier = Modifier.fillMaxSize()) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(56.dp)
                                .background(colors.titleBar)
                                .padding(horizontal = 14.dp)
                        ) {
                            Image(
                                painter = painterResource(R.drawable.beshkan_hand_logo),
                                contentDescription = "Beshkan",
                                contentScale = ContentScale.Fit,
                                modifier = Modifier.size(30.dp)
                            )
                            Spacer(Modifier.width(10.dp))
                            Text(
                                text = strings.appName,
                                fontFamily = font,
                                fontWeight = FontWeight.Bold,
                                fontSize = 20.sp,
                                color = colors.titleBarText,
                                modifier = Modifier.weight(1f)
                            )
                            Box {
                                Box(
                                    contentAlignment = Alignment.Center,
                                    modifier = Modifier
                                        .size(38.dp)
                                        .clip(RoundedCornerShape(10.dp))
                                        .background(colors.titleBarText.copy(alpha = 0.12f))
                                        .clickable { showMenu = true }
                                ) {
                                    MoreDotsIcon(color = colors.titleBarText, size = 20.dp)
                                }
                                DropdownMenu(
                                    expanded = showMenu,
                                    onDismissRequest = { showMenu = false },
                                    modifier = Modifier
                                        .background(colors.surface)
                                        .border(1.2.dp, colors.accent.copy(alpha = 0.45f), RoundedCornerShape(10.dp))
                                ) {
                                    DropdownMenuItem(
                                        text = {
                                            Text(strings.syncSection, fontFamily = font, fontSize = 13.5.sp, color = colors.primaryText)
                                        },
                                        onClick = {
                                            showMenu = false
                                            syncStatus = ""
                                            showSyncModal = true
                                        }
                                    )
                                    HorizontalDivider(color = colors.divider)
                                    DropdownMenuItem(
                                        text = {
                                            Text(strings.viewLogBtn, fontFamily = font, fontSize = 13.5.sp, color = colors.accent, fontWeight = FontWeight.SemiBold)
                                        },
                                        onClick = {
                                            showMenu = false
                                            showLogModal = true
                                        }
                                    )
                                    DropdownMenuItem(
                                        text = {
                                            Text(strings.diagnosticsBtn, fontFamily = font, fontSize = 13.5.sp, color = colors.primaryText)
                                        },
                                        onClick = {
                                            showMenu = false
                                            copyToClipboard("Beshkan Log", BeshkanVpnService.buildCurrentDiagnostics(BuildConfig.VERSION_NAME))
                                            settingsBanner = strings.diagnosticsCopied
                                        }
                                    )
                                    HorizontalDivider(color = colors.divider)
                                    DropdownMenuItem(
                                        text = {
                                            Text(strings.privacyBtn, fontFamily = font, fontSize = 13.5.sp, color = colors.primaryText)
                                        },
                                        onClick = {
                                            showMenu = false
                                            showPrivacyModal = true
                                        }
                                    )
                                    DropdownMenuItem(
                                        text = {
                                            Text(strings.checkUpdateBtn, fontFamily = font, fontSize = 13.5.sp, color = colors.primaryText)
                                        },
                                        onClick = {
                                            showMenu = false
                                            scope.launch {
                                                val found = updateService.checkForUpdate()
                                                if (found != null) {
                                                    updateInfo = found
                                                    showUpdateModal = true
                                                } else {
                                                    settingsBanner = strings.upToDate
                                                }
                                            }
                                        }
                                    )
                                }
                            }
                        }

                        Box(modifier = Modifier.weight(1f).fillMaxWidth()) {
                            when (activeTab) {
                                0 -> ConnectScreen(
                                    strings = strings,
                                    uiState = uiState,
                                    discordEnabled = settings.discordEnabled,
                                    selectedIspLabel = if (settings.selectedIspId == "auto") {
                                        if (uiState.activeIspLabel.isNotBlank()) "${strings.ispAuto} (${uiState.activeIspLabel})" else strings.ispAuto
                                    } else {
                                        IspProfileCatalog.getProfile(settings.selectedIspId).shortName
                                    },
                                    selectedGames = selectedGames,
                                    selectedSocial = selectedSocial,
                                    onToggleConnect = {
                                        if (uiState.phase == ConnectionPhase.CONNECTED || uiState.phase == ConnectionPhase.CONNECTING) {
                                            startService(Intent(this@MainActivity, BeshkanVpnService::class.java).apply {
                                                action = BeshkanVpnService.ACTION_DISCONNECT
                                            })
                                        } else {
                                            val prep = VpnService.prepare(this@MainActivity)
                                            if (prep != null) vpnPermissionLauncher.launch(prep) else startVpnConnect()
                                        }
                                    },
                                    onDiscordToggle = { if (!isLocked) applySettings(settings.copy(discordEnabled = it)) },
                                    onOpenIspPicker = { if (!isLocked) showIspModal = true },
                                    onOpenGamesSelector = { if (!isLocked) showQuickGames = true },
                                    onOpenSocialSelector = { if (!isLocked) showQuickSocial = true }
                                )
                                1 -> ManagedAppListScreen(
                                    strings = strings,
                                    isSocial = false,
                                    entries = games,
                                    selectedIds = selectedGameIds,
                                    scanStatus = gameScanStatus,
                                    isLocked = isLocked,
                                    onToggleSelect = { id, sel ->
                                        if (isLocked) return@ManagedAppListScreen
                                        val next = if (sel) (settings.selectedGameIds + id).distinct() else settings.selectedGameIds.filter { it != id }
                                        applySettings(settings.copy(selectedGameIds = next))
                                    },
                                    onSelectAll = {
                                        if (isLocked) return@ManagedAppListScreen
                                        applySettings(settings.copy(selectedGameIds = games.filter { it.isInstalled }.map { it.id }.ifEmpty { games.map { it.id } }))
                                    },
                                    onClearAll = { if (!isLocked) applySettings(settings.copy(selectedGameIds = emptyList())) },
                                    onScan = {
                                        scope.launch {
                                            rescanAll(customGames, customSocial)
                                            val count = games.count { it.isInstalled }
                                            gameScanStatus = "$count ${strings.gamesFound}"
                                        }
                                    },
                                    onOpenAddModal = { if (!isLocked) showAddGameModal = true },
                                    onDeleteCustom = { id ->
                                        if (isLocked) return@ManagedAppListScreen
                                        val updatedCustom = customGames.filter { it.id != id }
                                        customGames = updatedCustom
                                        store.saveCustomEntries(updatedCustom, isSocial = false)
                                        applySettings(settings.copy(selectedGameIds = settings.selectedGameIds.filter { it != id }))
                                        scope.launch { rescanAll(updatedCustom, customSocial) }
                                    }
                                )
                                2 -> ManagedAppListScreen(
                                    strings = strings,
                                    isSocial = true,
                                    entries = socialApps,
                                    selectedIds = selectedSocialIds,
                                    scanStatus = socialScanStatus,
                                    isLocked = isLocked,
                                    onToggleSelect = { id, sel ->
                                        if (isLocked) return@ManagedAppListScreen
                                        val next = if (sel) (settings.selectedSocialIds + id).distinct() else settings.selectedSocialIds.filter { it != id }
                                        applySettings(settings.copy(selectedSocialIds = next))
                                    },
                                    onSelectAll = { if (!isLocked) applySettings(settings.copy(selectedSocialIds = socialApps.map { it.id })) },
                                    onClearAll = { if (!isLocked) applySettings(settings.copy(selectedSocialIds = emptyList())) },
                                    onScan = {
                                        scope.launch {
                                            rescanAll(customGames, customSocial)
                                            val count = socialApps.count { it.isInstalled }
                                            socialScanStatus = "$count ${strings.appsFound}"
                                        }
                                    },
                                    onOpenAddModal = { if (!isLocked) showAddSocialModal = true },
                                    onDeleteCustom = { id ->
                                        if (isLocked) return@ManagedAppListScreen
                                        val updatedCustom = customSocial.filter { it.id != id }
                                        customSocial = updatedCustom
                                        store.saveCustomEntries(updatedCustom, isSocial = true)
                                        applySettings(settings.copy(selectedSocialIds = settings.selectedSocialIds.filter { it != id }))
                                        scope.launch { rescanAll(customGames, updatedCustom) }
                                    }
                                )
                                3 -> ConfigsScreen(
                                    strings = strings,
                                    customProxyEnabled = settings.customProxyEnabled,
                                    autoSwitchEnabled = settings.proxyAutoSwitch,
                                    smartHybridEnabled = settings.smartHybridTunnelEnabled,
                                    autoFailoverEnabled = settings.autoFailoverToTunnel,
                                    publicFallbackEnabled = settings.publicFallbackEnabled,
                                    smartTunnelStatus = smartTunnelStatus,
                                    mtprotoItems = mtprotoItems,
                                    smartBusy = smartTunnelBusy,
                                    activeProxyId = settings.activeProxyId,
                                    configs = settings.proxyConfigs,
                                    testResults = configTestResults,
                                    testingIds = configTestingIds,
                                    statusText = configStatusText,
                                    statusIsError = configStatusErr,
                                    isLocked = isLocked,
                                    isPingingAll = isPingingAll,
                                    pingCompleted = pingCompleted,
                                    pingTotal = pingTotal,
                                    onToggleCustomProxy = { if (!isLocked) applySettings(settings.copy(customProxyEnabled = it)) },
                                    onToggleAutoSwitch = { if (!isLocked) applySettings(settings.copy(proxyAutoSwitch = it)) },
                                    onToggleSmartHybrid = { if (!isLocked) applySettings(settings.copy(smartHybridTunnelEnabled = it)) },
                                    onToggleAutoFailover = { if (!isLocked) applySettings(settings.copy(autoFailoverToTunnel = it)) },
                                    onTogglePublicFallback = { if (!isLocked) applySettings(settings.copy(publicFallbackEnabled = it)) },
                                    onScanWarp = {
                                        smartTunnelBusy = true
                                        smartTunnelStatus = if (strings.isEn) "Scanning clean WARP endpoints..." else "در حال اسکن IPهای تمیز WARP..."
                                        scope.launch {
                                            val prof = IspProfileCatalog.getProfile(settings.selectedIspId)
                                            val found = SmartTunnelManager.scanCleanWarpEndpoints(prof, 3)
                                            if (found.isNotEmpty()) {
                                                val map = settings.warpEndpointsByIsp.toMutableMap()
                                                map[prof.id] = found.first().first
                                                applySettings(settings.copy(warpEndpointsByIsp = map))
                                                smartTunnelStatus = found.joinToString(" \u2022 ") { "${it.first} (${it.second}ms)" }
                                            } else {
                                                smartTunnelStatus = if (strings.isEn) "No direct WARP reply; TCP-443 fallback ready." else "پاسخ مستقیمی از WARP نبود؛ فید TCP-443 آماده است."
                                            }
                                            smartTunnelBusy = false
                                        }
                                    },
                                    onFetchMtproto = {
                                        smartTunnelBusy = true
                                        mtprotoItems = emptyList()
                                        smartTunnelStatus = if (strings.isEn) "Fetching live MTProto proxies..." else "در حال دریافت پروکسی‌های زنده تلگرام..."
                                        scope.launch {
                                            val prof = IspProfileCatalog.getProfile(settings.selectedIspId)
                                            val bootstrap = if (uiState.phase == ConnectionPhase.CONNECTED) BeshkanVpnService.LOCAL_SOCKS_PORT else null
                                            val items = SmartTunnelManager.fetchBestMtprotoProxies(prof, bootstrap, 3)
                                            mtprotoItems = items
                                            smartTunnelStatus = if (items.isNotEmpty()) {
                                                if (strings.isEn) "${items.size} live proxies ready" else "${items.size} پروکسی زنده پیدا شد"
                                            } else {
                                                if (strings.isEn) "None reachable right now. Connect Beshkan first." else "پروکسی زنده‌ای یافت نشد. ابتدا بشکن را وصل کنید."
                                            }
                                            smartTunnelBusy = false
                                        }
                                    },
                                    onOpenMtproto = { item ->
                                        try {
                                            startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(item.tgUri)))
                                        } catch (_: Exception) {
                                            copyToClipboard("MTProto", item.tgUri)
                                            smartTunnelStatus = if (strings.isEn) "Link copied" else "لینک کپی شد"
                                        }
                                    },
                                    onSelectActive = { id -> if (!isLocked) applySettings(settings.copy(activeProxyId = id)) },
                                    onTestConfig = { cfg ->
                                        configTestingIds = configTestingIds + cfg.id
                                        scope.launch {
                                            val res = XrayRunner.testCustomProxy(this@MainActivity, cfg.uriOrJson)
                                            configTestResults = configTestResults + (cfg.id to res)
                                            configTestingIds = configTestingIds - cfg.id
                                        }
                                    },
                                    onDeleteConfig = { id ->
                                        if (isLocked) return@ConfigsScreen
                                        val rem = settings.proxyConfigs.filter { it.id != id }
                                        val nextActive = if (settings.activeProxyId == id) rem.firstOrNull()?.id.orEmpty() else settings.activeProxyId
                                        applySettings(settings.copy(proxyConfigs = rem, activeProxyId = nextActive))
                                    },
                                    onClearAll = {
                                        if (isLocked) return@ConfigsScreen
                                        applySettings(settings.copy(proxyConfigs = emptyList(), activeProxyId = ""))
                                        configTestResults = emptyMap()
                                    },
                                    onPingAndSort = {
                                        if (isPingingAll || settings.proxyConfigs.isEmpty()) return@ConfigsScreen
                                        val snapshot = settings.proxyConfigs
                                        isPingingAll = true
                                        pingCompleted = 0
                                        pingTotal = snapshot.size
                                        pingJob = scope.launch {
                                            try {
                                                val pinged = ProxyPingEngine.pingAll(
                                                    configs = snapshot,
                                                    timeoutMs = 2000,
                                                    maxConcurrency = 40,
                                                    onProgress = { done, total ->
                                                        pingCompleted = done
                                                        pingTotal = total
                                                    }
                                                )
                                                val sorted = ProxyPingEngine.sortByPing(pinged)
                                                val aliveCount = sorted.count { (it.pingMs ?: -1L) > 0L }
                                                val bestActive = sorted.firstOrNull { (it.pingMs ?: -1L) > 0L }?.id
                                                    ?: settings.activeProxyId
                                                applySettings(settings.copy(proxyConfigs = sorted, activeProxyId = bestActive))
                                                configStatusText = if (strings.isEn) {
                                                    "Pinged ${sorted.size}: $aliveCount alive, sorted fastest first"
                                                } else {
                                                    "پینگ ${sorted.size} کانفیگ کامل شد: $aliveCount سالم (مرتب‌شده بر اساس کمترین پینگ)"
                                                }
                                                configStatusErr = aliveCount == 0
                                            } catch (_: CancellationException) {
                                                configStatusText = if (strings.isEn) "Ping cancelled" else "پینگ متوقف شد"
                                                configStatusErr = false
                                            } finally {
                                                isPingingAll = false
                                                pingJob = null
                                            }
                                        }
                                    },
                                    onCancelPing = {
                                        pingJob?.cancel()
                                        pingJob = null
                                        isPingingAll = false
                                    },
                                    onRemoveFailed = {
                                        if (isLocked) return@ConfigsScreen
                                        val kept = settings.proxyConfigs.filter { it.pingMs != -1L }
                                        val removed = settings.proxyConfigs.size - kept.size
                                        val nextActive = if (kept.any { it.id == settings.activeProxyId }) {
                                            settings.activeProxyId
                                        } else {
                                            kept.firstOrNull()?.id.orEmpty()
                                        }
                                        applySettings(settings.copy(proxyConfigs = kept, activeProxyId = nextActive))
                                        configStatusText = if (strings.isEn) {
                                            "Removed $removed failed config(s)"
                                        } else {
                                            "$removed کانفیگ ناموفق حذف شد"
                                        }
                                        configStatusErr = false
                                    },
                                    onImportFile = { importConfigFileLauncher.launch(arrayOf("*/*")) },
                                    onOpenPasteModal = { showAddConfigModal = true }
                                )
                                else -> SettingsScreen(
                                    strings = strings,
                                    settings = settings,
                                    statusBanner = settingsBanner,
                                    isLocked = isLocked,
                                    onUpdateSettings = { applySettings(it) },
                                    onOpenSync = { syncStatus = ""; showSyncModal = true },
                                    onOpenPrivacy = { showPrivacyModal = true },
                                    onOpenLog = { showLogModal = true },
                                    onCopyDiagnostics = {
                                        copyToClipboard("Beshkan Log", BeshkanVpnService.buildCurrentDiagnostics(BuildConfig.VERSION_NAME))
                                        settingsBanner = strings.diagnosticsCopied
                                    },
                                    onCheckUpdate = {
                                        scope.launch {
                                            val found = updateService.checkForUpdate()
                                            if (found != null) {
                                                updateInfo = found
                                                showUpdateModal = true
                                            } else {
                                                settingsBanner = strings.upToDate
                                            }
                                        }
                                    }
                                )
                            }
                        }

                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.SpaceAround,
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(68.dp)
                                .background(colors.sidebar)
                                .padding(horizontal = 6.dp)
                        ) {
                            BottomNavItem(strings.navConnect, activeTab == 0, { activeTab = 0 }) { c -> BoltIcon(c, 20.dp) }
                            BottomNavItem(strings.navGames, activeTab == 1, { activeTab = 1 }) { c -> SearchIcon(c, 20.dp) }
                            BottomNavItem(strings.navSocial, activeTab == 2, { activeTab = 2 }) { c -> GlobeIcon(c, 20.dp) }
                            BottomNavItem(strings.navConfigs, activeTab == 3, { activeTab = 3 }) { c -> ConfigIcon(c, 20.dp) }
                            BottomNavItem(strings.navSettings, activeTab == 4, { activeTab = 4 }) { c -> SettingsIcon(c, 20.dp) }
                        }
                    }

                    if (showIspModal && !isLocked) {
                        IspPickerOverlay(
                            strings = strings,
                            selectedIspId = settings.selectedIspId,
                            onSelect = { id ->
                                IspProfileCatalog.invalidateCache()
                                applySettings(settings.copy(selectedIspId = id))
                                showIspModal = false
                            },
                            onDismiss = { showIspModal = false }
                        )
                    }

                    if (showQuickGames && !isLocked) {
                        QuickSelectOverlay(
                            strings = strings,
                            title = strings.games,
                            entries = games,
                            selectedIds = selectedGameIds,
                            onToggleSelect = { id, sel ->
                                val next = if (sel) (settings.selectedGameIds + id).distinct() else settings.selectedGameIds.filter { it != id }
                                applySettings(settings.copy(selectedGameIds = next))
                            },
                            onSelectAll = { applySettings(settings.copy(selectedGameIds = games.filter { it.isInstalled }.map { it.id }.ifEmpty { games.map { it.id } })) },
                            onClearAll = { applySettings(settings.copy(selectedGameIds = emptyList())) },
                            onDismiss = { showQuickGames = false }
                        )
                    }

                    if (showQuickSocial && !isLocked) {
                        QuickSelectOverlay(
                            strings = strings,
                            title = strings.socialApi,
                            entries = socialApps,
                            selectedIds = selectedSocialIds,
                            onToggleSelect = { id, sel ->
                                val next = if (sel) (settings.selectedSocialIds + id).distinct() else settings.selectedSocialIds.filter { it != id }
                                applySettings(settings.copy(selectedSocialIds = next))
                            },
                            onSelectAll = { applySettings(settings.copy(selectedSocialIds = socialApps.map { it.id })) },
                            onClearAll = { applySettings(settings.copy(selectedSocialIds = emptyList())) },
                            onDismiss = { showQuickSocial = false }
                        )
                    }

                    if (showAddGameModal && !isLocked) {
                        AddAppModalOverlay(
                            strings = strings,
                            isSocial = false,
                            installedApps = installedApps,
                            onSmartDetect = { scanner.resolveSmartInput(it, isSocial = false) },
                            onAddInstalled = { app ->
                                val entry = ManagedAppEntry(
                                    id = "cust-${UUID.randomUUID().toString().take(8)}",
                                    name = app.label,
                                    packageNames = listOf(app.packageName),
                                    isInstalled = true,
                                    isCustom = true,
                                    isSocial = false,
                                    routeAllAppTraffic = true,
                                    iconKey = app.packageName,
                                    detectedGameEngine = app.gameEngine
                                )
                                val updatedCustom = customGames + entry
                                customGames = updatedCustom
                                store.saveCustomEntries(updatedCustom, isSocial = false)
                                applySettings(settings.copy(selectedGameIds = (settings.selectedGameIds + entry.id).distinct()))
                                scope.launch { rescanAll(updatedCustom, customSocial) }
                            },
                            onAddCustomDomain = { name, domains ->
                                val entry = ManagedAppEntry(
                                    id = "cust-${UUID.randomUUID().toString().take(8)}",
                                    name = name,
                                    domains = domains.mapNotNull { DeviceAppScanner.normalizeDomain(it) }.distinct(),
                                    isCustom = true,
                                    isSocial = false
                                )
                                val updatedCustom = customGames + entry
                                customGames = updatedCustom
                                store.saveCustomEntries(updatedCustom, isSocial = false)
                                applySettings(settings.copy(selectedGameIds = (settings.selectedGameIds + entry.id).distinct()))
                                scope.launch { rescanAll(updatedCustom, customSocial) }
                            },
                            onDismiss = { showAddGameModal = false }
                        )
                    }

                    if (showAddSocialModal && !isLocked) {
                        AddAppModalOverlay(
                            strings = strings,
                            isSocial = true,
                            installedApps = installedApps,
                            onSmartDetect = { scanner.resolveSmartInput(it, isSocial = true) },
                            onAddInstalled = { app ->
                                val entry = ManagedAppEntry(
                                    id = "soc-${UUID.randomUUID().toString().take(8)}",
                                    name = app.label,
                                    packageNames = listOf(app.packageName),
                                    isInstalled = true,
                                    isCustom = true,
                                    isSocial = true,
                                    routeAllAppTraffic = true,
                                    iconKey = app.packageName
                                )
                                val updatedCustom = customSocial + entry
                                customSocial = updatedCustom
                                store.saveCustomEntries(updatedCustom, isSocial = true)
                                applySettings(settings.copy(selectedSocialIds = (settings.selectedSocialIds + entry.id).distinct()))
                                scope.launch { rescanAll(customGames, updatedCustom) }
                            },
                            onAddCustomDomain = { name, domains ->
                                val entry = ManagedAppEntry(
                                    id = "soc-${UUID.randomUUID().toString().take(8)}",
                                    name = name,
                                    domains = domains.mapNotNull { DeviceAppScanner.normalizeDomain(it) }.distinct(),
                                    isCustom = true,
                                    isSocial = true
                                )
                                val updatedCustom = customSocial + entry
                                customSocial = updatedCustom
                                store.saveCustomEntries(updatedCustom, isSocial = true)
                                applySettings(settings.copy(selectedSocialIds = (settings.selectedSocialIds + entry.id).distinct()))
                                scope.launch { rescanAll(customGames, updatedCustom) }
                            },
                            onDismiss = { showAddSocialModal = false }
                        )
                    }

                    if (showAddConfigModal) {
                        AddConfigModalOverlay(
                            strings = strings,
                            onAddText = { raw -> addConfigsAsync(raw, "Pasted", jumpToConfigs = false) },
                            onDismiss = { showAddConfigModal = false }
                        )
                    }

                    if (showSyncModal) {
                        QrSyncOverlay(
                            strings = strings,
                            exportCode = exportCode,
                            exportQrBitmap = exportQrBitmap,
                            statusMessage = syncStatus,
                            statusIsError = syncStatusErr,
                            hasCameraPermission = hasCamPerm,
                            onRequestCameraPermission = { cameraPermissionLauncher.launch(Manifest.permission.CAMERA) },
                            onCopyCode = {
                                copyToClipboard("Beshkan Profile", exportCode)
                                syncStatus = strings.syncCopied
                                syncStatusErr = false
                            },
                            onSaveJson = {
                                pendingExportJson = ProfileSyncCodec.toJson(syncProfile)
                                exportJsonLauncher.launch("beshkan-profile.json")
                            },
                            onPickQrImage = { pickQrImageLauncher.launch("image/*") },
                            onImportJson = { importJsonLauncher.launch(arrayOf("application/json", "text/plain")) },
                            onApplyCode = { raw -> handleSyncImport(raw) },
                            onDismiss = { showSyncModal = false }
                        )
                    }

                    if (showPrivacyModal) {
                        PrivacyModalOverlay(strings = strings, onDismiss = { showPrivacyModal = false })
                    }

                    if (showLogModal) {
                        val currentLog = BeshkanVpnService.buildCurrentDiagnostics(BuildConfig.VERSION_NAME)
                        LogViewerModalOverlay(
                            strings = strings,
                            logText = currentLog,
                            onCopy = {
                                copyToClipboard("Beshkan Log", currentLog)
                                settingsBanner = strings.diagnosticsCopied
                                showLogModal = false
                            },
                            onDismiss = { showLogModal = false }
                        )
                    }

                    val activeUpdate = updateInfo
                    if (showUpdateModal && activeUpdate != null) {
                        UpdateModalOverlay(
                            strings = strings,
                            info = activeUpdate,
                            downloading = updateDownloading,
                            progress = updateProgress,
                            statusText = updateStatusText,
                            onInstall = {
                                if (!updateDownloading) {
                                    updateDownloading = true
                                    updateStatusText = "Downloading..."
                                    scope.launch {
                                        try {
                                            val apk = updateService.downloadApk(this@MainActivity, activeUpdate) { p ->
                                                updateProgress = p
                                            }
                                            updateDownloading = false
                                            showUpdateModal = false
                                            launchApkInstaller(apk)
                                        } catch (e: Exception) {
                                            updateDownloading = false
                                            updateStatusText = e.message ?: "Download failed"
                                        }
                                    }
                                }
                            },
                            onLater = {
                                if (!updateDownloading) showUpdateModal = false
                            }
                        )
                    }
                }
            }
        }
    }

    private fun extractConfigsFromIntent(intent: Intent): Pair<String, String?>? {
        return when (intent.action) {
            Intent.ACTION_SEND -> {
                val text = intent.getStringExtra(Intent.EXTRA_TEXT)
                @Suppress("DEPRECATION")
                val streamUri = intent.getParcelableExtra<Uri>(Intent.EXTRA_STREAM)
                val clipUri = intent.clipData?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.uri
                val uri = streamUri ?: clipUri
                when {
                    uri != null -> readUriForConfig(uri)
                    !text.isNullOrBlank() -> text to "Shared text"
                    else -> null
                }
            }
            Intent.ACTION_SEND_MULTIPLE -> {
                val uris = linkedSetOf<Uri>()
                @Suppress("DEPRECATION")
                intent.getParcelableArrayListExtra<Uri>(Intent.EXTRA_STREAM)?.let { uris.addAll(it) }
                intent.clipData?.let { cd ->
                    for (i in 0 until cd.itemCount) {
                        cd.getItemAt(i)?.uri?.let { uris.add(it) }
                    }
                }
                val combined = mutableListOf<String>()
                var lastErr: String? = null
                for (u in uris) {
                    val res = readUriForConfig(u) ?: continue
                    if (res.first.startsWith("__ERR__:")) {
                        lastErr = res.first
                    } else {
                        combined.add(res.first)
                    }
                }
                when {
                    combined.isNotEmpty() -> combined.joinToString("\n") to "Shared files"
                    lastErr != null -> lastErr to null
                    else -> null
                }
            }
            Intent.ACTION_VIEW -> {
                val uri = intent.data ?: return null
                val scheme = uri.scheme?.lowercase()
                if (scheme in setOf("vless", "vmess", "trojan", "ss", "socks5", "socks", "hysteria2", "hy2", "tuic", "wireguard", "wg")) {
                    uri.toString() to "Link"
                } else {
                    readUriForConfig(uri)
                }
            }
            else -> null
        }
    }

    private fun queryDisplayName(uri: Uri): String? {
        return try {
            contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { cursor ->
                if (cursor.moveToFirst()) {
                    val idx = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME)
                    if (idx >= 0) cursor.getString(idx)?.takeIf { it.isNotBlank() } else null
                } else null
            } ?: uri.lastPathSegment
        } catch (_: Exception) {
            uri.lastPathSegment
        }
    }

    private fun readUriForConfig(uri: Uri): Pair<String, String?>? {
        return try {
            val bytes = contentResolver.openInputStream(uri)?.use { it.readBytes() } ?: return null
            val name = queryDisplayName(uri)
            val res = ProxyFileImporter.importBytes(bytes, name)
            if (res.isSuccess) {
                val data = res.getOrThrow()
                data.entries.joinToString("\n") { it.uriOrJson } to data.sourceName
            } else {
                ("__ERR__:" + (res.exceptionOrNull()?.message ?: "Invalid file")) to null
            }
        } catch (e: Exception) {
            ("__ERR__:" + (e.message ?: "Failed to read file")) to null
        }
    }

    private fun handleSyncImport(raw: String) {
        val profile = ProfileSyncCodec.decode(raw)
        if (profile == null) {
            onSyncStatusCallback?.invoke("Invalid Beshkan sync code or JSON", true)
            return
        }
        val current = store.loadSettings()
        val updated = ProfileSyncCodec.applyToSettings(profile, current)
        store.saveSettings(updated)
        if (profile.customDomains.isNotEmpty()) {
            val existing = store.loadCustomEntries(isSocial = false).toMutableList()
            val existingDomains = existing.flatMap { it.domains }.toSet()
            val newDomains = profile.customDomains.filter { !existingDomains.contains(it) }
            if (newDomains.isNotEmpty()) {
                existing.add(
                    ManagedAppEntry(
                        id = "sync-${UUID.randomUUID().toString().take(6)}",
                        name = "Synced Domains",
                        domains = newDomains,
                        isCustom = true
                    )
                )
                store.saveCustomEntries(existing, isSocial = false)
            }
        }
        onSettingsChangedCallback?.invoke(updated)
        val strings = BeshkanStrings(updated.language.equals("en", ignoreCase = true))
        onSyncStatusCallback?.invoke(strings.syncApplied, false)
    }

    private fun startVpnConnect() {
        val intent = Intent(this, BeshkanVpnService::class.java).apply {
            action = BeshkanVpnService.ACTION_CONNECT
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            startForegroundService(intent)
        } else {
            startService(intent)
        }
    }

    private fun copyToClipboard(label: String, text: String) {
        val cm = getSystemService(ClipboardManager::class.java)
        cm?.setPrimaryClip(ClipData.newPlainText(label, text))
    }

    private fun launchApkInstaller(apkFile: File) {
        val uri = FileProvider.getUriForFile(this, "$packageName.fileprovider", apkFile)
        val intent = Intent(Intent.ACTION_VIEW).apply {
            setDataAndType(uri, "application/vnd.android.package-archive")
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        startActivity(intent)
    }
}

@Composable
private fun BottomNavItem(
    label: String,
    selected: Boolean,
    onClick: () -> Unit,
    icon: @Composable (Color) -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    val tint = if (selected) colors.accent else colors.secondaryText
    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        modifier = Modifier
            .clip(RoundedCornerShape(12.dp))
            .clickable(onClick = onClick)
            .padding(horizontal = 3.dp, vertical = 4.dp)
    ) {
        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier
                .width(46.dp)
                .height(30.dp)
                .clip(RoundedCornerShape(15.dp))
                .background(if (selected) colors.navSelectedBg else Color.Transparent)
        ) {
            icon(tint)
        }
        Spacer(Modifier.height(2.dp))
        Text(
            text = label,
            fontFamily = font,
            fontWeight = if (selected) FontWeight.Bold else FontWeight.Normal,
            fontSize = 10.5.sp,
            color = tint,
            maxLines = 1
        )
    }
}

@Composable
private fun IspPickerOverlay(
    strings: BeshkanStrings,
    selectedIspId: String,
    onSelect: (String) -> Unit,
    onDismiss: () -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current

    val grouped = remember {
        listOf(
            "auto" to IspProfileCatalog.profiles.filter { it.categoryTag == "auto" },
            "home" to IspProfileCatalog.profiles.filter { it.categoryTag == "home" },
            "mobile" to IspProfileCatalog.profiles.filter { it.categoryTag == "mobile" },
            "tdlte" to IspProfileCatalog.profiles.filter { it.categoryTag == "tdlte" }
        ).filter { it.second.isNotEmpty() }
    }

    Box(
        contentAlignment = Alignment.Center,
        modifier = Modifier
            .fillMaxSize()
            .background(Color.Black.copy(alpha = 0.58f))
            .clickable(onClick = onDismiss)
            .padding(18.dp)
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .heightIn(max = 560.dp)
                .clip(RoundedCornerShape(16.dp))
                .background(colors.mainBg)
                .border(1.5.dp, colors.accent.copy(alpha = 0.5f), RoundedCornerShape(16.dp))
                .clickable(enabled = false) {}
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .fillMaxWidth()
                    .background(colors.titleBar)
                    .padding(horizontal = 16.dp, vertical = 12.dp)
            ) {
                Text(
                    text = strings.ispPickerTitle,
                    fontFamily = font,
                    fontWeight = FontWeight.Bold,
                    fontSize = 15.5.sp,
                    color = colors.titleBarText,
                    modifier = Modifier.weight(1f)
                )
            }

            LazyColumn(
                verticalArrangement = Arrangement.spacedBy(5.dp),
                modifier = Modifier
                    .weight(1f, fill = false)
                    .padding(horizontal = 14.dp, vertical = 10.dp)
            ) {
                grouped.forEach { (cat, list) ->
                    val catTitle = when (cat) {
                        "auto" -> strings.ispCatAuto
                        "mobile" -> strings.ispCatMobile
                        "tdlte" -> strings.ispCatTdlte
                        else -> strings.ispCatHome
                    }
                    item(key = "cat-$cat") {
                        Text(
                            text = catTitle,
                            fontFamily = font,
                            fontWeight = FontWeight.Bold,
                            fontSize = 11.5.sp,
                            color = colors.accent,
                            modifier = Modifier.padding(top = 6.dp, bottom = 2.dp, start = 4.dp)
                        )
                    }
                    items(list, key = { it.id }) { prof: IspProfile ->
                        val active = prof.id.equals(selectedIspId, ignoreCase = true)
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(10.dp))
                                .background(if (active) colors.navSelectedBg else colors.surface)
                                .border(
                                    width = if (active) 1.5.dp else 1.dp,
                                    color = if (active) colors.accent else colors.border,
                                    shape = RoundedCornerShape(10.dp)
                                )
                                .clickable { onSelect(prof.id) }
                                .padding(horizontal = 12.dp, vertical = 10.dp)
                        ) {
                            Text(
                                text = if (strings.isEn) prof.nameEn else prof.nameFa,
                                fontFamily = font,
                                fontWeight = if (active) FontWeight.Bold else FontWeight.Normal,
                                fontSize = 13.5.sp,
                                color = if (active) colors.accent else colors.primaryText,
                                modifier = Modifier.weight(1f)
                            )
                            if (active) {
                                Box(
                                    contentAlignment = Alignment.Center,
                                    modifier = Modifier
                                        .size(20.dp)
                                        .clip(CircleShape)
                                        .background(colors.accent.copy(alpha = 0.16f))
                                ) {
                                    CheckmarkIcon(colors.accent, 13.dp)
                                }
                            }
                        }
                    }
                }
            }

            Box(modifier = Modifier.padding(horizontal = 14.dp, vertical = 10.dp)) {
                ActionPillButton(strings.close, onClick = onDismiss, modifier = Modifier.fillMaxWidth())
            }
        }
    }
}