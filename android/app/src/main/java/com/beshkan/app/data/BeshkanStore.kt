package com.beshkan.app.data

import android.content.Context
import com.beshkan.app.model.AppSettings
import com.beshkan.app.model.ManagedAppEntry
import com.beshkan.app.model.NetworkProfileMode
import com.beshkan.app.model.ProxyConfigEntry
import com.beshkan.app.model.ThemeMode
import com.beshkan.app.model.ThemePalette
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.nio.charset.StandardCharsets

class BeshkanStore(context: Context) {
    private val appContext = context.applicationContext
    private val prefs = appContext.getSharedPreferences(PREF_NAME, Context.MODE_PRIVATE)
    private val configsFile = File(appContext.filesDir, CONFIGS_FILE_NAME)

    fun loadSettings(): AppSettings {
        val raw = prefs.getString(KEY_SETTINGS, null) ?: return AppSettings()
        return try {
            val o = JSONObject(raw)
            val defaults = AppSettings()
            val mode = when (o.optString("themeMode", "LIGHT").uppercase()) {
                "DARK" -> ThemeMode.DARK
                "CUSTOM" -> ThemeMode.CUSTOM
                else -> ThemeMode.LIGHT
            }
            val netMode = when (o.optString("networkProfileMode", "AUTO").uppercase()) {
                "CELLULAR" -> NetworkProfileMode.CELLULAR
                "HOME_WIFI" -> NetworkProfileMode.HOME_WIFI
                else -> NetworkProfileMode.AUTO
            }
            val lang = if (o.optString("language", "fa").equals("en", ignoreCase = true)) "en" else "fa"
            val scale = o.optDouble("fontScale", 1.0).toFloat()
                .takeIf { it.isFinite() && it > 0f }?.coerceIn(0.80f, 1.35f) ?: 1.0f

            fun safeHex(key: String, fallback: String): String {
                val v = o.optString(key, fallback)
                return if (ThemePalette.parseHex(v) != null) v else fallback
            }

            val configs = if (configsFile.exists()) {
                loadProxyConfigsFile()
            } else {
                val legacy = readProxyConfigs(o.optJSONArray("proxyConfigs"))
                if (legacy.isNotEmpty()) {
                    runCatching { writeProxyConfigsFile(legacy) }
                }
                legacy
            }

            AppSettings(
                themeMode = mode,
                titleBarHex = safeHex("titleBarHex", defaults.titleBarHex),
                mainBackgroundHex = safeHex("mainBackgroundHex", defaults.mainBackgroundHex),
                sidebarHex = safeHex("sidebarHex", defaults.sidebarHex),
                controlSurfaceHex = safeHex("controlSurfaceHex", defaults.controlSurfaceHex),
                accentTextHex = safeHex("accentTextHex", defaults.accentTextHex),
                handSkinHex = safeHex("handSkinHex", defaults.handSkinHex),
                soundEnabled = o.optBoolean("soundEnabled", true),
                discordEnabled = o.optBoolean("discordEnabled", true),
                language = lang,
                fontScale = scale,
                fontFamilyName = o.optString("fontFamilyName", ""),
                selectedGameIds = readStringList(o.optJSONArray("selectedGameIds")),
                selectedSocialIds = readStringList(o.optJSONArray("selectedSocialIds")),
                networkProfileMode = netMode,
                includeBrowsers = o.optBoolean("includeBrowsers", true),
                allAppsMode = o.optBoolean("allAppsMode", false),
                lastWorkingCellularStrategy = o.optString("lastWorkingCellularStrategy", ""),
                lastWorkingWifiStrategy = o.optString("lastWorkingWifiStrategy", ""),
                customProxyEnabled = o.optBoolean("customProxyEnabled", false),
                proxyAutoSwitch = o.optBoolean("proxyAutoSwitch", false),
                activeProxyId = o.optString("activeProxyId", ""),
                proxyConfigs = configs,
                selectedIspId = o.optString("selectedIspId", "auto").ifBlank { "auto" },
                smartHybridTunnelEnabled = o.optBoolean("smartHybridTunnelEnabled", true),
                autoFailoverToTunnel = o.optBoolean("autoFailoverToTunnel", true),
                publicFallbackEnabled = o.optBoolean("publicFallbackEnabled", true),
                warpAccountAJson = o.optString("warpAccountAJson", ""),
                warpAccountBJson = o.optString("warpAccountBJson", ""),
                warpEndpointsByIsp = readStringMap(o.optJSONObject("warpEndpointsByIsp")),
                routeBookByIsp = readStringMap(o.optJSONObject("routeBookByIsp"))
            )
        } catch (_: Exception) {
            AppSettings()
        }
    }

