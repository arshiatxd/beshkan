package com.beshkan.app.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.beshkan.app.BuildConfig
import com.beshkan.app.engine.UpdateInfo
import com.beshkan.app.model.AppSettings
import com.beshkan.app.model.NetworkProfileMode
import com.beshkan.app.model.ThemeMode
import com.beshkan.app.model.ThemePalette
import com.beshkan.app.model.ThemePreset
import com.beshkan.app.ui.BeshkanStrings
import com.beshkan.app.ui.components.ActionPillButton
import com.beshkan.app.ui.components.ColorWheelPicker
import com.beshkan.app.ui.theme.LocalBeshkanColors
import com.beshkan.app.ui.theme.LocalBeshkanFont
import kotlin.math.abs
import kotlin.math.roundToInt

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun SettingsScreen(
    strings: BeshkanStrings,
    settings: AppSettings,
    statusBanner: String,
    isLocked: Boolean = false,
    onUpdateSettings: (AppSettings) -> Unit,
    onOpenSync: () -> Unit,
    onOpenPrivacy: () -> Unit,
    onOpenLog: () -> Unit,
    onCopyDiagnostics: () -> Unit,
    onCheckUpdate: () -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    var activeColorSlot by remember { mutableIntStateOf(0) }

    val activeHex = when (activeColorSlot) {
        0 -> settings.titleBarHex
        1 -> settings.mainBackgroundHex
        2 -> settings.sidebarHex
        3 -> settings.controlSurfaceHex
        4 -> settings.accentTextHex
        else -> settings.handSkinHex
    }
    val activeColor = ThemePalette.parseHex(activeHex) ?: Color(0xFF0054E3)

    fun applyPreset(preset: ThemePreset) {
        val p = preset.palette
        onUpdateSettings(
            settings.copy(
                themeMode = preset.mode,
                titleBarHex = ThemePalette.toHex(p.titleBar),
                mainBackgroundHex = ThemePalette.toHex(p.mainBackground),
                sidebarHex = ThemePalette.toHex(p.sidebar),
                controlSurfaceHex = ThemePalette.toHex(p.controlSurface),
                accentTextHex = ThemePalette.toHex(p.accentText)
            )
        )
    }

    Column(
        verticalArrangement = Arrangement.spacedBy(12.dp),
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 14.dp, vertical = 12.dp)
    ) {
        if (statusBanner.isNotBlank()) {
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(8.dp))
                    .background(colors.accent.copy(alpha = 0.14f))
                    .border(1.dp, colors.accent, RoundedCornerShape(8.dp))
                    .padding(horizontal = 12.dp, vertical = 8.dp)
            ) {
                Text(statusBanner, fontFamily = font, fontSize = 12.sp, color = colors.accent)
            }
        }

        SettingsCard(strings.themeSection) {
            Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth()) {
                OptionChip(strings.lightMode, settings.themeMode == ThemeMode.LIGHT, { applyPreset(ThemePalette.presets[0]) }, Modifier.weight(1f))
                OptionChip(strings.darkMode, settings.themeMode == ThemeMode.DARK, { applyPreset(ThemePalette.presets[1]) }, Modifier.weight(1f))
                OptionChip(strings.customMode, settings.themeMode == ThemeMode.CUSTOM, { onUpdateSettings(settings.copy(themeMode = ThemeMode.CUSTOM)) }, Modifier.weight(1f))
                ActionPillButton(strings.resetTheme, { applyPreset(ThemePalette.presets[0]) })
            }
            Spacer(Modifier.height(10.dp))
            Row(
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                modifier = Modifier.horizontalScroll(rememberScrollState())
            ) {
                for (preset in ThemePalette.presets) {
                    val label = if (strings.isEn) preset.nameEn else preset.nameFa
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        modifier = Modifier
                            .clip(RoundedCornerShape(16.dp))
                            .background(colors.mainBg)
                            .border(1.dp, colors.border, RoundedCornerShape(16.dp))
                            .clickable { applyPreset(preset) }
                            .padding(horizontal = 10.dp, vertical = 6.dp)
                    ) {
                        Box(Modifier.size(10.dp).clip(CircleShape).background(preset.palette.titleBar))
                        Spacer(Modifier.width(3.dp))
                        Box(Modifier.size(10.dp).clip(CircleShape).background(preset.palette.mainBackground).border(0.5.dp, Color.Gray, CircleShape))
                        Spacer(Modifier.width(6.dp))
                        Text(label, fontFamily = font, fontSize = 11.5.sp, color = colors.primaryText)
                    }
                }
            }
        }

        SettingsCard(strings.paletteSection) {
            val slotLabels = listOf(
                strings.chipTitleBar,
                strings.chipMainBg,
                strings.chipSidebar,
                strings.chipSurface,
                strings.chipAccent,
                strings.chipHand
            )
            FlowRow(
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                slotLabels.forEachIndexed { idx, lbl ->
                    OptionChip(lbl, activeColorSlot == idx, { activeColorSlot = idx })
                }
            }
            Spacer(Modifier.height(10.dp))
            ColorWheelPicker(
                selectedColor = activeColor,
                onColorChanged = { c ->
                    val hex = ThemePalette.toHex(c)
                    val next = when (activeColorSlot) {
                        0 -> settings.copy(themeMode = ThemeMode.CUSTOM, titleBarHex = hex)
                        1 -> settings.copy(themeMode = ThemeMode.CUSTOM, mainBackgroundHex = hex)
                        2 -> settings.copy(themeMode = ThemeMode.CUSTOM, sidebarHex = hex)
                        3 -> settings.copy(themeMode = ThemeMode.CUSTOM, controlSurfaceHex = hex)
                        4 -> settings.copy(themeMode = ThemeMode.CUSTOM, accentTextHex = hex)
                        else -> settings.copy(handSkinHex = hex)
                    }
                    onUpdateSettings(next)
                }
            )
            Spacer(Modifier.height(10.dp))
            FlowRow(
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                for ((fa, en, hex) in ThemePalette.skinTonePresets) {
                    val col = ThemePalette.parseHex(hex) ?: Color.White
                    val active = settings.handSkinHex.equals(hex, ignoreCase = true)
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        modifier = Modifier
                            .clip(RoundedCornerShape(14.dp))
                            .background(colors.mainBg)
                            .border(if (active) 1.5.dp else 1.dp, if (active) colors.accent else colors.border, RoundedCornerShape(14.dp))
                            .clickable { onUpdateSettings(settings.copy(handSkinHex = hex)) }
                            .padding(horizontal = 8.dp, vertical = 4.dp)
                    ) {
                        Box(Modifier.size(12.dp).clip(CircleShape).background(col).border(0.6.dp, Color.Gray, CircleShape))
                        Spacer(Modifier.width(5.dp))
                        Text(if (strings.isEn) en else fa, fontFamily = font, fontSize = 11.sp, color = colors.primaryText)
                    }
                }
            }
        }

        SettingsCard(strings.langFontSection) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(strings.languageLabel, fontFamily = font, fontSize = 13.sp, color = colors.secondaryText)
                OptionChip("فارسی (RTL)", settings.language == "fa", { onUpdateSettings(settings.copy(language = "fa")) })
                OptionChip("English (LTR)", settings.language == "en", { onUpdateSettings(settings.copy(language = "en")) })
            }
            Spacer(Modifier.height(10.dp))
            Text(strings.fontFamilyLabel, fontFamily = font, fontSize = 12.5.sp, color = colors.secondaryText)
            Spacer(Modifier.height(6.dp))
            val fontOptions = listOf(
                "" to strings.fontAuto,
                "Lalezar" to strings.fontLalezar,
                "Sans-Serif" to strings.fontSans,
                "Serif" to strings.fontSerif,
                "Monospace" to strings.fontMono
            )
            FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                for ((key, lbl) in fontOptions) {
                    OptionChip(lbl, settings.fontFamilyName.equals(key, ignoreCase = true), { onUpdateSettings(settings.copy(fontFamilyName = key)) })
                }
            }
            Spacer(Modifier.height(10.dp))
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                Text(strings.fontSizeLabel, fontFamily = font, fontSize = 12.5.sp, color = colors.secondaryText)
                val presets = listOf(0.90f to strings.fontSmall, 1.00f to strings.fontNormal, 1.10f to strings.fontLarge, 1.20f to strings.fontXl)
                for ((scale, lbl) in presets) {
                    OptionChip(lbl, abs(settings.fontScale - scale) < 0.01f, { onUpdateSettings(settings.copy(fontScale = scale)) })
                }
            }
            Spacer(Modifier.height(8.dp))
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                ActionPillButton("−", {
                    val next = ((settings.fontScale - 0.05f) * 20f).roundToInt() / 20f
                    onUpdateSettings(settings.copy(fontScale = next.coerceIn(0.80f, 1.35f)))
                })
                Slider(
                    value = settings.fontScale.coerceIn(0.80f, 1.35f),
                    onValueChange = {
                        val snapped = (it * 20f).roundToInt() / 20f
                        onUpdateSettings(settings.copy(fontScale = snapped.coerceIn(0.80f, 1.35f)))
                    },
                    valueRange = 0.80f..1.35f,
                    colors = SliderDefaults.colors(thumbColor = colors.accent, activeTrackColor = colors.accent),
                    modifier = Modifier.weight(1f)
                )
                ActionPillButton("+", {
                    val next = ((settings.fontScale + 0.05f) * 20f).roundToInt() / 20f
                    onUpdateSettings(settings.copy(fontScale = next.coerceIn(0.80f, 1.35f)))
                })
                Box(
                    modifier = Modifier
                        .clip(RoundedCornerShape(8.dp))
                        .background(colors.mainBg)
                        .border(1.dp, colors.border, RoundedCornerShape(8.dp))
                        .padding(horizontal = 8.dp, vertical = 4.dp)
                ) {
                    Text("${(settings.fontScale * 100f).roundToInt()}%", fontSize = 11.sp, color = colors.accent, fontFamily = FontFamily.Monospace)
                }
            }
            Spacer(Modifier.height(8.dp))
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(8.dp))
                    .background(colors.mainBg)
                    .border(1.dp, colors.border, RoundedCornerShape(8.dp))
                    .padding(horizontal = 10.dp, vertical = 8.dp)
            ) {
                Text(strings.fontPreview, fontFamily = font, fontSize = 13.sp, color = colors.primaryText)
            }
            Spacer(Modifier.height(6.dp))
            ActionPillButton(strings.resetFont, { onUpdateSettings(settings.copy(fontFamilyName = "", fontScale = 1.0f)) })
        }

        SettingsCard(strings.networkSection) {
            if (isLocked) {
                Text(strings.lockedWhileConnected, fontFamily = font, fontSize = 11.5.sp, color = colors.statusWarn)
                Spacer(Modifier.height(6.dp))
            }
            Column(modifier = Modifier.alpha(if (isLocked) 0.55f else 1f)) {
                FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    OptionChip(strings.netAuto, settings.networkProfileMode == NetworkProfileMode.AUTO, { if (!isLocked) onUpdateSettings(settings.copy(networkProfileMode = NetworkProfileMode.AUTO)) })
                    OptionChip(strings.netCellular, settings.networkProfileMode == NetworkProfileMode.CELLULAR, { if (!isLocked) onUpdateSettings(settings.copy(networkProfileMode = NetworkProfileMode.CELLULAR)) })
                    OptionChip(strings.netWifi, settings.networkProfileMode == NetworkProfileMode.HOME_WIFI, { if (!isLocked) onUpdateSettings(settings.copy(networkProfileMode = NetworkProfileMode.HOME_WIFI)) })
                }
                Spacer(Modifier.height(8.dp))
                ToggleSettingRow(strings.includeBrowsers, settings.includeBrowsers, enabled = !isLocked) {
                    onUpdateSettings(settings.copy(includeBrowsers = it))
                }
                ToggleSettingRow(strings.allAppsMode, settings.allAppsMode, enabled = !isLocked) {
                    onUpdateSettings(settings.copy(allAppsMode = it))
                }
            }
            ToggleSettingRow(strings.soundEnabled, settings.soundEnabled, enabled = true) {
                onUpdateSettings(settings.copy(soundEnabled = it))
            }
        }

        SettingsCard(strings.syncSection) {
            ActionPillButton(strings.syncBtn, onClick = onOpenSync, accent = true, modifier = Modifier.fillMaxWidth())
        }

        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
            ActionPillButton(strings.privacyBtn, onClick = onOpenPrivacy, modifier = Modifier.weight(1f))
            ActionPillButton(strings.checkUpdateBtn, onClick = onCheckUpdate, modifier = Modifier.weight(1f))
        }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
            ActionPillButton(strings.viewLogBtn, onClick = onOpenLog, accent = true, modifier = Modifier.weight(1f))
            ActionPillButton(strings.diagnosticsBtn, onClick = onCopyDiagnostics, modifier = Modifier.weight(1f))
        }

        Text(
            text = "Beshkan v${BuildConfig.VERSION_NAME} \u2022 \u00A9 arshiatxd",
            fontFamily = FontFamily.SansSerif,
            fontSize = 11.5.sp,
            color = colors.secondaryText,
            modifier = Modifier.align(Alignment.CenterHorizontally)
        )
        Spacer(Modifier.height(10.dp))
    }
}

