package com.beshkan.app.engine

import android.content.Context
import android.content.Intent
import android.content.pm.ApplicationInfo
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import com.beshkan.app.model.InstalledAppInfo
import com.beshkan.app.model.ManagedAppEntry
import java.io.File
import java.util.Locale

class DeviceAppScanner(private val context: Context) {
    private val pm: PackageManager = context.packageManager

    fun scanGames(customGames: List<ManagedAppEntry>): List<ManagedAppEntry> {
        val installedMap = loadInstalledApps()
        val matchedPackages = mutableSetOf<String>()
        val results = mutableListOf<ManagedAppEntry>()

        for (preset in BypassCatalog.gamePresets) {
            val foundPkgs = preset.packageNames.filter { installedMap.containsKey(it) }
            val engine = foundPkgs.firstNotNullOfOrNull { installedMap[it]?.let { app -> detectGameEngine(app) } }.orEmpty()
            foundPkgs.forEach { matchedPackages.add(it) }
            results.add(
                preset.copy(
                    packageNames = if (foundPkgs.isNotEmpty()) foundPkgs else preset.packageNames,
                    isInstalled = foundPkgs.isNotEmpty(),
                    detectedGameEngine = engine
                )
            )
        }

        for ((pkg, app) in installedMap) {
            if (matchedPackages.contains(pkg)) continue
            if (pkg == context.packageName) continue
            if (BypassCatalog.discordPackages.contains(pkg) || BypassCatalog.browserPackages.contains(pkg)) continue
            val isSocial = BypassCatalog.socialPresets.any { it.packageNames.contains(pkg) }
            if (isSocial) continue

            val engine = detectGameEngine(app)
            val isCategoryGame = isFlaggedAsGame(app)
            val isPublisherGame = BypassCatalog.knownGamePublisherPrefixes.any { pkg.startsWith(it, ignoreCase = true) }
            if (isCategoryGame || engine.isNotEmpty() || isPublisherGame) {
                val label = safeLabel(app)
                if (label.isNotBlank()) {
                    results.add(
                        ManagedAppEntry(
                            id = "dev-$pkg",
                            name = label,
                            packageNames = listOf(pkg),
                            domains = emptyList(),
                            isInstalled = true,
                            isCustom = false,
                            isSocial = false,
                            isPreset = false,
                            routeAllAppTraffic = true,
                            iconKey = pkg,
                            detectedGameEngine = engine
                        )
                    )
                }
            }
        }

        for (custom in customGames) {
            val installed = custom.packageNames.any { installedMap.containsKey(it) }
            results.add(custom.copy(isInstalled = installed))
        }

        return results.sortedWith(
            compareByDescending<ManagedAppEntry> { it.isInstalled }
                .thenByDescending { it.isCustom }
                .thenBy { it.name.lowercase(Locale.US) }
        )
    }

    fun scanSocialApps(customSocial: List<ManagedAppEntry>): List<ManagedAppEntry> {
        val installedMap = loadInstalledApps()
        val results = mutableListOf<ManagedAppEntry>()
        for (preset in BypassCatalog.socialPresets) {
            val foundPkgs = preset.packageNames.filter { installedMap.containsKey(it) }
            results.add(
                preset.copy(
                    packageNames = if (foundPkgs.isNotEmpty()) foundPkgs else preset.packageNames,
                    isInstalled = foundPkgs.isNotEmpty()
                )
            )
        }
        for (custom in customSocial) {
            val installed = custom.packageNames.any { installedMap.containsKey(it) }
            results.add(custom.copy(isInstalled = installed, isSocial = true))
        }
        return results.sortedWith(
            compareByDescending<ManagedAppEntry> { it.isInstalled }
                .thenByDescending { it.isCustom }
                .thenBy { it.name.lowercase(Locale.US) }
        )
    }

    fun listAllLaunchableApps(): List<InstalledAppInfo> {
        val installedMap = loadInstalledApps()
        val presetPkgs = (BypassCatalog.gamePresets + BypassCatalog.socialPresets)
            .flatMap { it.packageNames }.toSet()
        return installedMap.values
            .filter { it.packageName != context.packageName }
            .filter { pm.getLaunchIntentForPackage(it.packageName) != null }
            .map { app ->
                val engine = detectGameEngine(app)
                val isGame = isFlaggedAsGame(app) || engine.isNotEmpty() ||
                    BypassCatalog.knownGamePublisherPrefixes.any { app.packageName.startsWith(it, ignoreCase = true) }
                InstalledAppInfo(
                    packageName = app.packageName,
                    label = safeLabel(app),
                    isGame = isGame,
                    gameEngine = engine,
                    hasActivePreset = presetPkgs.contains(app.packageName)
                )
            }
            .filter { it.label.isNotBlank() }
            .sortedWith(compareByDescending<InstalledAppInfo> { it.isGame }.thenBy { it.label.lowercase(Locale.US) })
    }

