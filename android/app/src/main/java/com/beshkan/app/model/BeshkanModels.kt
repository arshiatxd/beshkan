package com.beshkan.app.model

import androidx.compose.ui.graphics.Color
import kotlin.math.pow
import kotlin.math.roundToInt

enum class ThemeMode {
    LIGHT,
    DARK,
    CUSTOM
}

enum class NetworkProfileMode {
    AUTO,
    CELLULAR,
    HOME_WIFI
}

enum class ConnectionPhase {
    DISCONNECTED,
    CONNECTING,
    CONNECTED,
    FAILED
}

data class ProxyConfigEntry(
    val id: String,
    val name: String,
    val protocolLabel: String,
    val uriOrJson: String,
    val pingMs: Long? = null
)

data class AppSettings(
    val themeMode: ThemeMode = ThemeMode.LIGHT,
    val titleBarHex: String = "#0054E3",
    val mainBackgroundHex: String = "#ECE9D8",
    val sidebarHex: String = "#D3E5FA",
    val controlSurfaceHex: String = "#F7F6F0",
    val accentTextHex: String = "#003399",
    val handSkinHex: String = "#FFFFFF",
    val soundEnabled: Boolean = true,
    val discordEnabled: Boolean = true,
    val language: String = "fa",
    val fontScale: Float = 1.0f,
    val fontFamilyName: String = "",
    val selectedGameIds: List<String> = emptyList(),
    val selectedSocialIds: List<String> = emptyList(),
    val networkProfileMode: NetworkProfileMode = NetworkProfileMode.AUTO,
    val includeBrowsers: Boolean = true,
    val allAppsMode: Boolean = false,
    val lastWorkingCellularStrategy: String = "",
    val lastWorkingWifiStrategy: String = "",
    val customProxyEnabled: Boolean = false,
    val proxyAutoSwitch: Boolean = false,
    val activeProxyId: String = "",
    val proxyConfigs: List<ProxyConfigEntry> = emptyList(),
    val selectedIspId: String = "auto",
    val smartHybridTunnelEnabled: Boolean = true,
    val autoFailoverToTunnel: Boolean = true,
    val publicFallbackEnabled: Boolean = true,
    val warpAccountAJson: String = "",
    val warpAccountBJson: String = "",
    val warpEndpointsByIsp: Map<String, String> = emptyMap(),
    val routeBookByIsp: Map<String, String> = emptyMap()
)

data class ThemePreset(
    val id: String,
    val nameFa: String,
    val nameEn: String,
    val mode: ThemeMode,
    val palette: ThemePalette
)

