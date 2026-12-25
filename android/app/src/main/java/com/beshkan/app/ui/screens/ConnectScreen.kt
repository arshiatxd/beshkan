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
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.beshkan.app.BuildConfig
import com.beshkan.app.model.ConnectionPhase
import com.beshkan.app.model.ManagedAppEntry
import com.beshkan.app.model.TunnelUiState
import com.beshkan.app.ui.BeshkanStrings
import com.beshkan.app.ui.components.ChevronDownIcon
import com.beshkan.app.ui.components.DiscordIcon
import com.beshkan.app.ui.components.GamepadIcon
import com.beshkan.app.ui.components.GlobeIcon
import com.beshkan.app.ui.components.HandSnapButton
import com.beshkan.app.ui.theme.LocalBeshkanColors
import com.beshkan.app.ui.theme.LocalBeshkanFont

@Composable
fun ConnectScreen(
    strings: BeshkanStrings,
    uiState: TunnelUiState,
    discordEnabled: Boolean,
    selectedIspLabel: String,
    selectedGames: List<ManagedAppEntry>,
    selectedSocial: List<ManagedAppEntry>,
    onToggleConnect: () -> Unit,
    onDiscordToggle: (Boolean) -> Unit,
    onOpenIspPicker: () -> Unit,
    onOpenGamesSelector: () -> Unit,
    onOpenSocialSelector: () -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    val isConnected = uiState.phase == ConnectionPhase.CONNECTED
    val isConnecting = uiState.phase == ConnectionPhase.CONNECTING
    val isFailed = uiState.phase == ConnectionPhase.FAILED
    val isLocked = isConnected || isConnecting

    val headline = when (uiState.phase) {
        ConnectionPhase.CONNECTED -> strings.connected
        ConnectionPhase.CONNECTING -> strings.connecting
        ConnectionPhase.FAILED -> strings.failed
        ConnectionPhase.DISCONNECTED -> strings.ready
    }
    val subline = when {
        isConnected -> strings.connectedSub
        isConnecting || isFailed -> uiState.subStatusText.ifBlank { strings.readySub }
        else -> strings.readySub
    }
    val dotColor = when (uiState.phase) {
        ConnectionPhase.CONNECTED -> colors.statusOk
        ConnectionPhase.CONNECTING -> colors.statusWarn
        ConnectionPhase.FAILED -> colors.statusFail
        ConnectionPhase.DISCONNECTED -> colors.statusWarn
    }
    val pingText = if (isConnected && uiState.latencyMs > 0) "${uiState.latencyMs} ms" else "-- ms"
    val strategyPrefix = if (isConnected) strings.strategyLabel else strings.suggestedLabel
    val strategyValue = uiState.activeStrategyShort.ifBlank { "Universal Multi-Split" }

    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 20.dp, vertical = 18.dp)
    ) {
        Spacer(Modifier.weight(0.6f))

        HandSnapButton(
            phase = uiState.phase,
            onClick = onToggleConnect
        )

        Spacer(Modifier.height(14.dp))

        Text(
            text = headline,
            fontFamily = font,
            fontWeight = FontWeight.Bold,
            fontSize = 30.sp,
            color = colors.primaryText,
            textAlign = TextAlign.Center
        )

        Spacer(Modifier.height(4.dp))

        Text(
            text = subline,
            fontFamily = font,
            fontSize = 14.sp,
            color = colors.secondaryText,
            textAlign = TextAlign.Center
        )

        Spacer(Modifier.height(16.dp))

        Row(
            horizontalArrangement = Arrangement.spacedBy(10.dp, Alignment.CenterHorizontally),
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier.fillMaxWidth()
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .clip(RoundedCornerShape(20.dp))
                    .background(colors.surface)
                    .border(1.dp, colors.border, RoundedCornerShape(20.dp))
                    .padding(horizontal = 14.dp, vertical = 7.dp)
            ) {
                Box(
                    modifier = Modifier
                        .size(9.dp)
                        .clip(CircleShape)
                        .background(dotColor)
                )
                Spacer(Modifier.width(7.dp))
                Text(
                    text = "${strings.pingLabel} $pingText",
                    fontFamily = font,
                    fontSize = 13.sp,
                    color = colors.primaryText,
                    maxLines = 1
                )
            }

            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .weight(1f, fill = false)
                    .clip(RoundedCornerShape(20.dp))
                    .background(colors.surface)
                    .border(1.dp, colors.border, RoundedCornerShape(20.dp))
                    .padding(horizontal = 14.dp, vertical = 7.dp)
            ) {
                Text(
                    text = buildAnnotatedString {
                        withStyle(SpanStyle(color = colors.secondaryText)) {
                            append("$strategyPrefix ")
                        }
                        withStyle(SpanStyle(color = colors.accent, fontWeight = FontWeight.Bold, fontFamily = FontFamily.SansSerif)) {
                            append(strategyValue)
                        }
                    },
                    fontFamily = font,
                    fontSize = 12.5.sp,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }
        }

        Spacer(Modifier.height(10.dp))

        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier
                .alpha(if (isLocked) 0.55f else 1f)
                .clip(RoundedCornerShape(20.dp))
                .background(colors.surface)
                .border(1.2.dp, colors.accent.copy(alpha = 0.55f), RoundedCornerShape(20.dp))
                .clickable(enabled = !isLocked, onClick = onOpenIspPicker)
                .padding(horizontal = 14.dp, vertical = 7.dp)
        ) {
            Box(
                modifier = Modifier
                    .size(7.dp)
                    .clip(CircleShape)
                    .background(colors.accent)
            )
            Spacer(Modifier.width(7.dp))
            Text(
                text = "${strings.ispLabel} ",
                fontFamily = font,
                fontSize = 12.sp,
                color = colors.secondaryText
            )
            Text(
                text = selectedIspLabel,
                fontFamily = FontFamily.SansSerif,
                fontWeight = FontWeight.Bold,
                fontSize = 12.5.sp,
                color = colors.accent
            )
            Spacer(Modifier.width(6.dp))
            Box(
                contentAlignment = Alignment.Center,
                modifier = Modifier
                    .size(20.dp)
                    .clip(CircleShape)
                    .background(colors.accent.copy(alpha = 0.12f))
            ) {
                ChevronDownIcon(color = colors.accent, size = 13.dp)
            }
        }

        if (isLocked) {
            Spacer(Modifier.height(10.dp))
            Box(
                modifier = Modifier
                    .clip(RoundedCornerShape(10.dp))
                    .background(colors.statusWarn.copy(alpha = 0.14f))
                    .border(1.dp, colors.statusWarn.copy(alpha = 0.5f), RoundedCornerShape(10.dp))
                    .padding(horizontal = 12.dp, vertical = 5.dp)
            ) {
                Text(
                    text = strings.lockedWhileConnected,
                    fontFamily = font,
                    fontSize = 11.5.sp,
                    color = colors.statusWarn,
                    textAlign = TextAlign.Center
                )
            }
        }

        Spacer(Modifier.height(14.dp))

        Column(
            modifier = Modifier
                .fillMaxWidth()
                .alpha(if (isLocked) 0.58f else 1f)
                .clip(RoundedCornerShape(14.dp))
                .background(colors.surface)
                .border(1.2.dp, colors.border, RoundedCornerShape(14.dp))
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 14.dp, vertical = 10.dp)
            ) {
                Box(
                    contentAlignment = Alignment.Center,
                    modifier = Modifier
                        .size(34.dp)
                        .clip(RoundedCornerShape(9.dp))
                        .background(colors.mainBg)
                ) {
                    DiscordIcon(size = 21.dp)
                }
                Spacer(Modifier.width(12.dp))
                Text(
                    text = strings.discord,
                    fontFamily = FontFamily.SansSerif,
                    fontWeight = FontWeight.SemiBold,
                    fontSize = 15.5.sp,
                    color = colors.primaryText,
                    modifier = Modifier.weight(1f)
                )
                Switch(
                    checked = discordEnabled,
                    onCheckedChange = onDiscordToggle,
                    enabled = !isLocked,
                    colors = SwitchDefaults.colors(
                        checkedThumbColor = Color.White,
                        checkedTrackColor = colors.statusOk,
                        uncheckedThumbColor = Color.White,
                        uncheckedTrackColor = colors.border
                    )
                )
            }

            HorizontalDivider(thickness = 1.dp, color = colors.divider)

            SelectorRow(
                icon = { GamepadIcon(color = colors.accent, size = 20.dp) },
                title = formatSummary(strings.games, selectedGames, strings.noneSelected),
                badgeCount = selectedGames.size,
                enabled = !isLocked,
                onClick = onOpenGamesSelector
            )

            HorizontalDivider(thickness = 1.dp, color = colors.divider)

            SelectorRow(
                icon = { GlobeIcon(color = colors.accent, size = 20.dp) },
                title = formatSummary(strings.socialApi, selectedSocial, strings.noneSelected),
                badgeCount = selectedSocial.size,
                enabled = !isLocked,
                onClick = onOpenSocialSelector
            )
        }

        Spacer(Modifier.height(14.dp))

        Text(
            text = "v${BuildConfig.VERSION_NAME} \u2022 \u00A9 arshiatxd",
            fontFamily = FontFamily.SansSerif,
            fontSize = 12.sp,
            color = colors.secondaryText
        )

        Spacer(Modifier.weight(1f))
    }
}

