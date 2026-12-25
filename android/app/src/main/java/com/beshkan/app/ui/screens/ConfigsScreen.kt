package com.beshkan.app.ui.screens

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
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.beshkan.app.data.BeshkanStore
import com.beshkan.app.engine.MtprotoProxyItem
import com.beshkan.app.model.ProxyConfigEntry
import com.beshkan.app.ui.BeshkanStrings
import com.beshkan.app.ui.components.ActionPillButton
import com.beshkan.app.ui.theme.LocalBeshkanColors
import com.beshkan.app.ui.theme.LocalBeshkanFont

@Composable
fun ConfigsScreen(
    strings: BeshkanStrings,
    customProxyEnabled: Boolean,
    autoSwitchEnabled: Boolean,
    smartHybridEnabled: Boolean,
    autoFailoverEnabled: Boolean,
    publicFallbackEnabled: Boolean,
    smartTunnelStatus: String,
    mtprotoItems: List<MtprotoProxyItem>,
    smartBusy: Boolean,
    activeProxyId: String,
    configs: List<ProxyConfigEntry>,
    testResults: Map<String, Pair<Boolean, String>>,
    testingIds: Set<String>,
    statusText: String,
    statusIsError: Boolean,
    isLocked: Boolean = false,
    isPingingAll: Boolean = false,
    pingCompleted: Int = 0,
    pingTotal: Int = 0,
    onToggleCustomProxy: (Boolean) -> Unit,
    onToggleAutoSwitch: (Boolean) -> Unit,
    onToggleSmartHybrid: (Boolean) -> Unit,
    onToggleAutoFailover: (Boolean) -> Unit,
    onTogglePublicFallback: (Boolean) -> Unit,
    onScanWarp: () -> Unit,
    onFetchMtproto: () -> Unit,
    onOpenMtproto: (MtprotoProxyItem) -> Unit,
    onSelectActive: (String) -> Unit,
    onTestConfig: (ProxyConfigEntry) -> Unit,
    onDeleteConfig: (String) -> Unit,
    onClearAll: () -> Unit,
    onPingAndSort: () -> Unit,
    onCancelPing: () -> Unit,
    onRemoveFailed: () -> Unit,
    onImportFile: () -> Unit,
    onOpenPasteModal: () -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    var searchQuery by remember { mutableStateOf("") }

    val filteredConfigs = remember(configs, searchQuery) {
        val q = searchQuery.trim().lowercase()
        if (q.isEmpty()) configs else configs.filter {
            it.name.lowercase().contains(q) || it.protocolLabel.lowercase().contains(q)
        }
    }
    val hasFailedConfigs = remember(configs) { configs.any { it.pingMs == -1L } }

    LazyColumn(
        verticalArrangement = Arrangement.spacedBy(8.dp),
        modifier = Modifier
            .fillMaxSize()
            .padding(horizontal = 14.dp, vertical = 10.dp)
    ) {
        if (isLocked) {
            item(key = "lock-banner") {
                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(colors.statusWarn.copy(alpha = 0.14f))
                        .border(1.dp, colors.statusWarn.copy(alpha = 0.55f), RoundedCornerShape(10.dp))
                        .padding(horizontal = 12.dp, vertical = 7.dp)
                ) {
                    Text(strings.lockedWhileConnected, fontFamily = font, fontSize = 12.sp, color = colors.statusWarn)
                }
            }
        }

        item(key = "smart-tunnel-card") {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .alpha(if (isLocked) 0.6f else 1f)
                    .clip(RoundedCornerShape(12.dp))
                    .background(colors.surface)
                    .border(1.dp, colors.accent.copy(alpha = 0.7f), RoundedCornerShape(12.dp))
                    .padding(horizontal = 12.dp, vertical = 8.dp)
            ) {
                Text(strings.smartTunnelTitle, fontFamily = font, fontWeight = FontWeight.Bold, fontSize = 13.sp, color = colors.accent)
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                    Text(strings.smartHybridToggle, fontFamily = font, fontSize = 12.sp, color = colors.primaryText, modifier = Modifier.weight(1f))
                    Switch(
                        checked = smartHybridEnabled,
                        onCheckedChange = onToggleSmartHybrid,
                        enabled = !isLocked,
                        colors = SwitchDefaults.colors(checkedThumbColor = Color.White, checkedTrackColor = colors.statusOk, uncheckedThumbColor = Color.White, uncheckedTrackColor = colors.border)
                    )
                }
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                    Text(strings.autoFailoverToggle, fontFamily = font, fontSize = 11.5.sp, color = colors.primaryText, modifier = Modifier.weight(1f))
                    Switch(
                        checked = autoFailoverEnabled,
                        onCheckedChange = onToggleAutoFailover,
                        enabled = !isLocked,
                        colors = SwitchDefaults.colors(checkedThumbColor = Color.White, checkedTrackColor = colors.accent, uncheckedThumbColor = Color.White, uncheckedTrackColor = colors.border)
                    )
                }
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                    Text(strings.publicFallbackToggle, fontFamily = font, fontSize = 11.5.sp, color = colors.primaryText, modifier = Modifier.weight(1f))
                    Switch(
                        checked = publicFallbackEnabled,
                        onCheckedChange = onTogglePublicFallback,
                        enabled = !isLocked,
                        colors = SwitchDefaults.colors(checkedThumbColor = Color.White, checkedTrackColor = colors.accent, uncheckedThumbColor = Color.White, uncheckedTrackColor = colors.border)
                    )
                }
                Spacer(Modifier.height(4.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth()) {
                    ActionPillButton(strings.scanWarpBtn, onClick = { if (!smartBusy) onScanWarp() }, modifier = Modifier.weight(1f))
                    ActionPillButton(strings.fetchMtprotoBtn, onClick = { if (!smartBusy) onFetchMtproto() }, accent = true, modifier = Modifier.weight(1f))
                }
                if (smartTunnelStatus.isNotBlank()) {
                    Spacer(Modifier.height(4.dp))
                    Text(smartTunnelStatus, fontFamily = font, fontSize = 11.sp, color = colors.secondaryText, maxLines = 2, overflow = TextOverflow.Ellipsis)
                }
                if (mtprotoItems.isNotEmpty()) {
                    Spacer(Modifier.height(4.dp))
                    mtprotoItems.forEach { item ->
                        Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth().padding(vertical = 2.dp)) {
                            Text(
                                text = "${item.server}:${item.port} (${item.latencyMs}ms)${if (item.isFakeTls) " \u2022 TLS" else ""}",
                                fontFamily = FontFamily.SansSerif,
                                fontSize = 11.sp,
                                color = colors.primaryText,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis,
                                modifier = Modifier.weight(1f)
                            )
                            Spacer(Modifier.width(6.dp))
                            ActionPillButton(strings.openInTelegram, onClick = { onOpenMtproto(item) })
                        }
                    }
                }
            }
        }

        item(key = "custom-proxy-card") {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .alpha(if (isLocked) 0.6f else 1f)
                    .clip(RoundedCornerShape(12.dp))
                    .background(colors.surface)
                    .border(1.dp, colors.border, RoundedCornerShape(12.dp))
                    .padding(horizontal = 12.dp, vertical = 8.dp)
            ) {
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                    Text(strings.useCustomConfigs, fontFamily = font, fontSize = 13.5.sp, color = colors.primaryText, modifier = Modifier.weight(1f))
                    Switch(
                        checked = customProxyEnabled,
                        onCheckedChange = onToggleCustomProxy,
                        enabled = !isLocked,
                        colors = SwitchDefaults.colors(
                            checkedThumbColor = Color.White,
                            checkedTrackColor = colors.statusOk,
                            uncheckedThumbColor = Color.White,
                            uncheckedTrackColor = colors.border
                        )
                    )
                }
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                    Text(strings.autoSwitchConfigs, fontFamily = font, fontSize = 13.sp, color = colors.primaryText, modifier = Modifier.weight(1f))
                    Switch(
                        checked = autoSwitchEnabled,
                        onCheckedChange = onToggleAutoSwitch,
                        enabled = !isLocked,
                        colors = SwitchDefaults.colors(
                            checkedThumbColor = Color.White,
                            checkedTrackColor = colors.accent,
                            uncheckedThumbColor = Color.White,
                            uncheckedTrackColor = colors.border
                        )
                    )
                }
                Text(strings.autoSwitchHint, fontFamily = font, fontSize = 11.sp, color = colors.secondaryText)
            }
        }

        item(key = "config-actions") {
            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    ActionPillButton(strings.addPasteConfig, onClick = onOpenPasteModal, accent = true, modifier = Modifier.weight(1f))
                    ActionPillButton(strings.importConfigFile, onClick = onImportFile, modifier = Modifier.weight(1f))
                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(10.dp))
                            .background(colors.surface)
                            .border(1.dp, colors.border, RoundedCornerShape(10.dp))
                            .padding(horizontal = 8.dp, vertical = 7.dp)
                    ) {
                        Text(
                            text = "${configs.size} / ${BeshkanStore.MAX_STORED_CONFIGS}",
                            fontFamily = FontFamily.Monospace,
                            fontWeight = FontWeight.Bold,
                            fontSize = 10.5.sp,
                            color = colors.accent
                        )
                    }
                }

                if (configs.isNotEmpty()) {
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth()) {
                        ActionPillButton(
                            label = if (isPingingAll) strings.stopPingBtn else strings.pingAndSortBtn,
                            onClick = { if (isPingingAll) onCancelPing() else onPingAndSort() },
                            accent = !isPingingAll,
                            modifier = Modifier.weight(1f)
                        )
                        if (hasFailedConfigs && !isLocked && !isPingingAll) {
                            ActionPillButton(strings.removeFailedBtn, onClick = onRemoveFailed)
                        }
                        if (!isLocked && !isPingingAll) {
                            ActionPillButton(strings.clearAll, onClick = onClearAll)
                        }
                    }

                    if (isPingingAll && pingTotal > 0) {
                        val frac = (pingCompleted.toFloat() / pingTotal.toFloat()).coerceIn(0f, 1f)
                        Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                            LinearProgressIndicator(
                                progress = { frac },
                                color = colors.accent,
                                modifier = Modifier.fillMaxWidth()
                            )
                            Text(
                                text = "${strings.pingingProgress}: $pingCompleted / $pingTotal",
                                fontFamily = font,
                                fontSize = 11.sp,
                                color = colors.accent
                            )
                        }
                    }

                    OutlinedTextField(
                        value = searchQuery,
                        onValueChange = { searchQuery = it },
                        singleLine = true,
                        shape = RoundedCornerShape(10.dp),
                        placeholder = {
                            Text(strings.searchConfigs, fontFamily = font, fontSize = 12.sp, color = colors.secondaryText)
                        },
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedTextColor = colors.primaryText,
                            unfocusedTextColor = colors.primaryText,
                            focusedBorderColor = colors.accent,
                            unfocusedBorderColor = colors.border,
                            focusedContainerColor = colors.surface,
                            unfocusedContainerColor = colors.surface
                        ),
                        modifier = Modifier.fillMaxWidth()
                    )
                }

                if (statusText.isNotBlank()) {
                    Text(
                        text = statusText,
                        fontFamily = font,
                        fontSize = 12.sp,
                        color = if (statusIsError) colors.statusFail else colors.statusOk
                    )
                }
            }
        }

        if (configs.isEmpty()) {
            item(key = "empty-configs") {
                Box(
                    contentAlignment = Alignment.Center,
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(12.dp))
                        .background(colors.surface)
                        .border(1.dp, colors.border, RoundedCornerShape(12.dp))
                        .padding(20.dp)
                ) {
                    Text(strings.noConfigsAdded, fontFamily = font, fontSize = 13.sp, color = colors.secondaryText)
                }
            }
        } else {
            items(filteredConfigs, key = { it.id }) { cfg ->
                val isActive = cfg.id == activeProxyId
                val isTesting = testingIds.contains(cfg.id)
                val testRes = testResults[cfg.id]
                val pingMs = cfg.pingMs
                val pingBadgeText = when {
                    pingMs == null -> null
                    pingMs < 0L -> strings.pingTimeout
                    else -> "${pingMs}ms"
                }
                val pingBadgeColor = when {
                    pingMs == null -> colors.secondaryText
                    pingMs < 0L -> colors.statusFail
                    pingMs < 180L -> colors.statusOk
                    pingMs < 400L -> colors.statusWarn
                    else -> Color(0xFFEA580C)
                }

                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(colors.surface)
                        .border(
                            width = if (isActive) 1.8.dp else 1.dp,
                            color = if (isActive) colors.accent else colors.border,
                            shape = RoundedCornerShape(10.dp)
                        )
                        .clickable(enabled = !isLocked) { onSelectActive(cfg.id) }
                        .padding(horizontal = 12.dp, vertical = 10.dp)
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                        Column(modifier = Modifier.weight(1f)) {
                            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                                Text(
                                    text = cfg.name,
                                    fontFamily = FontFamily.SansSerif,
                                    fontWeight = FontWeight.SemiBold,
                                    fontSize = 13.5.sp,
                                    color = colors.primaryText,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                    modifier = Modifier.weight(1f, fill = false)
                                )
                                Box(
                                    modifier = Modifier
                                        .clip(RoundedCornerShape(5.dp))
                                        .background(colors.accent.copy(alpha = 0.14f))
                                        .padding(horizontal = 6.dp, vertical = 1.dp)
                                ) {
                                    Text(cfg.protocolLabel, fontSize = 9.5.sp, color = colors.accent, fontWeight = FontWeight.Bold)
                                }
                                if (pingBadgeText != null) {
                                    Box(
                                        modifier = Modifier
                                            .clip(RoundedCornerShape(5.dp))
                                            .background(pingBadgeColor.copy(alpha = 0.16f))
                                            .padding(horizontal = 6.dp, vertical = 1.dp)
                                    ) {
                                        Text(
                                            text = pingBadgeText,
                                            fontFamily = FontFamily.Monospace,
                                            fontSize = 9.5.sp,
                                            color = pingBadgeColor,
                                            fontWeight = FontWeight.Bold
                                        )
                                    }
                                }
                                if (isActive) {
                                    Box(
                                        modifier = Modifier
                                            .clip(RoundedCornerShape(5.dp))
                                            .background(colors.statusOk.copy(alpha = 0.16f))
                                            .padding(horizontal = 6.dp, vertical = 1.dp)
                                    ) {
                                        Text(strings.activeBadge, fontFamily = font, fontSize = 9.5.sp, color = colors.statusOk)
                                    }
                                }
                            }
                            if (isTesting) {
                                Text(strings.testingConfig, fontFamily = font, fontSize = 11.sp, color = colors.statusWarn)
                            } else if (testRes != null) {
                                Text(
                                    text = testRes.second,
                                    fontFamily = FontFamily.SansSerif,
                                    fontSize = 11.sp,
                                    color = if (testRes.first) colors.statusOk else colors.statusFail,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                        }
                        Spacer(Modifier.width(6.dp))
                        ActionPillButton(strings.testBtn, onClick = { if (!isTesting) onTestConfig(cfg) })
                        if (!isLocked) {
                            Spacer(Modifier.width(6.dp))
                            Box(
                                modifier = Modifier
                                    .clip(RoundedCornerShape(6.dp))
                                    .background(colors.statusFail.copy(alpha = 0.14f))
                                    .clickable { onDeleteConfig(cfg.id) }
                                    .padding(horizontal = 8.dp, vertical = 6.dp)
                            ) {
                                Text(strings.delete, fontFamily = font, fontSize = 11.sp, color = colors.statusFail)
                            }
                        }
                    }
                }
            }
        }

        item(key = "bottom-pad") { Spacer(Modifier.height(14.dp)) }
    }
}

