package com.beshkan.app.engine

import android.graphics.Bitmap
import android.graphics.Color
import com.beshkan.app.model.AppSettings
import com.beshkan.app.model.ProxyConfigEntry
import com.beshkan.app.model.ThemeMode
import com.beshkan.app.model.ThemePalette
import com.google.zxing.BarcodeFormat
import com.google.zxing.BinaryBitmap
import com.google.zxing.DecodeHintType
import com.google.zxing.EncodeHintType
import com.google.zxing.MultiFormatReader
import com.google.zxing.RGBLuminanceSource
import com.google.zxing.common.HybridBinarizer
import com.google.zxing.qrcode.QRCodeWriter
import com.google.zxing.qrcode.decoder.ErrorCorrectionLevel
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.util.Base64
import java.util.zip.Deflater
import java.util.zip.Inflater

data class BeshkanSyncProfile(
    val version: Int = 1,
    val themeMode: ThemeMode = ThemeMode.LIGHT,
    val titleBarHex: String = "#0054E3",
    val mainBackgroundHex: String = "#ECE9D8",
    val sidebarHex: String = "#D3E5FA",
    val controlSurfaceHex: String = "#F7F6F0",
    val accentTextHex: String = "#003399",
    val handSkinHex: String = "#FFFFFF",
    val language: String = "fa",
    val fontScale: Float = 1.0f,
    val fontFamilyName: String = "",
    val soundEnabled: Boolean = true,
    val discordEnabled: Boolean = true,
    val selectedGameIds: List<String> = emptyList(),
    val selectedSocialIds: List<String> = emptyList(),
    val customDomains: List<String> = emptyList(),
    val customProxyEnabled: Boolean = false,
    val proxyAutoSwitch: Boolean = false,
    val activeProxyId: String = "",
    val proxyConfigs: List<ProxyConfigEntry> = emptyList(),
    val selectedIspId: String = "auto",
    val smartHybridTunnelEnabled: Boolean = true,
    val autoFailoverToTunnel: Boolean = true,
    val publicFallbackEnabled: Boolean = true
)

object ProfileSyncCodec {
    const val PREFIX = "BSK1:"

    fun fromSettings(settings: AppSettings, customDomains: List<String> = emptyList()): BeshkanSyncProfile =
        BeshkanSyncProfile(
            version = 1,
            themeMode = settings.themeMode,
            titleBarHex = settings.titleBarHex,
            mainBackgroundHex = settings.mainBackgroundHex,
            sidebarHex = settings.sidebarHex,
            controlSurfaceHex = settings.controlSurfaceHex,
            accentTextHex = settings.accentTextHex,
            handSkinHex = settings.handSkinHex,
            language = settings.language,
            fontScale = settings.fontScale,
            fontFamilyName = settings.fontFamilyName,
            soundEnabled = settings.soundEnabled,
            discordEnabled = settings.discordEnabled,
            selectedGameIds = settings.selectedGameIds.distinct(),
            selectedSocialIds = settings.selectedSocialIds.distinct(),
            customDomains = customDomains.mapNotNull { DeviceAppScanner.normalizeDomain(it) }.distinct(),
            customProxyEnabled = settings.customProxyEnabled,
            proxyAutoSwitch = settings.proxyAutoSwitch,
            activeProxyId = settings.activeProxyId,
            proxyConfigs = settings.proxyConfigs,
            selectedIspId = settings.selectedIspId.ifBlank { "auto" },
            smartHybridTunnelEnabled = settings.smartHybridTunnelEnabled,
            autoFailoverToTunnel = settings.autoFailoverToTunnel,
            publicFallbackEnabled = settings.publicFallbackEnabled
        )

