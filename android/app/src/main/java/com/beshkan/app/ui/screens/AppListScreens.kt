package com.beshkan.app.ui.screens

import android.graphics.drawable.Drawable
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
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.graphics.drawable.toBitmap
import com.beshkan.app.engine.DeviceAppScanner
import com.beshkan.app.model.InstalledAppInfo
import com.beshkan.app.model.ManagedAppEntry
import com.beshkan.app.ui.BeshkanStrings
import com.beshkan.app.ui.components.ActionPillButton
import com.beshkan.app.ui.components.CheckmarkIcon
import com.beshkan.app.ui.components.GamepadIcon
import com.beshkan.app.ui.components.GlobeIcon
import com.beshkan.app.ui.theme.LocalBeshkanColors
import com.beshkan.app.ui.theme.LocalBeshkanFont
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

@Composable
fun ManagedAppListScreen(
    strings: BeshkanStrings,
    isSocial: Boolean,
    entries: List<ManagedAppEntry>,
    selectedIds: Set<String>,
    scanStatus: String,
    isLocked: Boolean = false,
    onToggleSelect: (String, Boolean) -> Unit,
    onSelectAll: () -> Unit,
    onClearAll: () -> Unit,
    onScan: () -> Unit,
    onOpenAddModal: () -> Unit,
    onDeleteCustom: (String) -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    var query by remember { mutableStateOf("") }

    val filtered = remember(entries, query) {
        val q = query.trim().lowercase()
        if (q.isEmpty()) entries else entries.filter { e ->
            e.name.lowercase().contains(q) ||
                e.packageNames.any { it.lowercase().contains(q) } ||
                e.domains.any { it.lowercase().contains(q) }
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(horizontal = 14.dp, vertical = 10.dp)
    ) {
        if (isLocked) {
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
            Spacer(Modifier.height(8.dp))
        }

        OutlinedTextField(
            value = query,
            onValueChange = { query = it },
            singleLine = true,
            shape = RoundedCornerShape(10.dp),
            placeholder = {
                Text(
                    if (isSocial) strings.searchSocial else strings.searchGames,
                    fontFamily = font,
                    fontSize = 13.sp,
                    color = colors.secondaryText
                )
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

        Spacer(Modifier.height(8.dp))

        Row(
            horizontalArrangement = Arrangement.spacedBy(6.dp),
            modifier = Modifier
                .fillMaxWidth()
                .alpha(if (isLocked) 0.5f else 1f)
        ) {
            ActionPillButton(
                if (isSocial) strings.scanApps else strings.smartScan,
                onClick = { if (!isLocked) onScan() },
                accent = true,
                modifier = Modifier.weight(1f)
            )
            ActionPillButton(
                if (isSocial) strings.addApp else strings.addGame,
                onClick = { if (!isLocked) onOpenAddModal() },
                modifier = Modifier.weight(1f)
            )
        }
        Spacer(Modifier.height(6.dp))
        Row(
            horizontalArrangement = Arrangement.spacedBy(6.dp),
            modifier = Modifier
                .fillMaxWidth()
                .alpha(if (isLocked) 0.5f else 1f)
        ) {
            ActionPillButton(strings.selectAll, onClick = { if (!isLocked) onSelectAll() }, modifier = Modifier.weight(1f))
            ActionPillButton(strings.clearAll, onClick = { if (!isLocked) onClearAll() }, modifier = Modifier.weight(1f))
        }

        if (scanStatus.isNotBlank()) {
            Spacer(Modifier.height(6.dp))
            Text(scanStatus, fontFamily = font, fontSize = 12.sp, color = colors.accent)
        }

        Spacer(Modifier.height(8.dp))

        LazyColumn(
            verticalArrangement = Arrangement.spacedBy(6.dp),
            modifier = Modifier.fillMaxSize()
        ) {
            items(filtered, key = { it.id }) { entry ->
                val isSelected = selectedIds.contains(entry.id)
                AppEntryCard(
                    strings = strings,
                    entry = entry,
                    isSelected = isSelected,
                    isLocked = isLocked,
                    onToggle = { if (!isLocked) onToggleSelect(entry.id, !isSelected) },
                    onDelete = if (entry.isCustom && !isLocked) { { onDeleteCustom(entry.id) } } else null
                )
            }
            item { Spacer(Modifier.height(12.dp)) }
        }
    }
}

@Composable
private fun AppEntryCard(
    strings: BeshkanStrings,
    entry: ManagedAppEntry,
    isSelected: Boolean,
    isLocked: Boolean,
    onToggle: () -> Unit,
    onDelete: (() -> Unit)?
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    val pkgToIcon = if (entry.isInstalled) entry.packageNames.firstOrNull() else null

    Row(
        verticalAlignment = Alignment.CenterVertically,
        modifier = Modifier
            .fillMaxWidth()
            .alpha(if (isLocked) 0.72f else 1f)
            .clip(RoundedCornerShape(10.dp))
            .background(if (isSelected) colors.statusOk.copy(alpha = 0.08f) else colors.surface)
            .border(
                width = if (isSelected) 1.5.dp else 1.dp,
                color = if (isSelected) colors.statusOk else colors.border,
                shape = RoundedCornerShape(10.dp)
            )
            .clickable(enabled = !isLocked, onClick = onToggle)
            .padding(horizontal = 12.dp, vertical = 10.dp)
    ) {
        if (pkgToIcon != null) {
            AppPackageIcon(pkgToIcon, entry.isSocial)
        } else {
            Box(
                contentAlignment = Alignment.Center,
                modifier = Modifier
                    .size(38.dp)
                    .clip(RoundedCornerShape(8.dp))
                    .background(colors.mainBg)
            ) {
                if (entry.isSocial) GlobeIcon(colors.accent, 20.dp) else GamepadIcon(colors.accent, 20.dp)
            }
        }

        Spacer(Modifier.width(10.dp))

        Column(modifier = Modifier.weight(1f)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                Text(
                    text = entry.name,
                    fontFamily = FontFamily.SansSerif,
                    fontWeight = FontWeight.SemiBold,
                    fontSize = 14.sp,
                    color = colors.primaryText,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f, fill = false)
                )
                if (entry.isInstalled) {
                    BadgeChip(strings.installed, colors.statusOk)
                } else if (entry.isCustom) {
                    BadgeChip(strings.custom, colors.accent)
                }
                if (entry.detectedGameEngine.isNotBlank()) {
                    BadgeChip(entry.detectedGameEngine, colors.statusWarn)
                }
            }
            val sub = when {
                entry.domains.isNotEmpty() -> entry.domains.take(2).joinToString(", ")
                entry.packageNames.isNotEmpty() -> entry.packageNames.first()
                else -> ""
            }
            if (sub.isNotBlank()) {
                Text(
                    text = sub,
                    fontFamily = FontFamily.Monospace,
                    fontSize = 10.5.sp,
                    color = colors.secondaryText,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }
        }

        if (onDelete != null) {
            Spacer(Modifier.width(6.dp))
            Box(
                modifier = Modifier
                    .clip(RoundedCornerShape(6.dp))
                    .background(colors.statusFail.copy(alpha = 0.14f))
                    .clickable(onClick = onDelete)
                    .padding(horizontal = 8.dp, vertical = 4.dp)
            ) {
                Text(strings.delete, fontFamily = font, fontSize = 11.sp, color = colors.statusFail)
            }
        }

        Spacer(Modifier.width(8.dp))
        CheckBoxCircle(checked = isSelected)
    }
}

@Composable
private fun BadgeChip(text: String, color: Color) {
    Box(
        modifier = Modifier
            .clip(RoundedCornerShape(6.dp))
            .background(color.copy(alpha = 0.16f))
            .padding(horizontal = 6.dp, vertical = 1.dp)
    ) {
        Text(text, fontSize = 9.5.sp, color = color, fontWeight = FontWeight.Medium)
    }
}

@Composable
private fun CheckBoxCircle(checked: Boolean) {
    val colors = LocalBeshkanColors.current
    Box(
        contentAlignment = Alignment.Center,
        modifier = Modifier
            .size(22.dp)
            .clip(RoundedCornerShape(6.dp))
            .background(if (checked) colors.statusOk.copy(alpha = 0.18f) else colors.mainBg)
            .border(1.5.dp, if (checked) colors.statusOk else colors.border, RoundedCornerShape(6.dp))
    ) {
        if (checked) CheckmarkIcon(colors.statusOk, 14.dp)
    }
}

@Composable
fun AppPackageIcon(packageName: String, isSocial: Boolean) {
    val context = LocalContext.current
    val colors = LocalBeshkanColors.current
    var drawable by remember(packageName) { mutableStateOf<Drawable?>(null) }

    LaunchedEffect(packageName) {
        drawable = withContext(Dispatchers.IO) {
            try {
                context.packageManager.getApplicationIcon(packageName)
            } catch (_: Exception) {
                null
            }
        }
    }

    val d = drawable
    if (d != null) {
        val bmp = remember(d) { d.toBitmap(72, 72).asImageBitmap() }
        Image(
            bitmap = bmp,
            contentDescription = packageName,
            modifier = Modifier
                .size(38.dp)
                .clip(RoundedCornerShape(8.dp))
        )
    } else {
        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier
                .size(38.dp)
                .clip(RoundedCornerShape(8.dp))
                .background(colors.mainBg)
        ) {
            if (isSocial) GlobeIcon(colors.accent, 20.dp) else GamepadIcon(colors.accent, 20.dp)
        }
    }
}

@Composable
fun QuickSelectOverlay(
    strings: BeshkanStrings,
    title: String,
    entries: List<ManagedAppEntry>,
    selectedIds: Set<String>,
    onToggleSelect: (String, Boolean) -> Unit,
    onSelectAll: () -> Unit,
    onClearAll: () -> Unit,
    onDismiss: () -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    var query by remember { mutableStateOf("") }
    val filtered = remember(entries, query) {
        val q = query.trim().lowercase()
        if (q.isEmpty()) entries else entries.filter {
            it.name.lowercase().contains(q) || it.domains.any { d -> d.lowercase().contains(q) }
        }
    }
    val selectedCount = entries.count { selectedIds.contains(it.id) }

    Box(
        contentAlignment = Alignment.Center,
        modifier = Modifier
            .fillMaxSize()
            .background(Color.Black.copy(alpha = 0.58f))
            .clickable(onClick = onDismiss)
            .padding(16.dp)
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
                    text = title,
                    fontFamily = font,
                    fontWeight = FontWeight.Bold,
                    fontSize = 16.sp,
                    color = colors.titleBarText,
                    modifier = Modifier.weight(1f)
                )
                Box(
                    modifier = Modifier
                        .clip(RoundedCornerShape(12.dp))
                        .background(colors.titleBarText.copy(alpha = 0.2f))
                        .padding(horizontal = 9.dp, vertical = 3.dp)
                ) {
                    Text(
                        text = "$selectedCount / ${entries.size}",
                        fontFamily = FontFamily.SansSerif,
                        fontWeight = FontWeight.Bold,
                        fontSize = 11.5.sp,
                        color = colors.titleBarText
                    )
                }
            }

            Column(modifier = Modifier.padding(14.dp)) {
                OutlinedTextField(
                    value = query,
                    onValueChange = { query = it },
                    singleLine = true,
                    shape = RoundedCornerShape(10.dp),
                    placeholder = { Text(strings.searchSocial, fontFamily = font, fontSize = 12.sp, color = colors.secondaryText) },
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
                Spacer(Modifier.height(8.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                    ActionPillButton(strings.selectAll, onClick = onSelectAll, modifier = Modifier.weight(1f))
                    ActionPillButton(strings.clearAll, onClick = onClearAll, modifier = Modifier.weight(1f))
                }
                Spacer(Modifier.height(8.dp))
                LazyColumn(
                    verticalArrangement = Arrangement.spacedBy(6.dp),
                    modifier = Modifier.weight(1f, fill = false)
                ) {
                    items(filtered, key = { it.id }) { e ->
                        val checked = selectedIds.contains(e.id)
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(10.dp))
                                .background(if (checked) colors.statusOk.copy(alpha = 0.10f) else colors.surface)
                                .border(
                                    width = if (checked) 1.4.dp else 1.dp,
                                    color = if (checked) colors.statusOk else colors.border,
                                    shape = RoundedCornerShape(10.dp)
                                )
                                .clickable { onToggleSelect(e.id, !checked) }
                                .padding(horizontal = 12.dp, vertical = 10.dp)
                        ) {
                            Column(modifier = Modifier.weight(1f)) {
                                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                                    Text(
                                        text = e.name,
                                        fontFamily = FontFamily.SansSerif,
                                        fontWeight = if (checked) FontWeight.SemiBold else FontWeight.Normal,
                                        fontSize = 13.5.sp,
                                        color = colors.primaryText,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis,
                                        modifier = Modifier.weight(1f, fill = false)
                                    )
                                    if (e.isInstalled) {
                                        BadgeChip(strings.installed, colors.statusOk)
                                    } else if (e.isCustom) {
                                        BadgeChip(strings.custom, colors.accent)
                                    }
                                }
                                if (e.domains.isNotEmpty()) {
                                    Text(
                                        text = e.domains.take(2).joinToString(", "),
                                        fontFamily = FontFamily.Monospace,
                                        fontSize = 10.sp,
                                        color = colors.secondaryText,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                }
                            }
                            Spacer(Modifier.width(8.dp))
                            CheckBoxCircle(checked)
                        }
                    }
                }
                Spacer(Modifier.height(10.dp))
                ActionPillButton(strings.done, onClick = onDismiss, accent = true, modifier = Modifier.fillMaxWidth())
            }
        }
    }
}