@Composable
private fun SettingsCard(title: String, content: @Composable () -> Unit) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(12.dp))
            .background(colors.surface)
            .border(1.dp, colors.border, RoundedCornerShape(12.dp))
            .padding(14.dp)
    ) {
        Text(
            text = title,
            fontFamily = font,
            fontWeight = FontWeight.Bold,
            fontSize = 14.5.sp,
            color = colors.accent
        )
        Spacer(Modifier.height(8.dp))
        content()
    }
}

@Composable
private fun OptionChip(label: String, selected: Boolean, onClick: () -> Unit, modifier: Modifier = Modifier) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    Box(
        contentAlignment = Alignment.Center,
        modifier = modifier
            .clip(RoundedCornerShape(8.dp))
            .background(if (selected) colors.navSelectedBg else colors.mainBg)
            .border(if (selected) 1.5.dp else 1.dp, if (selected) colors.accent else colors.border, RoundedCornerShape(8.dp))
            .clickable(onClick = onClick)
            .padding(horizontal = 10.dp, vertical = 6.dp)
    ) {
        Text(
            text = label,
            fontFamily = font,
            fontSize = 11.5.sp,
            color = if (selected) colors.accent else colors.primaryText
        )
    }
}

@Composable
private fun ToggleSettingRow(
    label: String,
    checked: Boolean,
    enabled: Boolean = true,
    onCheckedChange: (Boolean) -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    Row(
        verticalAlignment = Alignment.CenterVertically,
        modifier = Modifier
            .fillMaxWidth()
            .padding(vertical = 2.dp)
    ) {
        Text(label, fontFamily = font, fontSize = 13.sp, color = colors.primaryText, modifier = Modifier.weight(1f))
        Switch(
            checked = checked,
            onCheckedChange = onCheckedChange,
            enabled = enabled,
            colors = SwitchDefaults.colors(
                checkedThumbColor = Color.White,
                checkedTrackColor = colors.statusOk,
                uncheckedThumbColor = Color.White,
                uncheckedTrackColor = colors.border
            )
        )
    }
}

