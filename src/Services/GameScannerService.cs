namespace Beshkan.Services;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Beshkan.Models;

public static class GameScannerService
{
    private static readonly string[] ShallowDriveGameContainers =
    {
        "Games", "Game", "PC Games", "Riot Games", "Epic Games", "SteamLibrary",
        "Steam", "Ubisoft", "Battle.net", "EA Games", "Electronic Arts",
        "XboxGames", "HoYoPlay", "Rockstar Games", "GOG Games"
    };

    private static readonly HashSet<string> GenericExecutableNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Launcher.exe",
        "javaw.exe",
        "java.exe",
        "Client.exe",
        "Shipping.exe",
        "Bootstrapper.exe",
        "CrashReportClient.exe"
    };

    internal static List<string> ParseSteamLibraryPaths(string vdfContent)
    {
        var paths = new List<string>();
        if (string.IsNullOrWhiteSpace(vdfContent))
        {
            return paths;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var matches = Regex.Matches(vdfContent, @"""path""\s+""([^""]+)""", RegexOptions.IgnoreCase);
        foreach (Match m in matches)
        {
            if (m.Success && m.Groups.Count > 1)
            {
                string raw = m.Groups[1].Value.Trim();
                string unescaped = raw.Replace(@"\\", @"\");
                if (!string.IsNullOrWhiteSpace(unescaped) && seen.Add(unescaped))
                {
                    paths.Add(unescaped);
                }
            }
        }

        var oldMatches = Regex.Matches(vdfContent, @"""\d+""\s+""([^""]+)""", RegexOptions.IgnoreCase);
        foreach (Match m in oldMatches)
        {
            if (m.Success && m.Groups.Count > 1)
            {
                string raw = m.Groups[1].Value.Trim();
                if (raw.Contains(':') || raw.Contains('\\') || raw.Contains('/'))
                {
                    string unescaped = raw.Replace(@"\\", @"\");
                    if (!string.IsNullOrWhiteSpace(unescaped) && seen.Add(unescaped))
                    {
                        paths.Add(unescaped);
                    }
                }
            }
        }

        return paths;
    }

    internal static (string Name, string InstallDir)? ParseSteamAppManifest(string acfContent)
    {
        if (string.IsNullOrWhiteSpace(acfContent))
        {
            return null;
        }

        var nameMatch = Regex.Match(acfContent, @"""name""\s+""([^""]+)""", RegexOptions.IgnoreCase);
        var installDirMatch = Regex.Match(acfContent, @"""installdir""\s+""([^""]+)""", RegexOptions.IgnoreCase);

        if (nameMatch.Success && installDirMatch.Success)
        {
            string name = nameMatch.Groups[1].Value.Trim().Replace(@"\\", @"\");
            string installDir = installDirMatch.Groups[1].Value.Trim().Replace(@"\\", @"\");
            if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(installDir))
            {
                return (name, installDir);
            }
        }

        return null;
    }

    internal static string? ExtractSteamAppId(string acfContent, string? fileName = null)
    {
        if (!string.IsNullOrWhiteSpace(acfContent))
        {
            var idMatch = Regex.Match(acfContent, @"""appid""\s+""(\d+)""", RegexOptions.IgnoreCase);
            if (idMatch.Success && idMatch.Groups.Count > 1)
            {
                return idMatch.Groups[1].Value.Trim();
            }
        }

        if (!string.IsNullOrWhiteSpace(fileName))
        {
            var fileMatch = Regex.Match(Path.GetFileName(fileName), @"appmanifest_(\d+)\.acf", RegexOptions.IgnoreCase);
            if (fileMatch.Success && fileMatch.Groups.Count > 1)
            {
                return fileMatch.Groups[1].Value.Trim();
            }
        }

        return null;
    }

    internal static (string DisplayName, string InstallLocation, string LaunchExe)? ParseEpicManifest(string jsonContent)
    {
        if (string.IsNullOrWhiteSpace(jsonContent))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(jsonContent);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? displayName = null;
            string? installLocation = null;
            string? launchExe = null;

            if (root.TryGetProperty("DisplayName", out var nameProp) && nameProp.ValueKind == JsonValueKind.String)
            {
                displayName = nameProp.GetString();
            }
            else if (root.TryGetProperty("displayName", out var nameProp2) && nameProp2.ValueKind == JsonValueKind.String)
            {
                displayName = nameProp2.GetString();
            }

            if (root.TryGetProperty("InstallLocation", out var locProp) && locProp.ValueKind == JsonValueKind.String)
            {
                installLocation = locProp.GetString();
            }
            else if (root.TryGetProperty("installLocation", out var locProp2) && locProp2.ValueKind == JsonValueKind.String)
            {
                installLocation = locProp2.GetString();
            }

            if (root.TryGetProperty("LaunchExecutable", out var exeProp) && exeProp.ValueKind == JsonValueKind.String)
            {
                launchExe = exeProp.GetString();
            }
            else if (root.TryGetProperty("launchExecutable", out var exeProp2) && exeProp2.ValueKind == JsonValueKind.String)
            {
                launchExe = exeProp2.GetString();
            }

            if (!string.IsNullOrWhiteSpace(displayName) &&
                !string.IsNullOrWhiteSpace(installLocation) &&
                !string.IsNullOrWhiteSpace(launchExe))
            {
                return (displayName.Trim(), installLocation.Trim(), launchExe.Trim());
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    public static GameEntry CreateFromPreset(GamePreset preset, string installDir = "", string exePath = "", bool isInstalled = false, bool isPresetImported = true)
    {
        ArgumentNullException.ThrowIfNull(preset);

        return new GameEntry
        {
            Id = preset.Id,
            Name = preset.Name,
            IconKey = preset.IconKey,
            Domains = preset.Domains != null ? new List<string>(preset.Domains) : new List<string>(),
            InstallDirectory = installDir ?? string.Empty,
            ExecutablePath = exePath ?? string.Empty,
            IsInstalled = isInstalled,
            IsPresetImported = isPresetImported,
            IsCustom = false
        };
    }

    public static List<GameEntry> MergeGames(IReadOnlyList<GameEntry> existing, IReadOnlyList<GameEntry> scanned) =>
        MergeEntries(existing, scanned, preserveExistingCustomDomains: true);

    public static List<GameEntry> MergeSocialApps(IReadOnlyList<GameEntry> existing, IReadOnlyList<GameEntry> scanned) =>
        MergeEntries(existing, scanned, preserveExistingCustomDomains: true);

    private static List<GameEntry> MergeEntries(
        IReadOnlyList<GameEntry> existing,
        IReadOnlyList<GameEntry> scanned,
        bool preserveExistingCustomDomains)
    {
        var result = new List<GameEntry>();
        var scannedMap = new Dictionary<string, GameEntry>(StringComparer.OrdinalIgnoreCase);

        if (scanned != null)
        {
            foreach (var s in scanned)
            {
                if (s != null && !string.IsNullOrWhiteSpace(s.Id))
                {
                    scannedMap[s.Id] = s;
                }
            }
        }

        if (existing != null)
        {
            foreach (var entry in existing)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Id))
                {
                    continue;
                }

                if (scannedMap.TryGetValue(entry.Id, out var matching))
                {
                    entry.IsInstalled = matching.IsInstalled;
                    if (!string.IsNullOrWhiteSpace(matching.ExecutablePath))
                    {
                        entry.ExecutablePath = matching.ExecutablePath;
                    }
                    if (!string.IsNullOrWhiteSpace(matching.InstallDirectory))
                    {
                        entry.InstallDirectory = matching.InstallDirectory;
                    }
                    if (!preserveExistingCustomDomains
                        || (entry.Domains == null || entry.Domains.Count == 0))
                    {
                        if (matching.Domains != null && matching.Domains.Count > 0)
                        {
                            entry.Domains = new List<string>(matching.Domains);
                        }
                    }
                    scannedMap.Remove(entry.Id);
                }
                else
                {
                    if (!entry.IsCustom &&
                        (string.IsNullOrWhiteSpace(entry.ExecutablePath) || !File.Exists(entry.ExecutablePath)))
                    {
                        entry.IsInstalled = false;
                    }
                }

                result.Add(entry);
            }
        }

        foreach (var remaining in scannedMap.Values)
        {
            result.Add(remaining);
        }

        return result;
    }

    public static async Task<List<GameEntry>> ScanInstalledGamesAsync(CancellationToken token)
    {
        return await Task.Run(() =>
        {
            var found = new Dictionary<string, GameEntry>(StringComparer.OrdinalIgnoreCase);

            void AddIfMatch(GamePreset preset, string installDir, string exePath)
            {
                if (!found.TryGetValue(preset.Id, out var existing))
                {
                    found[preset.Id] = CreateFromPreset(preset, installDir, exePath, true, true);
                }
                else if (string.IsNullOrWhiteSpace(existing.ExecutablePath) && !string.IsNullOrWhiteSpace(exePath))
                {
                    existing.ExecutablePath = exePath;
                    if (!string.IsNullOrWhiteSpace(installDir))
                    {
                        existing.InstallDirectory = installDir;
                    }
                }
            }

            ScanSteam(found, AddIfMatch, token);
            if (token.IsCancellationRequested) return found.Values.ToList();

            ScanRiot(found, AddIfMatch, token);
            if (token.IsCancellationRequested) return found.Values.ToList();

            ScanEpic(found, AddIfMatch, token);
            if (token.IsCancellationRequested) return found.Values.ToList();

            ScanRockstar(found, AddIfMatch, token);
            if (token.IsCancellationRequested) return found.Values.ToList();

            ScanUbisoftAndGog(found, AddIfMatch, token);
            if (token.IsCancellationRequested) return found.Values.ToList();

            ScanMinecraft(found, AddIfMatch, token);
            if (token.IsCancellationRequested) return found.Values.ToList();

            ScanRegistryUninstall(found, AddIfMatch, token);
            if (token.IsCancellationRequested) return found.Values.ToList();

            ScanCommonDirectories(found, AddIfMatch, token);
            if (token.IsCancellationRequested) return found.Values.ToList();

            ScanFixedDriveGameFolders(found, AddIfMatch, token);
            if (token.IsCancellationRequested) return found.Values.ToList();

            ScanDesktopAndStartMenuShortcuts(found, AddIfMatch, token);

            return found.Values.ToList();
        }, token).ConfigureAwait(false);
    }

    public static async Task<List<GameEntry>> ScanInstalledSocialAppsAsync(CancellationToken token)
    {
        return await Task.Run(() =>
        {
            var found = new Dictionary<string, GameEntry>(StringComparer.OrdinalIgnoreCase);

            foreach (var preset in BypassCatalog.SocialPresets)
            {
                found[preset.Id] = CreateFromPreset(preset, string.Empty, string.Empty, isInstalled: false, isPresetImported: true);
            }

            string[] baseDirectories =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            };

            foreach (var baseDir in baseDirectories)
            {
                if (token.IsCancellationRequested) break;
                if (string.IsNullOrWhiteSpace(baseDir) || !Directory.Exists(baseDir)) continue;

                foreach (var preset in BypassCatalog.SocialPresets)
                {
                    if (preset.ExecutableNames.Count == 0 || preset.FolderHints == null) continue;
                    var existing = found[preset.Id];
                    if (existing.IsInstalled && !string.IsNullOrWhiteSpace(existing.ExecutablePath)) continue;

                    foreach (var hint in preset.FolderHints)
                    {
                        if (string.IsNullOrWhiteSpace(hint)) continue;
                        string candidateDir = Path.Combine(baseDir, hint);
                        if (Directory.Exists(candidateDir) &&
                            TryFindPresetExecutableDeep(candidateDir, preset.ExecutableNames, false, 3, out string exePath))
                        {
                            existing.IsInstalled = true;
                            existing.ExecutablePath = exePath;
                            existing.InstallDirectory = candidateDir;
                            break;
                        }
                    }
                }
            }

            ScanSocialShortcuts(found, token);
            return found.Values.ToList();
        }, token).ConfigureAwait(false);
    }

    private static void ScanSocialShortcuts(Dictionary<string, GameEntry> found, CancellationToken token)
    {
        string[] shortcutRoots =
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Start Menu", "Programs"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "Start Menu", "Programs")
        };

        foreach (string root in shortcutRoots)
        {
            if (token.IsCancellationRequested || string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            try
            {
                foreach (string file in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
                {
                    if (token.IsCancellationRequested) return;
                    if (!file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) &&
                        !file.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var info = GameAnalyzerService.ResolveShortcut(file);
                    if (info == null) continue;

                    string targetExe = info.TargetExecutable;
                    string exeName = !string.IsNullOrWhiteSpace(targetExe) ? Path.GetFileName(targetExe) : string.Empty;
                    foreach (var preset in BypassCatalog.SocialPresets)
                    {
                        if (preset.ExecutableNames.Count == 0) continue;
                        bool matchedExe = !string.IsNullOrWhiteSpace(exeName) &&
                            preset.ExecutableNames.Any(n => string.Equals(n, exeName, StringComparison.OrdinalIgnoreCase));
                        if (!matchedExe) continue;

                        var entry = found[preset.Id];
                        if (!entry.IsInstalled || string.IsNullOrWhiteSpace(entry.ExecutablePath))
                        {
                            entry.IsInstalled = true;
                            entry.ExecutablePath = targetExe;
                            entry.InstallDirectory = Path.GetDirectoryName(targetExe) ?? string.Empty;
                        }
                    }
                }
            }
            catch
            {
            }
        }
    }

    private static void ScanSteam(Dictionary<string, GameEntry> found, Action<GamePreset, string, string> addIfMatch, CancellationToken token)
    {
        string? steamPath = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            steamPath = key?.GetValue("SteamPath") as string;
        }
        catch
        {
        }

        if (string.IsNullOrEmpty(steamPath))
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
                steamPath = key?.GetValue("InstallPath") as string;
            }
            catch
            {
            }
        }

        if (string.IsNullOrEmpty(steamPath))
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Valve\Steam");
                steamPath = key?.GetValue("InstallPath") as string;
            }
            catch
            {
            }
        }

        if (string.IsNullOrEmpty(steamPath))
        {
            return;
        }

        steamPath = steamPath.Replace('/', '\\');

        var steamPreset = BypassCatalog.FindPresetById("steam");
        if (steamPreset != null && Directory.Exists(steamPath))
        {
            string exe = Path.Combine(steamPath, "steam.exe");
            if (File.Exists(exe))
            {
                addIfMatch(steamPreset, steamPath, exe);
            }
        }

        string vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        var libraryPaths = new List<string>();
        if (File.Exists(vdfPath))
        {
            try
            {
                string vdfText = File.ReadAllText(vdfPath);
                libraryPaths.AddRange(ParseSteamLibraryPaths(vdfText));
            }
            catch
            {
            }
        }

        if (!libraryPaths.Any(p => string.Equals(p, steamPath, StringComparison.OrdinalIgnoreCase)))
        {
            libraryPaths.Add(steamPath);
        }

        foreach (var lib in libraryPaths)
        {
            if (token.IsCancellationRequested) return;

            string steamAppsDir = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(steamAppsDir))
            {
                continue;
            }

            try
            {
                var acfFiles = Directory.GetFiles(steamAppsDir, "appmanifest_*.acf");
                foreach (var acf in acfFiles)
                {
                    if (token.IsCancellationRequested) return;

                    try
                    {
                        string acfText = File.ReadAllText(acf);
                        string? appId = ExtractSteamAppId(acfText, acf);
                        var manifest = ParseSteamAppManifest(acfText);

                        string commonDir = manifest != null
                            ? Path.Combine(steamAppsDir, "common", manifest.Value.InstallDir)
                            : string.Empty;

                        var appIdPreset = BypassCatalog.FindPresetBySteamAppId(appId);
                        if (appIdPreset != null)
                        {
                            TryFindPresetExecutableDeep(commonDir, appIdPreset.ExecutableNames, false, 3, out string deepExe);
                            addIfMatch(appIdPreset, commonDir, deepExe);
                            continue;
                        }

                        if (manifest != null)
                        {
                            string name = manifest.Value.Name;
                            string installDirName = manifest.Value.InstallDir;

                            foreach (var preset in BypassCatalog.GamePresets)
                            {
                                if (MatchesPreset(preset, name, installDirName, commonDir, out string exePath))
                                {
                                    addIfMatch(preset, commonDir, exePath);
                                }
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }
    }

    private static void ScanRiot(Dictionary<string, GameEntry> found, Action<GamePreset, string, string> addIfMatch, CancellationToken token)
    {
        if (token.IsCancellationRequested) return;

        var riotRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"C:\Riot Games"
        };

        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                {
                    string candidate = Path.Combine(drive.RootDirectory.FullName, "Riot Games");
                    if (Directory.Exists(candidate))
                    {
                        riotRoots.Add(candidate);
                    }
                }
            }
        }
        catch
        {
        }

        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string riotInstallsJson = Path.Combine(programData, "Riot Games", "RiotClientInstalls.json");
        if (File.Exists(riotInstallsJson))
        {
            try
            {
                string json = File.ReadAllText(riotInstallsJson);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    CollectJsonStrings(doc.RootElement, path =>
                    {
                        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                        {
                            string? dir = Path.GetDirectoryName(path);
                            string? parent = !string.IsNullOrEmpty(dir) ? Path.GetDirectoryName(dir) : null;
                            if (!string.IsNullOrEmpty(parent))
                            {
                                riotRoots.Add(parent);
                            }
                        }
                    });
                }
            }
            catch
            {
            }
        }

        foreach (string riotRoot in riotRoots)
        {
            if (token.IsCancellationRequested || !Directory.Exists(riotRoot)) continue;

            var valPreset = BypassCatalog.FindPresetById("valorant");
            if (valPreset != null)
            {
                string valDir = Path.Combine(riotRoot, "VALORANT", "live");
                if (Directory.Exists(valDir))
                {
                    TryFindPresetExecutableDeep(valDir, valPreset.ExecutableNames, false, 3, out string resolved);
                    addIfMatch(valPreset, valDir, resolved);
                }
            }

            var lolPreset = BypassCatalog.FindPresetById("lol");
            if (lolPreset != null)
            {
                string lolDir = Path.Combine(riotRoot, "League of Legends");
                if (Directory.Exists(lolDir))
                {
                    TryFindPresetExecutableDeep(lolDir, lolPreset.ExecutableNames, false, 2, out string resolved);
                    addIfMatch(lolPreset, lolDir, resolved);
                }
            }
        }
    }

    private static void CollectJsonStrings(JsonElement element, Action<string> onValue)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            string? val = element.GetString();
            if (!string.IsNullOrWhiteSpace(val))
            {
                onValue(val);
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                CollectJsonStrings(prop.Value, onValue);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                CollectJsonStrings(item, onValue);
            }
        }
    }

    private static void ScanEpic(Dictionary<string, GameEntry> found, Action<GamePreset, string, string> addIfMatch, CancellationToken token)
    {
        if (token.IsCancellationRequested) return;

        var epicPreset = BypassCatalog.FindPresetById("epic");
        if (epicPreset != null)
        {
            string[] epicRoots =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Epic Games"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Epic Games")
            };

            foreach (string root in epicRoots)
            {
                if (!Directory.Exists(root)) continue;
                string portalExe = Path.Combine(root, "Launcher", "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe");
                if (File.Exists(portalExe))
                {
                    addIfMatch(epicPreset, root, portalExe);
                    break;
                }

                if (TryFindPresetExecutableDeep(root, epicPreset.ExecutableNames, false, 4, out string deepEpicExe))
                {
                    addIfMatch(epicPreset, root, deepEpicExe);
                    break;
                }
            }
        }

        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string manifestsDir = Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(manifestsDir))
        {
            return;
        }

        try
        {
            var files = Directory.GetFiles(manifestsDir, "*.item");
            foreach (var file in files)
            {
                if (token.IsCancellationRequested) return;

                try
                {
                    string json = File.ReadAllText(file);
                    var manifest = ParseEpicManifest(json);
                    if (manifest != null)
                    {
                        string name = manifest.Value.DisplayName;
                        string loc = manifest.Value.InstallLocation;
                        string exe = Path.Combine(loc, manifest.Value.LaunchExe);

                        foreach (var preset in BypassCatalog.GamePresets)
                        {
                            if (MatchesPreset(preset, name, loc, loc, out string fallbackExe))
                            {
                                string resolved = File.Exists(exe) ? exe : fallbackExe;
                                addIfMatch(preset, loc, resolved);
                            }
                        }
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
    }

    private static void ScanRockstar(Dictionary<string, GameEntry> found, Action<GamePreset, string, string> addIfMatch, CancellationToken token)
    {
        if (token.IsCancellationRequested) return;

        var rockstarPreset = BypassCatalog.FindPresetById("rockstar");
        if (rockstarPreset == null) return;

        string[] regKeys =
        {
            @"SOFTWARE\WOW6432Node\Rockstar Games\Launcher",
            @"SOFTWARE\Rockstar Games\Launcher",
            @"SOFTWARE\WOW6432Node\Rockstar Games\Rockstar Games Social Club"
        };

        foreach (string regPath in regKeys)
        {
            if (token.IsCancellationRequested) return;
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(regPath);
                string? installFolder = key?.GetValue("InstallFolder") as string;
                if (!string.IsNullOrWhiteSpace(installFolder) && Directory.Exists(installFolder))
                {
                    if (TryFindPresetExecutableDeep(installFolder, rockstarPreset.ExecutableNames, false, 3, out string exePath))
                    {
                        addIfMatch(rockstarPreset, installFolder, exePath);
                        return;
                    }
                }
            }
            catch
            {
            }
        }

        string[] defaultRoots =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Rockstar Games", "Launcher"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Rockstar Games", "Launcher")
        };

        foreach (string root in defaultRoots)
        {
            if (Directory.Exists(root) &&
                TryFindPresetExecutableDeep(root, rockstarPreset.ExecutableNames, false, 2, out string exePath))
            {
                addIfMatch(rockstarPreset, root, exePath);
                return;
            }
        }
    }

    private static void ScanUbisoftAndGog(Dictionary<string, GameEntry> found, Action<GamePreset, string, string> addIfMatch, CancellationToken token)
    {
        if (token.IsCancellationRequested) return;

        string[] ubisoftKeys =
        {
            @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs",
            @"SOFTWARE\Ubisoft\Launcher\Installs"
        };

        foreach (string regPath in ubisoftKeys)
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(regPath);
                if (key == null) continue;

                foreach (string subName in key.GetSubKeyNames())
                {
                    if (token.IsCancellationRequested) return;
                    using var sub = key.OpenSubKey(subName);
                    string? dir = sub?.GetValue("InstallDir") as string;
                    if (string.IsNullOrWhiteSpace(dir)) continue;

                    dir = dir.Replace('/', '\\').TrimEnd('\\');
                    string folderName = Path.GetFileName(dir);
                    foreach (var preset in BypassCatalog.GamePresets)
                    {
                        if (MatchesPreset(preset, folderName, folderName, dir, out string exe))
                        {
                            addIfMatch(preset, dir, exe);
                        }
                    }
                }
            }
            catch
            {
            }
        }

        try
        {
            using var gogGames = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
            if (gogGames != null)
            {
                foreach (string subName in gogGames.GetSubKeyNames())
                {
                    if (token.IsCancellationRequested) return;
                    using var sub = gogGames.OpenSubKey(subName);
                    string? gameName = sub?.GetValue("gameName") as string;
                    string? dir = sub?.GetValue("path") as string;
                    string? exe = sub?.GetValue("exe") as string;
                    if (string.IsNullOrWhiteSpace(gameName) && string.IsNullOrWhiteSpace(dir)) continue;

                    foreach (var preset in BypassCatalog.GamePresets)
                    {
                        if (MatchesPreset(preset, gameName ?? string.Empty, dir ?? string.Empty, dir ?? string.Empty, out string fallbackExe))
                        {
                            string resolved = (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe)) ? exe : fallbackExe;
                            addIfMatch(preset, dir ?? string.Empty, resolved);
                        }
                    }
                }
            }
        }
        catch
        {
        }
    }

    private static void ScanMinecraft(Dictionary<string, GameEntry> found, Action<GamePreset, string, string> addIfMatch, CancellationToken token)
    {
        if (token.IsCancellationRequested) return;

        var mcPreset = BypassCatalog.FindPresetById("minecraft");
        if (mcPreset == null || found.ContainsKey(mcPreset.Id))
        {
            return;
        }

        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string mcDir = Path.Combine(appData, ".minecraft");
        if (Directory.Exists(mcDir))
        {
            addIfMatch(mcPreset, mcDir, string.Empty);
            return;
        }

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string packagesDir = Path.Combine(localAppData, "Packages");
        if (Directory.Exists(packagesDir))
        {
            try
            {
                var dirs = Directory.GetDirectories(packagesDir, "Microsoft.4297127D64EC6*");
                if (dirs.Length > 0)
                {
                    addIfMatch(mcPreset, dirs[0], string.Empty);
                }
            }
            catch
            {
            }
        }
    }

    private static void ScanRegistryUninstall(Dictionary<string, GameEntry> found, Action<GamePreset, string, string> addIfMatch, CancellationToken token)
    {
        if (token.IsCancellationRequested) return;

        string[] registryPaths =
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        };

        foreach (var regPath in registryPaths)
        {
            if (token.IsCancellationRequested) return;

            ScanRegistrySubkeys(Registry.LocalMachine, regPath, found, addIfMatch, token);
        }

        ScanRegistrySubkeys(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall", found, addIfMatch, token);
    }

    private static void ScanRegistrySubkeys(RegistryKey rootKey, string subKeyPath, Dictionary<string, GameEntry> found, Action<GamePreset, string, string> addIfMatch, CancellationToken token)
    {
        try
        {
            using var key = rootKey.OpenSubKey(subKeyPath);
            if (key == null) return;

            foreach (var subName in key.GetSubKeyNames())
            {
                if (token.IsCancellationRequested) return;

                try
                {
                    using var subKey = key.OpenSubKey(subName);
                    if (subKey == null) continue;

                    string? displayName = subKey.GetValue("DisplayName") as string;
                    string? installLocation = subKey.GetValue("InstallLocation") as string;
                    string? displayIcon = subKey.GetValue("DisplayIcon") as string;

                    if (string.IsNullOrWhiteSpace(displayName)) continue;

                    foreach (var preset in BypassCatalog.GamePresets)
                    {
                        if (found.TryGetValue(preset.Id, out var already) && !string.IsNullOrWhiteSpace(already.ExecutablePath))
                        {
                            continue;
                        }

                        if (MatchesPreset(preset, displayName, installLocation ?? string.Empty, installLocation ?? string.Empty, out string exePath))
                        {
                            string resolvedExe = exePath;
                            if (string.IsNullOrEmpty(resolvedExe) && !string.IsNullOrWhiteSpace(displayIcon))
                            {
                                string cleanIcon = displayIcon.Split(',')[0].Trim('"');
                                if (File.Exists(cleanIcon) && cleanIcon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                                {
                                    resolvedExe = cleanIcon;
                                }
                            }

                            addIfMatch(preset, installLocation ?? string.Empty, resolvedExe);
                        }
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
    }

    private static void ScanCommonDirectories(Dictionary<string, GameEntry> found, Action<GamePreset, string, string> addIfMatch, CancellationToken token)
    {
        if (token.IsCancellationRequested) return;

        string[] baseDirectories =
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        };

        foreach (var baseDir in baseDirectories)
        {
            if (token.IsCancellationRequested) return;
            if (string.IsNullOrWhiteSpace(baseDir) || !Directory.Exists(baseDir)) continue;

            foreach (var preset in BypassCatalog.GamePresets)
            {
                if (found.TryGetValue(preset.Id, out var existing) && !string.IsNullOrWhiteSpace(existing.ExecutablePath))
                {
                    continue;
                }
                if (preset.FolderHints == null) continue;

                foreach (var hint in preset.FolderHints)
                {
                    if (string.IsNullOrWhiteSpace(hint)) continue;

                    string candidateDir = Path.Combine(baseDir, hint);
                    if (Directory.Exists(candidateDir))
                    {
                        TryFindPresetExecutableDeep(candidateDir, preset.ExecutableNames, false, 4, out string foundExe);
                        addIfMatch(preset, candidateDir, foundExe);
                        break;
                    }
                }
            }
        }
    }

    private static void ScanFixedDriveGameFolders(Dictionary<string, GameEntry> found, Action<GamePreset, string, string> addIfMatch, CancellationToken token)
    {
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (token.IsCancellationRequested) return;
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;

                foreach (string container in ShallowDriveGameContainers)
                {
                    if (token.IsCancellationRequested) return;
                    string root = Path.Combine(drive.RootDirectory.FullName, container);
                    if (!Directory.Exists(root)) continue;

                    MatchDirectoryAgainstPresets(root, addIfMatch);

                    try
                    {
                        foreach (string subDir in Directory.EnumerateDirectories(root))
                        {
                            if (token.IsCancellationRequested) return;
                            MatchDirectoryAgainstPresets(subDir, addIfMatch);
                        }
                    }
                    catch
                    {
                    }
                }
            }
        }
        catch
        {
        }
    }

    private static void MatchDirectoryAgainstPresets(string directoryPath, Action<GamePreset, string, string> addIfMatch)
    {
        string folderName = Path.GetFileName(directoryPath);
        if (string.IsNullOrWhiteSpace(folderName)) return;

        foreach (var preset in BypassCatalog.GamePresets)
        {
            if (MatchesPreset(preset, folderName, folderName, directoryPath, out string exePath))
            {
                addIfMatch(preset, directoryPath, exePath);
            }
        }
    }

    private static void ScanDesktopAndStartMenuShortcuts(Dictionary<string, GameEntry> found, Action<GamePreset, string, string> addIfMatch, CancellationToken token)
    {
        var shortcutRoots = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs")
        };

        var shortcutFiles = new List<string>();
        foreach (string root in shortcutRoots)
        {
            if (token.IsCancellationRequested) return;
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;

            CollectShortcutFilesBounded(root, shortcutFiles, 250);
        }

        foreach (string file in shortcutFiles)
        {
            if (token.IsCancellationRequested) return;

            var info = GameAnalyzerService.ResolveShortcut(file);
            if (info == null) continue;

            if (!string.IsNullOrWhiteSpace(info.SteamAppId))
            {
                var steamMatch = BypassCatalog.FindPresetBySteamAppId(info.SteamAppId);
                if (steamMatch != null)
                {
                    string dir = !string.IsNullOrWhiteSpace(info.TargetExecutable)
                        ? (Path.GetDirectoryName(info.TargetExecutable) ?? string.Empty)
                        : string.Empty;
                    addIfMatch(steamMatch, dir, info.TargetExecutable);
                    continue;
                }
            }

            string targetDir = !string.IsNullOrWhiteSpace(info.TargetExecutable)
                ? (Path.GetDirectoryName(info.TargetExecutable) ?? string.Empty)
                : string.Empty;
            string exeName = !string.IsNullOrWhiteSpace(info.TargetExecutable)
                ? Path.GetFileName(info.TargetExecutable)
                : string.Empty;

            foreach (var preset in BypassCatalog.GamePresets)
            {
                if (!string.IsNullOrWhiteSpace(exeName) &&
                    !GenericExecutableNames.Contains(exeName) &&
                    preset.ExecutableNames.Any(e => string.Equals(e, exeName, StringComparison.OrdinalIgnoreCase)))
                {
                    addIfMatch(preset, targetDir, info.TargetExecutable);
                    break;
                }

                if (MatchesPreset(preset, info.DisplayName, info.DisplayName, targetDir, out string resolvedExe))
                {
                    string finalExe = File.Exists(info.TargetExecutable) ? info.TargetExecutable : resolvedExe;
                    addIfMatch(preset, targetDir, finalExe);
                    break;
                }
            }
        }
    }

    private static void CollectShortcutFilesBounded(string rootDir, List<string> targetList, int maxTotal)
    {
        if (targetList.Count >= maxTotal) return;

        try
        {
            foreach (string file in Directory.EnumerateFiles(rootDir))
            {
                if (targetList.Count >= maxTotal) return;
                if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                    file.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                {
                    targetList.Add(file);
                }
            }

            foreach (string sub in Directory.EnumerateDirectories(rootDir))
            {
                if (targetList.Count >= maxTotal) return;
                try
                {
                    foreach (string file in Directory.EnumerateFiles(sub))
                    {
                        if (targetList.Count >= maxTotal) return;
                        if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                            file.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                        {
                            targetList.Add(file);
                        }
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
    }

    internal static bool TryFindPresetExecutable(string directoryPath, IReadOnlyList<string>? executableNames, bool excludeGenericNames, out string exePath)
    {
        return TryFindPresetExecutableDeep(directoryPath, executableNames, excludeGenericNames, 0, out exePath);
    }

    internal static bool TryFindPresetExecutableDeep(string directoryPath, IReadOnlyList<string>? executableNames, bool excludeGenericNames, int maxDepth, out string exePath)
    {
        exePath = string.Empty;
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath) || executableNames == null)
        {
            return false;
        }

        foreach (var exeName in executableNames)
        {
            if (string.IsNullOrWhiteSpace(exeName))
            {
                continue;
            }

            string trimmed = exeName.Trim();
            if (excludeGenericNames && GenericExecutableNames.Contains(trimmed))
            {
                continue;
            }

            string candidate = Path.Combine(directoryPath, trimmed);
            if (File.Exists(candidate))
            {
                exePath = candidate;
                return true;
            }
        }

        if (maxDepth > 0)
        {
            try
            {
                foreach (string subDir in Directory.EnumerateDirectories(directoryPath))
                {
                    if (TryFindPresetExecutableDeep(subDir, executableNames, excludeGenericNames, maxDepth - 1, out exePath))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
        }

        return false;
    }

    internal static bool MatchesPreset(GamePreset preset, string displayName, string folderHint, string directoryPath, out string exePath)
    {
        exePath = string.Empty;

        bool nameMatch = !string.IsNullOrWhiteSpace(displayName) &&
            (displayName.Contains(preset.Name, StringComparison.OrdinalIgnoreCase) ||
             preset.Name.Contains(displayName, StringComparison.OrdinalIgnoreCase));

        bool folderMatch = false;
        if (preset.FolderHints != null)
        {
            foreach (var hint in preset.FolderHints)
            {
                if (!string.IsNullOrWhiteSpace(hint))
                {
                    if ((!string.IsNullOrWhiteSpace(folderHint) && folderHint.Contains(hint, StringComparison.OrdinalIgnoreCase)) ||
                        (!string.IsNullOrWhiteSpace(directoryPath) && directoryPath.Contains(hint, StringComparison.OrdinalIgnoreCase)))
                    {
                        folderMatch = true;
                        break;
                    }
                }
            }
        }

        if (nameMatch || folderMatch)
        {
            if (!string.IsNullOrWhiteSpace(directoryPath) && Directory.Exists(directoryPath))
            {
                TryFindPresetExecutableDeep(directoryPath, preset.ExecutableNames, false, 2, out exePath);
                return true;
            }
            else if (nameMatch)
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(directoryPath) && Directory.Exists(directoryPath))
        {
            if (TryFindPresetExecutableDeep(directoryPath, preset.ExecutableNames, true, 2, out exePath))
            {
                return true;
            }
        }

        return false;
    }
}