    fun getInstalledBrowserPackages(): Set<String> {
        val result = linkedSetOf<String>()
        result.addAll(BypassCatalog.browserPackages)
        try {
            val intent = Intent(Intent.ACTION_VIEW, Uri.parse("https://example.com")).apply {
                addCategory(Intent.CATEGORY_BROWSABLE)
            }
            val resolved = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                pm.queryIntentActivities(intent, PackageManager.ResolveInfoFlags.of(PackageManager.MATCH_ALL.toLong()))
            } else {
                @Suppress("DEPRECATION")
                pm.queryIntentActivities(intent, PackageManager.MATCH_ALL)
            }
            for (info in resolved) {
                val pkg = info.activityInfo?.packageName?.trim().orEmpty()
                if (pkg.isNotEmpty() && pkg != context.packageName) {
                    result.add(pkg)
                }
            }
        } catch (_: Exception) {
        }
        return result
    }

    fun resolveSmartInput(rawInput: String, isSocial: Boolean): Pair<String, List<String>>? {
        val text = rawInput.trim()
        if (text.isEmpty()) return null

        val lower = text.lowercase(Locale.US)
        val pool = if (isSocial) BypassCatalog.socialPresets else BypassCatalog.gamePresets + BypassCatalog.socialPresets
        val matched = pool.firstOrNull {
            it.id.equals(lower, ignoreCase = true) ||
                it.name.lowercase(Locale.US).contains(lower) ||
                it.domains.any { d -> d.contains(lower) }
        }
        if (matched != null && !text.contains('/') && (!text.contains('.') || text.length <= 20)) {
            return matched.name to matched.domains
        }

        val normalized = normalizeDomain(text) ?: return null
        val apex = normalized.removePrefix("www.")
        val display = apex.substringBefore('.')
            .replaceFirstChar { it.uppercase(Locale.US) }
        val domains = when {
            normalized.startsWith("www.") -> listOf(apex, normalized)
            normalized.count { it == '.' } == 1 -> listOf(normalized, "www.$normalized")
            else -> listOf(normalized)
        }.distinct()
        return display to domains
    }

    private fun loadInstalledApps(): Map<String, ApplicationInfo> {
        return try {
            val list = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                pm.getInstalledApplications(PackageManager.ApplicationInfoFlags.of(PackageManager.MATCH_ALL.toLong()))
            } else {
                @Suppress("DEPRECATION")
                pm.getInstalledApplications(PackageManager.MATCH_ALL)
            }
            list.associateBy { it.packageName }
        } catch (_: Exception) {
            emptyMap()
        }
    }

    private fun isFlaggedAsGame(app: ApplicationInfo): Boolean {
        if (app.category == ApplicationInfo.CATEGORY_GAME) return true
        @Suppress("DEPRECATION")
        return (app.flags and ApplicationInfo.FLAG_IS_GAME) != 0
    }

    private fun detectGameEngine(app: ApplicationInfo): String {
        val dirPath = app.nativeLibraryDir ?: return ""
        return try {
            val dir = File(dirPath)
            val files = dir.list() ?: return ""
            for (name in files) {
                val engine = BypassCatalog.gameEngineLibraries[name]
                if (engine != null) return engine
            }
            ""
        } catch (_: Exception) {
            ""
        }
    }

    private fun safeLabel(app: ApplicationInfo): String {
        return try {
            pm.getApplicationLabel(app).toString().trim()
        } catch (_: Exception) {
            app.packageName
        }
    }

    companion object {
        fun normalizeDomain(raw: String): String? {
            var s = raw.trim().lowercase(Locale.US)
            if (s.isEmpty()) return null
            s = s.removePrefix("https://").removePrefix("http://").removePrefix("wss://").removePrefix("ws://")
            s = s.substringBefore('/').substringBefore('?').substringBefore('#').substringBefore(':')
            s = s.trim('.')
            if (s.isEmpty() || !s.contains('.') || s.contains(' ')) return null
            return s
        }
    }
}
