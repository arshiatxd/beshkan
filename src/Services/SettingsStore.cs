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
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static string DefaultDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Beshkan");

    public static string DefaultSettingsPath =>
        Path.Combine(DefaultDataDirectory, "settings.json");

    public static string DefaultGamesPath =>
        Path.Combine(DefaultDataDirectory, "games.json");

    public static string DefaultSocialPath =>
        Path.Combine(DefaultDataDirectory, "social.json");

    public static AppSettings LoadSettings(string? filePath = null)
    {
        string path = filePath ?? DefaultSettingsPath;

        try
        {
            if (!File.Exists(path))
            {
                return new AppSettings();
            }

            var info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > 256 * 1024)
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(path, Encoding.UTF8);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (settings == null)
            {
                return new AppSettings();
            }

            SanitizeSettings(settings);
            return settings;
        }
        catch
        {
            return new AppSettings();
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
        if (s.ProxyConfigs == null)
        {
            s.ProxyConfigs = new List<ProxyConfigEntry>();
        }
        else
        {
            var seenUris = new HashSet<string>(StringComparer.Ordinal);
            var cleanConfigs = new List<ProxyConfigEntry>(s.ProxyConfigs.Count);
            foreach (var cfg in s.ProxyConfigs)
            {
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
                    UriOrJson = u
                });
            }
            s.ProxyConfigs = cleanConfigs;
        }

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

    public static void SaveSettings(AppSettings settings, string? filePath = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string path = filePath ?? DefaultSettingsPath;
        AtomicWriteJson(path, settings);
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

    private static void AtomicWriteJson<T>(string filePath, T payload)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string tempPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string json = JsonSerializer.Serialize(payload, JsonOptions);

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