    fun applyToSettings(profile: BeshkanSyncProfile, current: AppSettings): AppSettings {
        val merged = current.proxyConfigs.toMutableList()
        val seenUris = merged.map { it.uriOrJson.trim() }.toMutableSet()
        for (px in profile.proxyConfigs) {
            val u = px.uriOrJson.trim()
            if (u.isNotEmpty() && seenUris.add(u)) {
                merged.add(px)
            }
        }
        val nextActive = when {
            profile.activeProxyId.isNotBlank() && merged.any { it.id == profile.activeProxyId } -> profile.activeProxyId
            current.activeProxyId.isNotBlank() && merged.any { it.id == current.activeProxyId } -> current.activeProxyId
            else -> merged.firstOrNull()?.id.orEmpty()
        }
        return current.copy(
            themeMode = profile.themeMode,
            titleBarHex = if (ThemePalette.parseHex(profile.titleBarHex) != null) profile.titleBarHex else current.titleBarHex,
            mainBackgroundHex = if (ThemePalette.parseHex(profile.mainBackgroundHex) != null) profile.mainBackgroundHex else current.mainBackgroundHex,
            sidebarHex = if (ThemePalette.parseHex(profile.sidebarHex) != null) profile.sidebarHex else current.sidebarHex,
            controlSurfaceHex = if (ThemePalette.parseHex(profile.controlSurfaceHex) != null) profile.controlSurfaceHex else current.controlSurfaceHex,
            accentTextHex = if (ThemePalette.parseHex(profile.accentTextHex) != null) profile.accentTextHex else current.accentTextHex,
            handSkinHex = if (ThemePalette.parseHex(profile.handSkinHex) != null) profile.handSkinHex else current.handSkinHex,
            language = if (profile.language.equals("en", ignoreCase = true)) "en" else "fa",
            fontScale = profile.fontScale.coerceIn(0.80f, 1.35f),
            fontFamilyName = profile.fontFamilyName,
            soundEnabled = profile.soundEnabled,
            discordEnabled = profile.discordEnabled,
            selectedGameIds = profile.selectedGameIds.distinct(),
            selectedSocialIds = profile.selectedSocialIds.distinct(),
            customProxyEnabled = profile.customProxyEnabled,
            proxyAutoSwitch = profile.proxyAutoSwitch,
            activeProxyId = nextActive,
            proxyConfigs = merged,
            selectedIspId = profile.selectedIspId.ifBlank { "auto" },
            smartHybridTunnelEnabled = profile.smartHybridTunnelEnabled,
            autoFailoverToTunnel = profile.autoFailoverToTunnel,
            publicFallbackEnabled = profile.publicFallbackEnabled
        )
    }

    fun toJson(profile: BeshkanSyncProfile): String {
        val o = JSONObject().apply {
            put("v", profile.version)
            put("tm", when (profile.themeMode) {
                ThemeMode.DARK -> 1
                ThemeMode.CUSTOM -> 2
                else -> 0
            })
            put("c", JSONArray(listOf(
                profile.titleBarHex,
                profile.mainBackgroundHex,
                profile.sidebarHex,
                profile.controlSurfaceHex,
                profile.accentTextHex,
                profile.handSkinHex
            )))
            put("lang", profile.language)
            put("fs", profile.fontScale.coerceIn(0.80f, 1.35f).toDouble())
            put("ff", profile.fontFamilyName)
            put("snd", profile.soundEnabled)
            put("dc", profile.discordEnabled)
            put("g", JSONArray(profile.selectedGameIds.distinct()))
            put("s", JSONArray(profile.selectedSocialIds.distinct()))
            put("cd", JSONArray(profile.customDomains.distinct()))
            put("ce", profile.customProxyEnabled)
            put("as", profile.proxyAutoSwitch)
            put("ai", profile.activeProxyId)
            val pxArr = JSONArray()
            for (px in profile.proxyConfigs) {
                pxArr.put(
                    JSONObject().apply {
                        put("id", px.id)
                        put("n", px.name)
                        put("p", px.protocolLabel)
                        put("u", px.uriOrJson)
                    }
                )
            }
            put("px", pxArr)
            put("isp", profile.selectedIspId.ifBlank { "auto" })
            put("hw", profile.smartHybridTunnelEnabled)
            put("hf", profile.autoFailoverToTunnel)
            put("pf", profile.publicFallbackEnabled)
        }
        return o.toString()
    }

    fun encodeCompact(profile: BeshkanSyncProfile): String {
        val raw = toJson(profile).toByteArray(Charsets.UTF_8)
        val deflater = Deflater(Deflater.BEST_COMPRESSION, true)
        deflater.setInput(raw)
        deflater.finish()
        val out = ByteArrayOutputStream()
        val buf = ByteArray(1024)
        while (!deflater.finished()) {
            val count = deflater.deflate(buf)
            if (count > 0) out.write(buf, 0, count)
        }
        deflater.end()
        val b64 = Base64.getUrlEncoder().withoutPadding().encodeToString(out.toByteArray())
        return PREFIX + b64
    }

    fun decode(input: String): BeshkanSyncProfile? {
        val trimmed = input.trim()
        if (trimmed.isEmpty()) return null
        return try {
            val json = if (trimmed.startsWith(PREFIX, ignoreCase = true)) {
                val payload = trimmed.substring(PREFIX.length).trim()
                val compressed = Base64.getUrlDecoder().decode(payload)
                val inflater = Inflater(true)
                inflater.setInput(compressed)
                val out = ByteArrayOutputStream()
                val buf = ByteArray(1024)
                var guard = 0
                while (!inflater.finished() && guard < 200) {
                    val count = inflater.inflate(buf)
                    if (count <= 0 && inflater.needsInput()) break
                    out.write(buf, 0, count)
                    guard++
                }
                inflater.end()
                String(out.toByteArray(), Charsets.UTF_8)
            } else {
                trimmed
            }
            parseJson(json)
        } catch (_: Exception) {
            null
        }
    }

