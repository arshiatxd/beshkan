namespace Beshkan.Services;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Beshkan.Models;

public static class SettingsStore
{
    public const int MaxStoredConfigs = 5000;

    private const long MaxSettingsFileBytes = 16 * 1024 * 1024;
    private const long MaxConfigsFileBytes = 32 * 1024 * 1024;

    private static readonly object SaveLock = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    private static readonly JsonSerializerOptions CompactJsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string DefaultDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Beshkan");

    public static string DefaultSettingsPath =>
        Path.Combine(DefaultDataDirectory, "settings.json");

    public static string DefaultConfigsPath =>
        Path.Combine(DefaultDataDirectory, "configs.json");

    public static string DefaultGamesPath =>
        Path.Combine(DefaultDataDirectory, "games.json");

    public static string DefaultSocialPath =>
        Path.Combine(DefaultDataDirectory, "social.json");

    private static string ResolveConfigsPath(string? settingsFilePath)
    {
        if (string.IsNullOrWhiteSpace(settingsFilePath))
        {
            return DefaultConfigsPath;
        }
        string dir = Path.GetDirectoryName(settingsFilePath) ?? string.Empty;
        string stem = Path.GetFileNameWithoutExtension(settingsFilePath);
        return Path.Combine(dir, stem + ".configs.json");
    }