@Composable
fun AddAppModalOverlay(
    strings: BeshkanStrings,
    isSocial: Boolean,
    installedApps: List<InstalledAppInfo>,
    onSmartDetect: (String) -> Pair<String, List<String>>?,
    onAddInstalled: (InstalledAppInfo) -> Unit,
    onAddCustomDomain: (String, List<String>) -> Unit,
    onDismiss: () -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    var tab by remember { mutableIntStateOf(0) }
    var search by remember { mutableStateOf("") }
    var quickInput by remember { mutableStateOf("") }
    var nameInput by remember { mutableStateOf("") }
    var domainsInput by remember { mutableStateOf("") }
    var validationError by remember { mutableStateOf("") }

    val filteredApps = remember(installedApps, search) {
        val q = search.trim().lowercase()
        if (q.isEmpty()) installedApps else installedApps.filter {
            it.label.lowercase().contains(q) || it.packageName.lowercase().contains(q)
        }
    }

    Box(
        contentAlignment = Alignment.Center,
        modifier = Modifier
            .fillMaxSize()
            .background(Color.Black.copy(alpha = 0.58f))
            .clickable(onClick = onDismiss)
            .padding(16.dp)
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .heightIn(max = 580.dp)
                .clip(RoundedCornerShape(16.dp))
                .background(colors.mainBg)
                .border(1.5.dp, colors.accent.copy(alpha = 0.45f), RoundedCornerShape(16.dp))
                .clickable(enabled = false) {}
                .padding(14.dp)
        ) {
            Row(
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier.fillMaxWidth()
            ) {
                Text(
                    if (isSocial) strings.addApp else strings.addGame,
                    fontFamily = font,
                    fontWeight = FontWeight.Bold,
                    fontSize = 17.sp,
                    color = colors.primaryText
                )
                ActionPillButton(strings.close, onClick = onDismiss)
            }
            Spacer(Modifier.height(8.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                ActionPillButton(strings.pickInstalled, onClick = { tab = 0; validationError = "" }, accent = tab == 0, modifier = Modifier.weight(1f))
                ActionPillButton(strings.addByDomain, onClick = { tab = 1; validationError = "" }, accent = tab == 1, modifier = Modifier.weight(1f))
            }
            Spacer(Modifier.height(10.dp))

            if (tab == 0) {
                OutlinedTextField(
                    value = search,
                    onValueChange = { search = it },
                    singleLine = true,
                    shape = RoundedCornerShape(10.dp),
                    placeholder = { Text(strings.searchInstalled, fontFamily = font, fontSize = 12.sp, color = colors.secondaryText) },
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
                Spacer(Modifier.height(8.dp))
                if (filteredApps.isEmpty()) {
                    Text(strings.addModalEmpty, fontFamily = font, color = colors.secondaryText)
                } else {
                    LazyColumn(
                        verticalArrangement = Arrangement.spacedBy(5.dp),
                        modifier = Modifier.weight(1f, fill = false)
                    ) {
                        items(filteredApps, key = { it.packageName }) { app ->
                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clip(RoundedCornerShape(8.dp))
                                    .background(colors.surface)
                                    .border(1.dp, colors.border, RoundedCornerShape(8.dp))
                                    .clickable {
                                        onAddInstalled(app)
                                        onDismiss()
                                    }
                                    .padding(horizontal = 10.dp, vertical = 8.dp)
                            ) {
                                AppPackageIcon(app.packageName, isSocial)
                                Spacer(Modifier.width(10.dp))
                                Column(modifier = Modifier.weight(1f)) {
                                    Text(app.label, fontFamily = FontFamily.SansSerif, fontSize = 13.5.sp, color = colors.primaryText, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                    Text(app.packageName, fontFamily = FontFamily.Monospace, fontSize = 10.sp, color = colors.secondaryText, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                }
                                if (app.gameEngine.isNotBlank()) {
                                    BadgeChip(app.gameEngine, colors.statusWarn)
                                }
                            }
                        }
                    }
                }
            } else {
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                    OutlinedTextField(
                        value = quickInput,
                        onValueChange = { quickInput = it; validationError = "" },
                        singleLine = true,
                        shape = RoundedCornerShape(10.dp),
                        placeholder = { Text("chatgpt / example.com", fontSize = 12.sp, color = colors.secondaryText) },
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedTextColor = colors.primaryText,
                            unfocusedTextColor = colors.primaryText,
                            focusedBorderColor = colors.accent,
                            unfocusedBorderColor = colors.border,
                            focusedContainerColor = colors.surface,
                            unfocusedContainerColor = colors.surface
                        ),
                        modifier = Modifier.weight(1f)
                    )
                    ActionPillButton(strings.smartDetect, onClick = {
                        val detected = onSmartDetect(quickInput)
                        if (detected != null) {
                            nameInput = detected.first
                            domainsInput = detected.second.joinToString("\n")
                            validationError = ""
                        } else {
                            validationError = strings.invalidDomainErr
                        }
                    }, accent = true)
                }
                Spacer(Modifier.height(8.dp))
                OutlinedTextField(
                    value = nameInput,
                    onValueChange = { nameInput = it; validationError = "" },
                    singleLine = true,
                    shape = RoundedCornerShape(10.dp),
                    placeholder = { Text(strings.appNameHint, fontFamily = font, fontSize = 12.sp, color = colors.secondaryText) },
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
                Spacer(Modifier.height(8.dp))
                OutlinedTextField(
                    value = domainsInput,
                    onValueChange = { domainsInput = it; validationError = "" },
                    minLines = 3,
                    maxLines = 5,
                    shape = RoundedCornerShape(10.dp),
                    placeholder = { Text(strings.domainsHint, fontFamily = font, fontSize = 12.sp, color = colors.secondaryText) },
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
                if (validationError.isNotBlank()) {
                    Spacer(Modifier.height(6.dp))
                    Text(validationError, fontFamily = font, fontSize = 11.5.sp, color = colors.statusFail)
                }
                Spacer(Modifier.height(10.dp))
                ActionPillButton(
                    label = strings.save,
                    accent = true,
                    onClick = {
                        val rawDomains = domainsInput.split('\n', ',', ' ', ';')
                            .mapNotNull { DeviceAppScanner.normalizeDomain(it) }
                            .toMutableList()
                        var resolvedName = nameInput.trim()

                        if (rawDomains.isEmpty() && quickInput.isNotBlank()) {
                            val detected = onSmartDetect(quickInput)
                            if (detected != null) {
                                if (resolvedName.isBlank()) resolvedName = detected.first
                                rawDomains.addAll(detected.second.mapNotNull { DeviceAppScanner.normalizeDomain(it) })
                            }
                        }
                        if (rawDomains.isEmpty() && resolvedName.isNotBlank()) {
                            val detected = onSmartDetect(resolvedName)
                            if (detected != null) {
                                resolvedName = detected.first
                                rawDomains.addAll(detected.second.mapNotNull { DeviceAppScanner.normalizeDomain(it) })
                            }
                        }

                        val expanded = linkedSetOf<String>()
                        for (d in rawDomains) {
                            expanded.add(d)
                            if (d.startsWith("www.")) {
                                expanded.add(d.removePrefix("www."))
                            } else if (d.count { it == '.' } == 1) {
                                expanded.add("www.$d")
                            }
                        }

                        val finalDomains = expanded.toList()
                        val finalName = resolvedName.ifBlank {
                            finalDomains.firstOrNull()?.removePrefix("www.")?.substringBefore('.')
                                ?.replaceFirstChar { it.uppercase() }.orEmpty()
                        }

                        if (finalName.isNotBlank() && finalDomains.isNotEmpty()) {
                            onAddCustomDomain(finalName, finalDomains)
                            onDismiss()
                        } else {
                            validationError = strings.invalidDomainErr
                        }
                    },
                    modifier = Modifier.fillMaxWidth()
                )
            }
        }
    }
}