@Composable
private fun SelectorRow(
    icon: @Composable () -> Unit,
    title: String,
    badgeCount: Int,
    enabled: Boolean,
    onClick: () -> Unit
) {
    val colors = LocalBeshkanColors.current
    val font = LocalBeshkanFont.current
    Row(
        verticalAlignment = Alignment.CenterVertically,
        modifier = Modifier
            .fillMaxWidth()
            .clickable(enabled = enabled, onClick = onClick)
            .padding(horizontal = 14.dp, vertical = 12.dp)
    ) {
        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier
                .size(34.dp)
                .clip(RoundedCornerShape(9.dp))
                .background(colors.accent.copy(alpha = 0.12f))
        ) {
            icon()
        }
        Spacer(Modifier.width(12.dp))
        Text(
            text = title,
            fontFamily = font,
            fontSize = 14.5.sp,
            color = colors.primaryText,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
            modifier = Modifier.weight(1f)
        )
        if (badgeCount > 0) {
            Box(
                contentAlignment = Alignment.Center,
                modifier = Modifier
                    .clip(RoundedCornerShape(10.dp))
                    .background(colors.statusOk.copy(alpha = 0.16f))
                    .padding(horizontal = 7.dp, vertical = 2.dp)
            ) {
                Text(
                    text = "$badgeCount",
                    fontFamily = FontFamily.SansSerif,
                    fontWeight = FontWeight.Bold,
                    fontSize = 11.sp,
                    color = colors.statusOk
                )
            }
            Spacer(Modifier.width(6.dp))
        }
        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier
                .size(26.dp)
                .clip(CircleShape)
                .background(colors.mainBg)
                .border(1.dp, colors.border, CircleShape)
        ) {
            ChevronDownIcon(color = colors.secondaryText, size = 14.dp)
        }
    }
}

private fun formatSummary(label: String, items: List<ManagedAppEntry>, emptyText: String): String {
    if (items.isEmpty()) return "$label: $emptyText"
    val preview = items.take(2).joinToString(", ") { it.name }
    val extra = if (items.size > 2) " +${items.size - 2}" else ""
    return "$label: $preview$extra"
}