    fun saveSettings(settings: AppSettings) {
        val cappedConfigs = sanitizeProxyConfigs(settings.proxyConfigs)
        runCatching { writeProxyConfigsFile(cappedConfigs) }
        val o = JSONObject().apply {
            put("themeMode", settings.themeMode.name)
            put("titleBarHex", settings.titleBarHex)
            put("mainBackgroundHex", settings.mainBackgroundHex)
            put("sidebarHex", settings.sidebarHex)
            put("controlSurfaceHex", settings.controlSurfaceHex)
            put("accentTextHex", settings.accentTextHex)
            put("handSkinHex", settings.handSkinHex)
            put("soundEnabled", settings.soundEnabled)
            put("discordEnabled", settings.discordEnabled)
            put("language", settings.language)
            put("fontScale", settings.fontScale.coerceIn(0.80f, 1.35f).toDouble())
            put("fontFamilyName", settings.fontFamilyName)
            put("selectedGameIds", JSONArray(settings.selectedGameIds.distinct()))
            put("selectedSocialIds", JSONArray(settings.selectedSocialIds.distinct()))
            put("networkProfileMode", settings.networkProfileMode.name)
            put("includeBrowsers", settings.includeBrowsers)
            put("allAppsMode", settings.allAppsMode)
            put("lastWorkingCellularStrategy", settings.lastWorkingCellularStrategy)
            put("lastWorkingWifiStrategy", settings.lastWorkingWifiStrategy)
            put("customProxyEnabled", settings.customProxyEnabled)
            put("proxyAutoSwitch", settings.proxyAutoSwitch)
            put("activeProxyId", settings.activeProxyId)
            put("proxyConfigs", JSONArray())
            put("selectedIspId", settings.selectedIspId.ifBlank { "auto" })
            put("smartHybridTunnelEnabled", settings.smartHybridTunnelEnabled)
            put("autoFailoverToTunnel", settings.autoFailoverToTunnel)
            put("publicFallbackEnabled", settings.publicFallbackEnabled)
            put("warpAccountAJson", settings.warpAccountAJson)
            put("warpAccountBJson", settings.warpAccountBJson)
            val epObj = JSONObject()
            settings.warpEndpointsByIsp.forEach { (k, v) -> epObj.put(k, v) }
            put("warpEndpointsByIsp", epObj)
            val rbObj = JSONObject()
            settings.routeBookByIsp.forEach { (k, v) -> rbObj.put(k, v) }
            put("routeBookByIsp", rbObj)
        }
        prefs.edit().putString(KEY_SETTINGS, o.toString()).commit()
    }

    fun loadCustomEntries(isSocial: Boolean): List<ManagedAppEntry> {
        val key = if (isSocial) KEY_CUSTOM_SOCIAL else KEY_CUSTOM_GAMES
        val raw = prefs.getString(key, null) ?: return emptyList()
        return try {
            val arr = JSONArray(raw)
            buildList {
                for (i in 0 until arr.length()) {
                    val o = arr.optJSONObject(i) ?: continue
                    val id = o.optString("id").trim()
                    val name = o.optString("name").trim()
                    if (id.isEmpty() || name.isEmpty()) continue
                    add(
                        ManagedAppEntry(
                            id = id,
                            name = name,
                            packageNames = readStringList(o.optJSONArray("packageNames")),
                            domains = readStringList(o.optJSONArray("domains")),
                            isInstalled = o.optBoolean("isInstalled", false),
                            isCustom = true,
                            isSocial = isSocial,
                            isPreset = false,
                            routeAllAppTraffic = o.optBoolean("routeAllAppTraffic", false),
                            iconKey = o.optString("iconKey", id),
                            detectedGameEngine = o.optString("detectedGameEngine", "")
                        )
                    )
                }
            }
        } catch (_: Exception) {
            emptyList()
        }
    }

    fun saveCustomEntries(entries: List<ManagedAppEntry>, isSocial: Boolean) {
        val key = if (isSocial) KEY_CUSTOM_SOCIAL else KEY_CUSTOM_GAMES
        val arr = JSONArray()
        for (e in entries) {
            arr.put(
                JSONObject().apply {
                    put("id", e.id)
                    put("name", e.name)
                    put("packageNames", JSONArray(e.packageNames.distinct()))
                    put("domains", JSONArray(e.domains.distinct()))
                    put("isInstalled", e.isInstalled)
                    put("routeAllAppTraffic", e.routeAllAppTraffic)
                    put("iconKey", e.iconKey)
                    put("detectedGameEngine", e.detectedGameEngine)
                }
            )
        }
        prefs.edit().putString(key, arr.toString()).commit()
    }