@Composable
fun LogViewerModalOverlay(
    strings: BeshkanStrings,
    logText: String,
    onCopy: () -> Unit,
    onDismiss: () -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    Box(
        contentAlignment = Alignment.Center,
        modifier = Modifier
            .fillMaxSize()
            .background(Color.Black.copy(alpha = 0.62f))
            .clickable(onClick = onDismiss)
            .padding(14.dp)
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .heightIn(max = 580.dp)
                .clip(RoundedCornerShape(16.dp))
                .background(colors.mainBg)
                .border(1.5.dp, colors.accent.copy(alpha = 0.55f), RoundedCornerShape(16.dp))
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
                    text = strings.logModalTitle,
                    fontFamily = font,
                    fontWeight = FontWeight.Bold,
                    fontSize = 15.5.sp,
                    color = colors.titleBarText,
                    modifier = Modifier.weight(1f)
                )
            }
            Column(modifier = Modifier.padding(14.dp)) {
                CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .weight(1f, fill = false)
                            .heightIn(min = 180.dp, max = 420.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .background(colors.surface)
                            .border(1.dp, colors.border, RoundedCornerShape(10.dp))
                            .verticalScroll(rememberScrollState())
                            .horizontalScroll(rememberScrollState())
                            .padding(10.dp)
                    ) {
                        SelectionContainer {
                            Text(
                                text = logText,
                                fontFamily = FontFamily.Monospace,
                                fontSize = 10.5.sp,
                                lineHeight = 15.sp,
                                color = colors.primaryText
                            )
                        }
                    }
                }
                Spacer(Modifier.height(10.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                    ActionPillButton(strings.close, onClick = onDismiss, modifier = Modifier.weight(1f))
                    ActionPillButton(strings.diagnosticsBtn, onClick = onCopy, accent = true, modifier = Modifier.weight(1f))
                }
            }
        }
    }
}

