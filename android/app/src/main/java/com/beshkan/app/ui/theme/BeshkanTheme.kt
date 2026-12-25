package com.beshkan.app.ui.theme

import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.Density
import androidx.compose.ui.unit.LayoutDirection
import com.beshkan.app.R
import com.beshkan.app.model.AppSettings
import com.beshkan.app.model.ThemePalette

data class BeshkanColors(
    val titleBar: Color,
    val titleBarText: Color,
    val mainBg: Color,
    val sidebar: Color,
    val navSelectedBg: Color,
    val surface: Color,
    val border: Color,
    val divider: Color,
    val accent: Color,
    val primaryText: Color,
    val secondaryText: Color,
    val statusOk: Color,
    val statusWarn: Color,
    val statusFail: Color,
    val handSkin: Color,
    val isDark: Boolean
)

val LalezarFontFamily = FontFamily(Font(R.font.lalezar_regular))

val LocalBeshkanColors = staticCompositionLocalOf {
    BeshkanColors(
        titleBar = ThemePalette.XpLight.titleBar,
        titleBarText = Color.White,
        mainBg = ThemePalette.XpLight.mainBackground,
        sidebar = ThemePalette.XpLight.sidebar,
        navSelectedBg = Color(0xFFA5CBF5),
        surface = ThemePalette.XpLight.controlSurface,
        border = Color(0xFFB5B2A3),
        divider = Color(0xFFD9D6C8),
        accent = ThemePalette.XpLight.accentText,
        primaryText = Color(0xFF18181B),
        secondaryText = Color(0xFF5A5852),
        statusOk = Color(0xFF16A34A),
        statusWarn = Color(0xFFD97706),
        statusFail = Color(0xFFDC2626),
        handSkin = Color.White,
        isDark = false
    )
}

val LocalBeshkanFont = staticCompositionLocalOf<FontFamily> { LalezarFontFamily }

fun resolveFontFamily(settings: AppSettings): FontFamily {
    val isEn = settings.language.equals("en", ignoreCase = true)
    return when (settings.fontFamilyName.trim().lowercase()) {
        "" -> if (isEn) FontFamily.SansSerif else LalezarFontFamily
        "lalezar" -> LalezarFontFamily
        "sans", "sans-serif", "segoe ui", "roboto" -> FontFamily.SansSerif
        "serif", "georgia", "times new roman" -> FontFamily.Serif
        "monospace", "consolas" -> FontFamily.Monospace
        else -> if (isEn) FontFamily.SansSerif else LalezarFontFamily
    }
}

fun buildBeshkanColors(settings: AppSettings): BeshkanColors {
    val p = ThemePalette.fromSettings(settings)
    val dark = ThemePalette.isDarkPalette(p)
    val primary = ThemePalette.contrastInk(p.mainBackground)
    val secondary = if (dark) Color(0xFF9CA3AF) else Color(0xFF5A5852)
    val border = if (dark) ThemePalette.blend(p.controlSurface, Color.White, 0.16f) else Color(0xFFB9B6A8)
    val divider = if (dark) ThemePalette.blend(p.controlSurface, Color.White, 0.08f) else Color(0xFFDFDDD0)
    val navSelected = if (dark) ThemePalette.blend(p.sidebar, p.accentText, 0.25f) else Color(0xFFA5CBF5)
    val skin = ThemePalette.parseHex(settings.handSkinHex) ?: Color.White
    return BeshkanColors(
        titleBar = p.titleBar,
        titleBarText = ThemePalette.contrastInk(p.titleBar),
        mainBg = p.mainBackground,
        sidebar = p.sidebar,
        navSelectedBg = navSelected,
        surface = p.controlSurface,
        border = border,
        divider = divider,
        accent = p.accentText,
        primaryText = primary,
        secondaryText = secondary,
        statusOk = if (dark) Color(0xFF22C55E) else Color(0xFF16A34A),
        statusWarn = if (dark) Color(0xFFF59E0B) else Color(0xFFD97706),
        statusFail = if (dark) Color(0xFFEF4444) else Color(0xFFDC2626),
        handSkin = skin,
        isDark = dark
    )
}

@Composable
fun BeshkanTheme(settings: AppSettings, content: @Composable () -> Unit) {
    val isEn = settings.language.equals("en", ignoreCase = true)
    val colors = buildBeshkanColors(settings)
    val fontFamily = resolveFontFamily(settings)
    val layoutDir = if (isEn) LayoutDirection.Ltr else LayoutDirection.Rtl
    val currentDensity = LocalDensity.current
    val scaledDensity = Density(
        density = currentDensity.density,
        fontScale = currentDensity.fontScale * settings.fontScale.coerceIn(0.80f, 1.35f)
    )
    CompositionLocalProvider(
        LocalBeshkanColors provides colors,
        LocalBeshkanFont provides fontFamily,
        LocalLayoutDirection provides layoutDir,
        LocalDensity provides scaledDensity,
        content = content
    )
}