    private fun loadProxyConfigsFile(): List<ProxyConfigEntry> {
        return try {
            if (!configsFile.exists()) return emptyList()
            val len = configsFile.length()
            if (len <= 0L || len > MAX_CONFIGS_FILE_BYTES) return emptyList()
            val text = configsFile.readText(StandardCharsets.UTF_8)
            readProxyConfigs(JSONArray(text))
        } catch (_: Exception) {
            emptyList()
        }
    }

    private fun writeProxyConfigsFile(list: List<ProxyConfigEntry>) {
        val arr = writeProxyConfigs(list)
        val tmp = File(appContext.filesDir, "$CONFIGS_FILE_NAME.tmp")
        tmp.writeText(arr.toString(), StandardCharsets.UTF_8)
        if (!tmp.renameTo(configsFile)) {
            configsFile.writeText(arr.toString(), StandardCharsets.UTF_8)
            tmp.delete()
        }
    }

    private fun sanitizeProxyConfigs(list: List<ProxyConfigEntry>): List<ProxyConfigEntry> {
        val seen = HashSet<String>(minOf(list.size, MAX_STORED_CONFIGS))
        val result = ArrayList<ProxyConfigEntry>(minOf(list.size, MAX_STORED_CONFIGS))
        for (c in list) {
            if (result.size >= MAX_STORED_CONFIGS) break
            val id = c.id.trim()
            val uri = c.uriOrJson.trim()
            if (id.isEmpty() || uri.isEmpty() || !seen.add(uri)) continue
            result.add(
                ProxyConfigEntry(
                    id = id,
                    name = c.name.trim().ifEmpty { "Config" },
                    protocolLabel = c.protocolLabel.trim().ifEmpty { "PROXY" },
                    uriOrJson = uri,
                    pingMs = c.pingMs
                )
            )
        }
        return result
    }

    private fun readProxyConfigs(arr: JSONArray?): List<ProxyConfigEntry> {
        if (arr == null) return emptyList()
        val seen = HashSet<String>()
        return buildList {
            for (i in 0 until arr.length()) {
                if (size >= MAX_STORED_CONFIGS) break
                val o = arr.optJSONObject(i) ?: continue
                val id = o.optString("id").trim()
                val uri = o.optString("uriOrJson").trim()
                if (id.isEmpty() || uri.isEmpty() || !seen.add(uri)) continue
                val name = o.optString("name").trim().ifEmpty { "Config" }
                val proto = o.optString("protocolLabel").trim().ifEmpty { "PROXY" }
                val ping = if (o.has("pingMs") && !o.isNull("pingMs")) o.optLong("pingMs") else null
                add(ProxyConfigEntry(id, name, proto, uri, ping))
            }
        }
    }

    private fun writeProxyConfigs(list: List<ProxyConfigEntry>): JSONArray {
        val arr = JSONArray()
        var count = 0
        for (c in list) {
            if (count >= MAX_STORED_CONFIGS) break
            arr.put(
                JSONObject().apply {
                    put("id", c.id)
                    put("name", c.name)
                    put("protocolLabel", c.protocolLabel)
                    put("uriOrJson", c.uriOrJson)
                    if (c.pingMs != null) {
                        put("pingMs", c.pingMs)
                    }
                }
            )
            count++
        }
        return arr
    }

    private fun readStringMap(obj: JSONObject?): Map<String, String> {
        if (obj == null) return emptyMap()
        val map = linkedMapOf<String, String>()
        val keys = obj.keys()
        while (keys.hasNext()) {
            val k = keys.next()
            val v = obj.optString(k, "").trim()
            if (k.isNotBlank() && v.isNotBlank()) map[k] = v
        }
        return map
    }

    private fun readStringList(arr: JSONArray?): List<String> {
        if (arr == null) return emptyList()
        val seen = linkedSetOf<String>()
        for (i in 0 until arr.length()) {
            val s = arr.optString(i, "").trim()
            if (s.isNotEmpty()) seen.add(s)
        }
        return seen.toList()
    }

    companion object {
        const val MAX_STORED_CONFIGS = 5000
        private const val MAX_CONFIGS_FILE_BYTES = 32L * 1024L * 1024L
        private const val CONFIGS_FILE_NAME = "proxy_configs.json"
        private const val PREF_NAME = "beshkan_prefs"
        private const val KEY_SETTINGS = "settings_json"
        private const val KEY_CUSTOM_GAMES = "custom_games_json"
        private const val KEY_CUSTOM_SOCIAL = "custom_social_json"
    }
}