    public static AppSettings LoadSettings(string? filePath = null)
    {
        string path = filePath ?? DefaultSettingsPath;
        string configsPath = ResolveConfigsPath(filePath);

        try
        {
            AppSettings settings;
            if (!File.Exists(path))
            {
                settings = new AppSettings();
            }
            else
            {
                var info = new FileInfo(path);
                if (info.Length <= 0 || info.Length > MaxSettingsFileBytes)
                {
                    settings = new AppSettings();
                }
                else
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                }
            }

            bool configsFileExists = File.Exists(configsPath);
            if (configsFileExists)
            {
                var sidecarConfigs = LoadConfigsFile(configsPath);
                if (sidecarConfigs.Count > 0 || settings.ProxyConfigs == null || settings.ProxyConfigs.Count == 0)
                {
                    settings.ProxyConfigs = sidecarConfigs;
                }
            }

            SanitizeSettings(settings);

            if (!configsFileExists && filePath == null && settings.ProxyConfigs.Count > 0)
            {
                try
                {
                    SaveSettings(settings, null);
                }
                catch
                {
                }
            }

            return settings;
        }
        catch
        {
            return new AppSettings();
        }
    }

    private static List<ProxyConfigEntry> LoadConfigsFile(string configsPath)
    {
        try
        {
            if (!File.Exists(configsPath))
            {
                return new List<ProxyConfigEntry>();
            }
            var info = new FileInfo(configsPath);
            if (info.Length <= 0 || info.Length > MaxConfigsFileBytes)
            {
                return new List<ProxyConfigEntry>();
            }
            string json = File.ReadAllText(configsPath, Encoding.UTF8);
            return JsonSerializer.Deserialize<List<ProxyConfigEntry>>(json, CompactJsonOptions) ?? new List<ProxyConfigEntry>();
        }
        catch
        {
            return new List<ProxyConfigEntry>();
        }
    }

    private static void SanitizeSettings(AppSettings s)
    {
        if (!Enum.IsDefined(typeof(ThemeMode), s.ThemeMode))
        {
            s.ThemeMode = ThemeMode.Light;
        }

        var defaultSettings = new AppSettings();

        if (!ThemePalette.TryParseHex(s.TitleBarHex, out _))
        {
            s.TitleBarHex = defaultSettings.TitleBarHex;
        }
        if (!ThemePalette.TryParseHex(s.MainBackgroundHex, out _))
        {
            s.MainBackgroundHex = defaultSettings.MainBackgroundHex;
        }
        if (!ThemePalette.TryParseHex(s.SidebarHex, out _))
        {
            s.SidebarHex = defaultSettings.SidebarHex;
        }
        if (!ThemePalette.TryParseHex(s.ControlSurfaceHex, out _))
        {
            s.ControlSurfaceHex = defaultSettings.ControlSurfaceHex;
        }
        if (!ThemePalette.TryParseHex(s.AccentTextHex, out _))
        {
            s.AccentTextHex = defaultSettings.AccentTextHex;
        }
        if (!ThemePalette.TryParseHex(s.HandSkinHex, out _))
        {
            s.HandSkinHex = defaultSettings.HandSkinHex;
        }

        s.Language = string.Equals(s.Language?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? "en" : "fa";
        s.FontFamilyName ??= string.Empty;
        if (double.IsNaN(s.FontScale) || double.IsInfinity(s.FontScale) || s.FontScale <= 0)
        {
            s.FontScale = 1.0;
        }
        else
        {
            s.FontScale = Math.Clamp(s.FontScale, 0.80, 1.35);
        }

        s.SelectedGameId ??= string.Empty;

        if (s.SelectedGameIds == null)
        {
            s.SelectedGameIds = new List<string>();
        }
        else
        {
            var sanitizedGameIds = new List<string>(s.SelectedGameIds.Count);
            var seenGameIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawId in s.SelectedGameIds)
            {
                if (!string.IsNullOrWhiteSpace(rawId))
                {
                    string trimmed = rawId.Trim();
                    if (seenGameIds.Add(trimmed))
                    {
                        sanitizedGameIds.Add(trimmed);
                    }
                }
            }
            s.SelectedGameIds = sanitizedGameIds;
        }

        if (s.SelectedGameIds.Count == 0 && !string.IsNullOrWhiteSpace(s.SelectedGameId))
        {
            s.SelectedGameIds.Add(s.SelectedGameId.Trim());
        }

        s.SelectedGameId = s.SelectedGameIds.Count > 0 ? s.SelectedGameIds[0] : string.Empty;

        if (s.SelectedSocialIds == null)
        {
            s.SelectedSocialIds = new List<string>();
        }
        else
        {
            var sanitizedIds = new List<string>(s.SelectedSocialIds.Count);
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawId in s.SelectedSocialIds)
            {
                if (!string.IsNullOrWhiteSpace(rawId))
                {
                    string trimmed = rawId.Trim();
                    if (seenIds.Add(trimmed))
                    {
                        sanitizedIds.Add(trimmed);
                    }
                }
            }
            s.SelectedSocialIds = sanitizedIds;
        }

        s.ActiveProxyId ??= string.Empty;
        s.ProxyConfigs = SanitizeProxyConfigs(s.ProxyConfigs);

        s.SelectedIspId = string.IsNullOrWhiteSpace(s.SelectedIspId) ? "auto" : s.SelectedIspId.Trim().ToLowerInvariant();
        s.WarpAccountAJson ??= string.Empty;
        s.WarpAccountBJson ??= string.Empty;
        s.WarpEndpointsByIsp = s.WarpEndpointsByIsp == null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(s.WarpEndpointsByIsp, StringComparer.OrdinalIgnoreCase);
        s.RouteBookByIsp = s.RouteBookByIsp == null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(s.RouteBookByIsp, StringComparer.OrdinalIgnoreCase);
    }

    public static List<ProxyConfigEntry> SanitizeProxyConfigs(IEnumerable<ProxyConfigEntry>? rawConfigs)
    {
        if (rawConfigs == null)
        {
            return new List<ProxyConfigEntry>();
        }

        var seenUris = new HashSet<string>(StringComparer.Ordinal);
        var cleanConfigs = new List<ProxyConfigEntry>();
        foreach (var cfg in rawConfigs)
        {
            if (cleanConfigs.Count >= MaxStoredConfigs)
            {
                break;
            }
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.Id) || string.IsNullOrWhiteSpace(cfg.UriOrJson))
            {
                continue;
            }
            string u = cfg.UriOrJson.Trim();
            if (!seenUris.Add(u))
            {
                continue;
            }
            cleanConfigs.Add(new ProxyConfigEntry
            {
                Id = cfg.Id.Trim(),
                Name = string.IsNullOrWhiteSpace(cfg.Name) ? "Config" : cfg.Name.Trim(),
                ProtocolLabel = string.IsNullOrWhiteSpace(cfg.ProtocolLabel) ? "PROXY" : cfg.ProtocolLabel.Trim(),
                UriOrJson = u,
                PingMs = cfg.PingMs
            });
        }
        return cleanConfigs;
    }

    public static void SaveSettings(AppSettings settings, string? filePath = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string path = filePath ?? DefaultSettingsPath;
        string configsPath = ResolveConfigsPath(filePath);
        lock (SaveLock)
        {
            var sanitizedConfigs = SanitizeProxyConfigs(settings.ProxyConfigs);
            settings.ProxyConfigs = sanitizedConfigs;
            AtomicWriteJson(configsPath, sanitizedConfigs, CompactJsonOptions);
            var slim = settings.ShallowClone();
            slim.ProxyConfigs = new List<ProxyConfigEntry>();
            AtomicWriteJson(path, slim, JsonOptions);
        }
    }

    public static List<GameEntry> LoadGames(string? filePath = null)
    {
        var loaded = LoadEntries(filePath ?? DefaultGamesPath);
        MergePresetDomains(loaded, BypassCatalog.GamePresets);
        return loaded;
    }

    public static void SaveGames(IReadOnlyList<GameEntry> games, string? filePath = null)
    {
        ArgumentNullException.ThrowIfNull(games);
        AtomicWriteJson(filePath ?? DefaultGamesPath, games);
    }

    public static List<GameEntry> LoadSocialApps(string? filePath = null)
    {
        string path = filePath ?? DefaultSocialPath;
        if (!File.Exists(path))
        {
            return CreateDefaultSocialEntries();
        }

        var loaded = LoadEntries(path);
        if (loaded.Count == 0)
        {
            return CreateDefaultSocialEntries();
        }

        MergePresetDomains(loaded, BypassCatalog.SocialPresets);

        var existingIds = new HashSet<string>(loaded.Select(s => s.Id), StringComparer.OrdinalIgnoreCase);
        foreach (var preset in BypassCatalog.SocialPresets)
        {
            if (!existingIds.Contains(preset.Id))
            {
                loaded.Add(new GameEntry
                {
                    Id = preset.Id,
                    Name = preset.Name,
                    Domains = new List<string>(preset.Domains),
                    IsInstalled = false,
                    IsCustom = false,
                    IsPresetImported = true,
                    IconKey = preset.IconKey
                });
            }
        }

        return loaded;
    }

    private static void MergePresetDomains(List<GameEntry> entries, IReadOnlyList<GamePreset> presets)
    {
        var presetById = new Dictionary<string, GamePreset>(StringComparer.OrdinalIgnoreCase);
        foreach (var preset in presets)
        {
            presetById[preset.Id] = preset;
        }

        foreach (var entry in entries)
        {
            if (entry.IsCustom || string.IsNullOrWhiteSpace(entry.Id))
            {
                continue;
            }

            if (!presetById.TryGetValue(entry.Id, out var preset))
            {
                continue;
            }

            entry.Domains ??= new List<string>();
            var seen = new HashSet<string>(entry.Domains, StringComparer.OrdinalIgnoreCase);
            foreach (var domain in preset.Domains)
            {
                string? norm = DomainListBuilder.NormalizeDomain(domain);
                if (norm != null && seen.Add(norm))
                {
                    entry.Domains.Add(norm);
                }
            }
        }
    }

    public static void SaveSocialApps(IReadOnlyList<GameEntry> socialApps, string? filePath = null)
    {
        ArgumentNullException.ThrowIfNull(socialApps);
        AtomicWriteJson(filePath ?? DefaultSocialPath, socialApps);
    }

    private static List<GameEntry> CreateDefaultSocialEntries()
    {
        var list = new List<GameEntry>(BypassCatalog.SocialPresets.Count);
        foreach (var preset in BypassCatalog.SocialPresets)
        {
            list.Add(new GameEntry
            {
                Id = preset.Id,
                Name = preset.Name,
                Domains = new List<string>(preset.Domains),
                IsInstalled = false,
                IsCustom = false,
                IsPresetImported = true,
                IconKey = preset.IconKey
            });
        }

        return list;
    }

    private static List<GameEntry> LoadEntries(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new List<GameEntry>();
            }

            var info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > 1024 * 1024)
            {
                return new List<GameEntry>();
            }

            string json = File.ReadAllText(path, Encoding.UTF8);
            var list = JsonSerializer.Deserialize<List<GameEntry>>(json, JsonOptions);
            if (list == null)
            {
                return new List<GameEntry>();
            }

            var result = new List<GameEntry>(list.Count);
            foreach (var item in list)
            {
                if (item == null)
                {
                    continue;
                }

                item.Id ??= string.Empty;
                item.Name ??= string.Empty;
                item.ExecutablePath ??= string.Empty;
                item.InstallDirectory ??= string.Empty;
                item.IconKey ??= string.Empty;

                var sanitizedDomains = new List<string>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (item.Domains != null)
                {
                    foreach (var d in item.Domains)
                    {
                        string? norm = DomainListBuilder.NormalizeDomain(d);
                        if (norm != null && seen.Add(norm))
                        {
                            sanitizedDomains.Add(norm);
                        }
                    }
                }

                item.Domains = sanitizedDomains;
                result.Add(item);
            }

            return result;
        }
        catch
        {
            return new List<GameEntry>();
        }
    }

    private static void AtomicWriteJson<T>(string filePath, T payload, JsonSerializerOptions? options = null)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string tempPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string json = JsonSerializer.Serialize(payload, options ?? JsonOptions);

        try
        {
            File.WriteAllText(tempPath, json, new UTF8Encoding(false));
            if (File.Exists(filePath))
            {
                try
                {
                    File.Replace(tempPath, filePath, null);
                }
                catch
                {
                    File.Delete(filePath);
                    File.Move(tempPath, filePath);
                }
            }
            else
            {
                File.Move(tempPath, filePath);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                }
            }
        }
    }
}