@Composable
fun PrivacyModalOverlay(strings: BeshkanStrings, onDismiss: () -> Unit) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    Box(
        contentAlignment = Alignment.Center,
        modifier = Modifier
            .fillMaxSize()
            .background(Color.Black.copy(alpha = 0.58f))
            .clickable(onClick = onDismiss)
            .padding(20.dp)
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
            Text(strings.privacyTitle, fontFamily = font, fontWeight = FontWeight.Bold, fontSize = 16.sp, color = colors.accent)
            Spacer(Modifier.height(10.dp))
            for (b in strings.privacyBullets) {
                Text(b, fontFamily = font, fontSize = 12.5.sp, color = colors.primaryText)
                Spacer(Modifier.height(6.dp))
            }
            Spacer(Modifier.height(10.dp))
            ActionPillButton(strings.gotIt, onClick = onDismiss, accent = true, modifier = Modifier.fillMaxWidth())
        }
    }
}

@Composable
fun UpdateModalOverlay(
    strings: BeshkanStrings,
    info: UpdateInfo,
    downloading: Boolean,
    progress: Float,
    statusText: String,
    onInstall: () -> Unit,
    onLater: () -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    Box(
        contentAlignment = Alignment.Center,
        modifier = Modifier
            .fillMaxSize()
            .background(Color.Black.copy(alpha = 0.58f))
            .clickable(enabled = !downloading, onClick = onLater)
            .padding(20.dp)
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
            Text("${strings.updateAvailable}: v${info.version}", fontFamily = font, fontWeight = FontWeight.Bold, fontSize = 16.sp, color = colors.accent)
            if (info.notes.isNotBlank()) {
                Spacer(Modifier.height(8.dp))
                Text(info.notes, fontFamily = font, fontSize = 12.sp, color = colors.primaryText)
            }
            if (downloading) {
                Spacer(Modifier.height(12.dp))
                LinearProgressIndicator(progress = { progress }, color = colors.accent, modifier = Modifier.fillMaxWidth())
            }
            if (statusText.isNotBlank()) {
                Spacer(Modifier.height(8.dp))
                Text(statusText, fontFamily = font, fontSize = 12.sp, color = colors.secondaryText)
            }
            Spacer(Modifier.height(12.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                ActionPillButton(strings.later, onClick = onLater, modifier = Modifier.weight(1f))
                ActionPillButton(strings.installUpdate, onClick = onInstall, accent = true, modifier = Modifier.weight(1f))
            }
        }
    }
}