    private fun parseJson(json: String): BeshkanSyncProfile? {
        val o = JSONObject(json)
        val tm = when (o.optInt("tm", 0)) {
            1 -> ThemeMode.DARK
            2 -> ThemeMode.CUSTOM
            else -> ThemeMode.LIGHT
        }
        val colors = o.optJSONArray("c")
        fun colorAt(idx: Int, fallback: String): String {
            val v = colors?.optString(idx, fallback) ?: fallback
            return if (ThemePalette.parseHex(v) != null) v else fallback
        }
        fun listOf(key: String): List<String> {
            val arr = o.optJSONArray(key) ?: return emptyList()
            return buildList {
                for (i in 0 until arr.length()) {
                    val s = arr.optString(i, "").trim()
                    if (s.isNotEmpty()) add(s)
                }
            }.distinct()
        }
        val lang = if (o.optString("lang", "fa").equals("en", ignoreCase = true)) "en" else "fa"
        val fs = o.optDouble("fs", 1.0).toFloat()
            .takeIf { it.isFinite() && it > 0f }?.coerceIn(0.80f, 1.35f) ?: 1.0f
        val pxArr = o.optJSONArray("px")
        val parsedConfigs = buildList {
            if (pxArr != null) {
                for (i in 0 until pxArr.length()) {
                    val item = pxArr.optJSONObject(i) ?: continue
                    val id = item.optString("id").trim()
                    val u = item.optString("u").trim()
                    if (id.isEmpty() || u.isEmpty()) continue
                    add(
                        ProxyConfigEntry(
                            id = id,
                            name = item.optString("n").trim().ifEmpty { "Config" },
                            protocolLabel = item.optString("p").trim().ifEmpty { "PROXY" },
                            uriOrJson = u
                        )
                    )
                }
            }
        }
        return BeshkanSyncProfile(
            version = o.optInt("v", 1),
            themeMode = tm,
            titleBarHex = colorAt(0, "#0054E3"),
            mainBackgroundHex = colorAt(1, "#ECE9D8"),
            sidebarHex = colorAt(2, "#D3E5FA"),
            controlSurfaceHex = colorAt(3, "#F7F6F0"),
            accentTextHex = colorAt(4, "#003399"),
            handSkinHex = colorAt(5, "#FFFFFF"),
            language = lang,
            fontScale = fs,
            fontFamilyName = o.optString("ff", ""),
            soundEnabled = o.optBoolean("snd", true),
            discordEnabled = o.optBoolean("dc", true),
            selectedGameIds = listOf("g"),
            selectedSocialIds = listOf("s"),
            customDomains = listOf("cd").mapNotNull { DeviceAppScanner.normalizeDomain(it) }.distinct(),
            customProxyEnabled = o.optBoolean("ce", false),
            proxyAutoSwitch = o.optBoolean("as", false),
            activeProxyId = o.optString("ai", ""),
            proxyConfigs = parsedConfigs,
            selectedIspId = o.optString("isp", "auto").ifBlank { "auto" },
            smartHybridTunnelEnabled = o.optBoolean("hw", true),
            autoFailoverToTunnel = o.optBoolean("hf", true),
            publicFallbackEnabled = o.optBoolean("pf", true)
        )
    }

    fun generateQrBitmap(payload: String, sizePx: Int = 560): Bitmap? {
        if (payload.toByteArray(Charsets.UTF_8).size > 2800) return null
        return try {
            val hints = mapOf(
                EncodeHintType.ERROR_CORRECTION to ErrorCorrectionLevel.L,
                EncodeHintType.MARGIN to 2,
                EncodeHintType.CHARACTER_SET to "UTF-8"
            )
            val matrix = QRCodeWriter().encode(payload, BarcodeFormat.QR_CODE, sizePx, sizePx, hints)
            val pixels = IntArray(sizePx * sizePx)
            for (y in 0 until sizePx) {
                val rowOff = y * sizePx
                for (x in 0 until sizePx) {
                    pixels[rowOff + x] = if (matrix.get(x, y)) Color.BLACK else Color.WHITE
                }
            }
            Bitmap.createBitmap(pixels, sizePx, sizePx, Bitmap.Config.ARGB_8888)
        } catch (_: Exception) {
            null
        }
    }

    fun decodeQrFromBitmap(bitmap: Bitmap): String? {
        return try {
            val w = bitmap.width
            val h = bitmap.height
            val pixels = IntArray(w * h)
            bitmap.getPixels(pixels, 0, w, 0, 0, w, h)
            val source = RGBLuminanceSource(w, h, pixels)
            val binary = BinaryBitmap(HybridBinarizer(source))
            val hints = mapOf(
                DecodeHintType.TRY_HARDER to true,
                DecodeHintType.POSSIBLE_FORMATS to listOf(BarcodeFormat.QR_CODE)
            )
            MultiFormatReader().decode(binary, hints)?.text
        } catch (_: Exception) {
            null
        }
    }
}