@Composable
fun AddConfigModalOverlay(
    strings: BeshkanStrings,
    onAddText: (String) -> Unit,
    onDismiss: () -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    var text by remember { mutableStateOf("") }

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
                .clip(RoundedCornerShape(14.dp))
                .background(colors.mainBg)
                .border(1.dp, colors.border, RoundedCornerShape(14.dp))
                .clickable(enabled = false) {}
                .padding(16.dp)
        ) {
            Text(strings.addPasteConfig, fontFamily = font, fontWeight = FontWeight.Bold, fontSize = 16.sp, color = colors.accent)
            Spacer(Modifier.height(8.dp))
            OutlinedTextField(
                value = text,
                onValueChange = { text = it },
                minLines = 5,
                maxLines = 9,
                shape = RoundedCornerShape(10.dp),
                placeholder = { Text(strings.pasteConfigHint, fontFamily = font, fontSize = 11.5.sp, color = colors.secondaryText) },
                colors = OutlinedTextFieldDefaults.colors(
                    focusedTextColor = colors.primaryText,
                    unfocusedTextColor = colors.primaryText,
                    focusedBorderColor = colors.accent,
                    unfocusedBorderColor = colors.border,
                    focusedContainerColor = colors.surface,
                    unfocusedContainerColor = colors.surface
                ),
                modifier = Modifier.fillMaxWidth()
            )
            Spacer(Modifier.height(10.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                ActionPillButton(strings.cancel, onClick = onDismiss, modifier = Modifier.weight(1f))
                ActionPillButton(
                    label = strings.save,
                    accent = true,
                    onClick = {
                        if (text.isNotBlank()) {
                            onAddText(text)
                            onDismiss()
                        }
                    },
                    modifier = Modifier.weight(1f)
                )
            }
        }
    }
}