data class ThemePalette(
    val titleBar: Color,
    val mainBackground: Color,
    val sidebar: Color,
    val controlSurface: Color,
    val accentText: Color
) {
    companion object {
        val XpLight = ThemePalette(
            Color(0xFF0054E3),
            Color(0xFFECE9D8),
            Color(0xFFD3E5FA),
            Color(0xFFF7F6F0),
            Color(0xFF003399)
        )
        val XpDark = ThemePalette(
            Color(0xFF1E2430),
            Color(0xFF14161B),
            Color(0xFF1B1E26),
            Color(0xFF232732),
            Color(0xFF38BDF8)
        )
        val XpOlive = ThemePalette(
            Color(0xFF62793E),
            Color(0xFFECECD8),
            Color(0xFFDCE5C4),
            Color(0xFFF6F7EC),
            Color(0xFF4D6629)
        )
        val XpSilver = ThemePalette(
            Color(0xFF61687A),
            Color(0xFFE4E6EC),
            Color(0xFFD3D7E2),
            Color(0xFFF4F5F8),
            Color(0xFF334155)
        )
        val XpZune = ThemePalette(
            Color(0xFFD9621C),
            Color(0xFF1C1B1E),
            Color(0xFF242126),
            Color(0xFF2E2A30),
            Color(0xFFFF8C3B)
        )
        val XpEmbedded = ThemePalette(
            Color(0xFF0A3D62),
            Color(0xFFE6EFF6),
            Color(0xFFC8DCEB),
            Color(0xFFF4F9FC),
            Color(0xFF074173)
        )
        val Win98Classic = ThemePalette(
            Color(0xFF000080),
            Color(0xFFD4D0C8),
            Color(0xFFC2CED0),
            Color(0xFFEAE8E1),
            Color(0xFF006666)
        )
        val MidnightOcean = ThemePalette(
            Color(0xFF1B3B6F),
            Color(0xFF0D1522),
            Color(0xFF142238),
            Color(0xFF1B2D4A),
            Color(0xFF60A5FA)
        )
        val SynthPurple = ThemePalette(
            Color(0xFF6D28D9),
            Color(0xFF171123),
            Color(0xFF211834),
            Color(0xFF2A1F42),
            Color(0xFFC084FC)
        )
        val EmeraldDark = ThemePalette(
            Color(0xFF065F46),
            Color(0xFF0F1A17),
            Color(0xFF152520),
            Color(0xFF1C312A),
            Color(0xFF34D399)
        )

        val presets: List<ThemePreset> = listOf(
            ThemePreset("xp-luna", "لایت (XP Luna)", "Light (XP Luna)", ThemeMode.LIGHT, XpLight),
            ThemePreset("xp-royale", "دارک (XP Royale)", "Dark (XP Royale)", ThemeMode.DARK, XpDark),
            ThemePreset("xp-olive", "زیتونی XP", "XP Olive", ThemeMode.CUSTOM, XpOlive),
            ThemePreset("xp-silver", "نقره‌ای XP", "XP Silver", ThemeMode.CUSTOM, XpSilver),
            ThemePreset("xp-embedded", "آبی یخی XP", "XP Embedded", ThemeMode.CUSTOM, XpEmbedded),
            ThemePreset("win98-classic", "کلاسیک 98", "Classic 98", ThemeMode.CUSTOM, Win98Classic),
            ThemePreset("xp-zune", "زون نارنجی", "Zune Orange", ThemeMode.CUSTOM, XpZune),
            ThemePreset("midnight-ocean", "اقیانوس شب", "Midnight Ocean", ThemeMode.CUSTOM, MidnightOcean),
            ThemePreset("synth-purple", "بنفش رترو", "Retro Purple", ThemeMode.CUSTOM, SynthPurple),
            ThemePreset("emerald-dark", "زمرد شب", "Emerald Dark", ThemeMode.CUSTOM, EmeraldDark)
        )

        val skinTonePresets: List<Triple<String, String, String>> = listOf(
            Triple("سفید", "White", "#FFFFFF"),
            Triple("زرد", "Yellow", "#FFCC4D"),
            Triple("روشن", "Light", "#FADCBF"),
            Triple("گندمی", "Warm", "#E6B88A"),
            Triple("برنزه", "Tan", "#C68E5D"),
            Triple("سبزه", "Brown", "#8D5524"),
            Triple("تیره", "Dark", "#5C381A")
        )

        fun fromSettings(settings: AppSettings): ThemePalette {
            return when (settings.themeMode) {
                ThemeMode.LIGHT -> XpLight
                ThemeMode.DARK -> XpDark
                ThemeMode.CUSTOM -> ThemePalette(
                    parseHex(settings.titleBarHex) ?: XpLight.titleBar,
                    parseHex(settings.mainBackgroundHex) ?: XpLight.mainBackground,
                    parseHex(settings.sidebarHex) ?: XpLight.sidebar,
                    parseHex(settings.controlSurfaceHex) ?: XpLight.controlSurface,
                    parseHex(settings.accentTextHex) ?: XpLight.accentText
                )
            }
        }

        fun parseHex(hex: String?): Color? {
            if (hex.isNullOrBlank()) return null
            val clean = hex.trim().removePrefix("#")
            if (clean.length != 6) return null
            val rgb = clean.toLongOrNull(16) ?: return null
            return Color((0xFF000000L or rgb).toInt())
        }

        fun toHex(color: Color): String {
            val r = (color.red * 255f).roundToInt().coerceIn(0, 255)
            val g = (color.green * 255f).roundToInt().coerceIn(0, 255)
            val b = (color.blue * 255f).roundToInt().coerceIn(0, 255)
            return "#%02X%02X%02X".format(r, g, b)
        }

        fun luminance(color: Color): Double {
            fun lin(c: Float): Double {
                val d = c.toDouble()
                return if (d <= 0.04045) d / 12.92 else ((d + 0.055) / 1.055).pow(2.4)
            }
            return 0.2126 * lin(color.red) + 0.7152 * lin(color.green) + 0.0722 * lin(color.blue)
        }

        fun contrastInk(bg: Color): Color {
            return if (luminance(bg) > 0.179) Color(0xFF111827) else Color(0xFFF8FAFC)
        }

        fun blend(a: Color, b: Color, t: Float): Color {
            val c = t.coerceIn(0f, 1f)
            return Color(
                red = a.red + (b.red - a.red) * c,
                green = a.green + (b.green - a.green) * c,
                blue = a.blue + (b.blue - a.blue) * c,
                alpha = a.alpha + (b.alpha - a.alpha) * c
            )
        }

        fun isDarkPalette(palette: ThemePalette): Boolean = luminance(palette.mainBackground) < 0.22
    }
}

data class XrayFragmentSpec(
    val packets: String,
    val length: String,
    val interval: String
)

data class BypassStrategy(
    val id: String,
    val nameFa: String,
    val nameEn: String,
    val shortLabel: String,
    val descriptionFa: String,
    val descriptionEn: String,
    val cellularFriendly: Boolean,
    val proxyArgs: List<String>,
    val xrayFragment: XrayFragmentSpec? = null
)

data class ManagedAppEntry(
    val id: String,
    val name: String,
    val packageNames: List<String> = emptyList(),
    val domains: List<String> = emptyList(),
    val isInstalled: Boolean = false,
    val isCustom: Boolean = false,
    val isSocial: Boolean = false,
    val isPreset: Boolean = false,
    val routeAllAppTraffic: Boolean = false,
    val iconKey: String = "",
    val detectedGameEngine: String = ""
)

data class TunnelUiState(
    val phase: ConnectionPhase = ConnectionPhase.DISCONNECTED,
    val statusText: String = "",
    val subStatusText: String = "",
    val latencyMs: Long = 0L,
    val activeStrategyShort: String = "Universal Multi-Split",
    val activeStrategyId: String = "",
    val activeIspLabel: String = "",
    val networkLabel: String = "",
    val isCellular: Boolean = false,
    val canCancel: Boolean = false,
    val isBusy: Boolean = false,
    val warningDetail: String = ""
)

data class InstalledAppInfo(
    val packageName: String,
    val label: String,
    val isGame: Boolean,
    val gameEngine: String = "",
    val hasActivePreset: Boolean = false
)
