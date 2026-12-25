namespace Beshkan.Services;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Beshkan.Models;

public sealed record ShortcutInfo(
    string DisplayName,
    string TargetExecutable,
    string SteamAppId,
    string RawUrl
);

public sealed record RunningAppInfo(
    string DisplayName,
    string ExecutablePath,
    string ProcessName,
    bool MatchesKnownGame,
    bool HasActiveNetwork = false
);

public sealed record GameAnalysisResult(
    string SuggestedName,
    string ResolvedExecutablePath,
    GamePreset? MatchedPreset,
    List<string> DetectedDomains,
    List<string> DetectedSignals,
    string SummaryMessage
);

public static partial class GameAnalyzerService
{
    private static readonly byte[] LinkClsid =
    {
        0x01, 0x14, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46
    };

    private static readonly HashSet<string> GenericProductNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Unreal Engine", "UnrealEngine", "BootstrapPackagedGame", "UnityPlayer",
        "Electron", "Chromium", "nwjs", "Game", "Launcher", "Client", "Shipping"
    };

    private static readonly HashSet<string> ContainerDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "bin64", "bin32", "binaries", "win64", "win32", "x64", "x86",
        "game", "games", "engine", "retail", "shipping", "release", "live", "app"
    };

    private static readonly HashSet<string> MultiTenantSuffixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "amazonaws.com", "cloudfront.net", "azurewebsites.net", "azureedge.net",
        "herokuapp.com", "appspot.com", "workers.dev", "pages.dev", "github.io",
        "fastly.net", "akamaized.net"
    };

    private static readonly HashSet<string> TwoLabelPublicSuffixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "co.uk", "org.uk", "com.br", "com.au", "co.jp", "co.kr", "com.tr", "com.cn"
    };

    private static readonly HashSet<string> IgnoredVendorDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "microsoft.com", "windows.com", "windowsupdate.com", "live.com", "msn.com",
        "bing.com", "office.com", "aka.ms", "visualstudio.com", "dotnet.microsoft.com",
        "w3.org", "schema.org", "openxmlformats.org", "xmlsoap.org", "ietf.org",
        "unicode.org", "icann.org", "digicert.com", "verisign.com", "sectigo.com",
        "globalsign.com", "comodoca.com", "entrust.net", "thawte.com", "letsencrypt.org",
        "usertrust.com", "identrust.com", "pki.goog", "openssl.org", "curl.se",
        "github.com", "githubusercontent.com", "gitlab.com", "gnu.org", "apache.org",
        "mozilla.org", "khronos.org", "vulkan.org", "nvidia.com", "amd.com", "intel.com",
        "google.com", "googleapis.com", "gstatic.com", "youtube.com", "twitter.com",
        "x.com", "facebook.com", "instagram.com", "reddit.com", "wikipedia.org",
        "sentry.io", "datadoghq.com", "crashlytics.com", "bugsplat.com",
        "example.com", "example.org", "example.net", "localhost.localdomain",
        "discord.com", "discordapp.com"
    };

    private static readonly HashSet<string> IgnoredFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "exe", "dll", "sys", "pak", "bin", "dat", "ini", "cfg", "json", "xml",
        "txt", "log", "png", "jpg", "jpeg", "gif", "webp", "svg", "ico", "ttf",
        "woff", "wav", "mp3", "ogg", "mp4", "zip", "rar", "pdb", "manifest", "html"
    };

    private static readonly HashSet<string> ExcludedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "beshkan", "ciadpi", "beshkanengine", "discordshieldengine", "explorer",
        "applicationframehost", "shellexperiencehost", "searchhost", "startmenuexperiencehost",
        "textinputhost", "systemsettings", "taskmgr", "cmd", "powershell", "pwsh",
        "conhost", "svchost", "dwm", "csrss", "smss", "wininit", "services",
        "lsass", "runtimebroker", "lockapp", "sihost", "ctfmon", "fontdrvhost",
        "smartscreen", "securityhealthsystray", "msedgewebview2", "webview2",
        "steamwebhelper", "gameoverlayui", "epicwebhelper", "epiconlineservicesuserhelper",
        "eosoverlayrenderer-win64-shipping", "eosoverlayrenderer-win32-shipping",
        "riotclientcrashhandler", "vc_redist", "crashpad_handler"
    };

    private static readonly string[] IgnoredProcessSubstrings =
    {
        "webhelper", "userhelper", "overlayrenderer", "crashhandler", "crashreporter",
        "crashpad", "unins", "redist", "subprocess", "updater", "cefsharp"
    };

    private static readonly Lazy<HashSet<string>> KnownGameExecutableStems = new(() =>
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var preset in BypassCatalog.GamePresets)
        {
            foreach (var exe in preset.ExecutableNames)
            {
                string stem = Path.GetFileNameWithoutExtension(exe);
                if (!string.IsNullOrWhiteSpace(stem))
                {
                    set.Add(stem);
                }
            }
        }
        foreach (var preset in BypassCatalog.SocialPresets)
        {
            foreach (var exe in preset.ExecutableNames)
            {
                string stem = Path.GetFileNameWithoutExtension(exe);
                if (!string.IsNullOrWhiteSpace(stem))
                {
                    set.Add(stem);
                }
            }
        }
        return set;
    });

    private static bool IsHelperProcessName(string? procName)
    {
        if (string.IsNullOrWhiteSpace(procName))
        {
            return true;
        }

        if (ExcludedProcessNames.Contains(procName))
        {
            return true;
        }

        foreach (var token in IgnoredProcessSubstrings)
        {
            if (procName.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"(?:https?|wss?)://([a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(?:\.[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)+)", RegexOptions.IgnoreCase)]
    private static partial Regex UrlHostRegex();

    [GeneratedRegex(@"steam://run(?:gameid)?/(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex SteamRunUrlRegex();

    public static ShortcutInfo? ResolveShortcut(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        string ext = Path.GetExtension(filePath);
        string fallbackName = Path.GetFileNameWithoutExtension(filePath).Trim();

        if (ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
        {
            return ParseUrlShortcut(filePath, fallbackName);
        }

        if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            string? target = ParseLnkTarget(filePath);
            return new ShortcutInfo(fallbackName, target ?? string.Empty, string.Empty, string.Empty);
        }

        if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return new ShortcutInfo(fallbackName, filePath, string.Empty, string.Empty);
        }

        return null;
    }

    internal static ShortcutInfo ParseUrlShortcutContent(string content, string fallbackName)
    {
        string rawUrl = string.Empty;
        string iconFile = string.Empty;

        if (!string.IsNullOrWhiteSpace(content))
        {
            foreach (string rawLine in content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim();
                if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                {
                    rawUrl = line["URL=".Length..].Trim();
                }
                else if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                {
                    iconFile = line["IconFile=".Length..].Trim().Trim('"');
                }
            }
        }

        string steamAppId = string.Empty;
        var steamMatch = SteamRunUrlRegex().Match(rawUrl);
        if (steamMatch.Success && steamMatch.Groups.Count > 1)
        {
            steamAppId = steamMatch.Groups[1].Value;
        }

        string targetExe = string.Empty;
        if (rawUrl.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
        {
            string local = Uri.UnescapeDataString(rawUrl["file:///".Length..]).Replace('/', '\\');
            if (local.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(local))
            {
                targetExe = local;
            }
        }
        else if (!string.IsNullOrWhiteSpace(iconFile) &&
                 iconFile.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                 File.Exists(iconFile))
        {
            targetExe = iconFile;
        }

        return new ShortcutInfo(fallbackName, targetExe, steamAppId, rawUrl);
    }

    private static ShortcutInfo? ParseUrlShortcut(string filePath, string fallbackName)
    {
        try
        {
            string content = File.ReadAllText(filePath);
            return ParseUrlShortcutContent(content, fallbackName);
        }
        catch
        {
            return null;
        }
    }

    internal static string? ParseLnkTarget(string filePath)
    {
        try
        {
            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length == 0 || info.Length > 1024 * 1024 ||
                (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return null;
            }

            byte[] data = File.ReadAllBytes(filePath);
            return ParseLnkBytes(data);
        }
        catch
        {
            return null;
        }
    }

    internal static string? ParseLnkBytes(byte[] data)
    {
        if (data == null || data.Length < 0x4C)
        {
            return null;
        }

        int headerSize = BitConverter.ToInt32(data, 0);
        if (headerSize != 0x4C)
        {
            return null;
        }

        for (int i = 0; i < 16; i++)
        {
            if (data[4 + i] != LinkClsid[i])
            {
                return null;
            }
        }

        uint flags = BitConverter.ToUInt32(data, 0x14);
        bool hasIdList = (flags & 0x01) != 0;
        bool hasLinkInfo = (flags & 0x02) != 0;
        bool hasName = (flags & 0x04) != 0;
        bool hasRelPath = (flags & 0x08) != 0;
        bool hasWorkDir = (flags & 0x10) != 0;
        bool isUnicode = (flags & 0x80) != 0;

        int offset = 0x4C;
        if (hasIdList)
        {
            if (offset > data.Length - 2) return null;
            ushort idListSize = BitConverter.ToUInt16(data, offset);
            if ((long)offset + 2 + idListSize > data.Length) return null;
            offset += 2 + idListSize;
        }

        if (hasLinkInfo)
        {
            if (offset > data.Length - 28) return null;
            int linkInfoSize = BitConverter.ToInt32(data, offset);
            if (linkInfoSize < 28 || linkInfoSize > data.Length - offset)
            {
                return null;
            }

            int linkInfoEnd = offset + linkInfoSize;
            int linkInfoHeaderSize = BitConverter.ToInt32(data, offset + 4);
            int linkInfoFlags = BitConverter.ToInt32(data, offset + 8);
            if ((linkInfoFlags & 0x01) != 0)
            {
                if (linkInfoHeaderSize >= 36 && offset <= linkInfoEnd - 32)
                {
                    int uniOffset = BitConverter.ToInt32(data, offset + 28);
                    if (uniOffset >= 28 && uniOffset < linkInfoSize)
                    {
                        string uniPath = ReadNullTerminatedUnicode(data, offset + uniOffset, linkInfoEnd);
                        if (!string.IsNullOrWhiteSpace(uniPath))
                        {
                            return uniPath;
                        }
                    }
                }

                int ansiOffset = BitConverter.ToInt32(data, offset + 16);
                if (ansiOffset >= 28 && ansiOffset < linkInfoSize)
                {
                    string ansiPath = ReadNullTerminatedAscii(data, offset + ansiOffset, linkInfoEnd);
                    if (!string.IsNullOrWhiteSpace(ansiPath))
                    {
                        return ansiPath;
                    }
                }
            }

            offset = linkInfoEnd;
        }

        if (hasName && !SkipStringData(data, ref offset, isUnicode, out _)) return null;
        string? relPath = null;
        if (hasRelPath && !SkipStringData(data, ref offset, isUnicode, out relPath)) return null;
        string? workDir = null;
        if (hasWorkDir && !SkipStringData(data, ref offset, isUnicode, out workDir)) return null;

        if (!string.IsNullOrWhiteSpace(workDir) && !string.IsNullOrWhiteSpace(relPath))
        {
            try
            {
                return Path.GetFullPath(Path.Combine(workDir, relPath));
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static bool SkipStringData(byte[] data, ref int offset, bool isUnicode, out string value)
    {
        value = string.Empty;
        if (offset < 0 || offset > data.Length - 2)
        {
            return false;
        }

        ushort charCount = BitConverter.ToUInt16(data, offset);
        offset += 2;
        long byteCountLong = (long)charCount * (isUnicode ? 2 : 1);
        if (byteCountLong > data.Length - offset)
        {
            return false;
        }

        int byteCount = (int)byteCountLong;
        if (byteCount > 0)
        {
            value = isUnicode
                ? Encoding.Unicode.GetString(data, offset, byteCount)
                : Encoding.UTF8.GetString(data, offset, byteCount);
        }

        offset += byteCount;
        return true;
    }

    private static string ReadNullTerminatedUnicode(byte[] data, int start, int limit)
    {
        if (start < 0 || start >= data.Length)
        {
            return string.Empty;
        }

        limit = Math.Min(limit, data.Length);
        int end = start;
        while (end < limit - 1)
        {
            if (data[end] == 0 && data[end + 1] == 0)
            {
                break;
            }
            end += 2;
        }
        return end > start ? Encoding.Unicode.GetString(data, start, end - start).TrimEnd('\0') : string.Empty;
    }

    private static string ReadNullTerminatedAscii(byte[] data, int start, int limit)
    {
        if (start < 0 || start >= data.Length)
        {
            return string.Empty;
        }

        limit = Math.Min(limit, data.Length);
        int end = start;
        while (end < limit && data[end] != 0)
        {
            end++;
        }
        return end > start ? Encoding.UTF8.GetString(data, start, end - start).TrimEnd('\0') : string.Empty;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint msg,
        IntPtr wParam,
        StringBuilder lParam,
        uint fuFlags,
        uint uTimeout,
        out IntPtr lpdwResult);

    private static string GetWindowTitleSafe(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return string.Empty;
        }

        try
        {
            var sb = new StringBuilder(256);
            IntPtr res = SendMessageTimeout(hwnd, 0x000D, new IntPtr(sb.Capacity), sb, 0x0002, 40, out _);
            return res != IntPtr.Zero ? sb.ToString().Trim() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int pdwSize,
        bool bOrder,
        int ulAf,
        int tableClass,
        uint reserved);

    private static HashSet<int> GetActiveRemoteTcpProcessIds()
    {
        var pids = new HashSet<int>();
        const int AfInet = 2;
        const int TcpTableOwnerPidConnections = 4;
        const uint MibTcpStateEstablished = 5;
        const uint MibTcpStateSynSent = 3;

        try
        {
            int bufferSize = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref bufferSize, false, AfInet, TcpTableOwnerPidConnections, 0);
            if (bufferSize <= 0 || bufferSize > 16 * 1024 * 1024)
            {
                return pids;
            }

            IntPtr buffer = Marshal.AllocHGlobal(bufferSize);
            try
            {
                uint status = GetExtendedTcpTable(buffer, ref bufferSize, false, AfInet, TcpTableOwnerPidConnections, 0);
                if (status != 0)
                {
                    return pids;
                }

                int rowCount = Marshal.ReadInt32(buffer);
                IntPtr rowPtr = buffer + 4;
                for (int i = 0; i < rowCount; i++)
                {
                    uint state = (uint)Marshal.ReadInt32(rowPtr, 0);
                    uint remoteAddr = (uint)Marshal.ReadInt32(rowPtr, 12);
                    int owningPid = Marshal.ReadInt32(rowPtr, 20);
                    if (owningPid > 4
                        && (state == MibTcpStateEstablished || state == MibTcpStateSynSent)
                        && remoteAddr != 0
                        && (remoteAddr & 0xFF) != 127)
                    {
                        pids.Add(owningPid);
                    }
                    rowPtr += 24;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
        }

        return pids;
    }

    public static List<RunningAppInfo> GetRunningCandidateApps(bool isSocialMode = false)
    {
        var results = new List<RunningAppInfo>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var activeNetPids = GetActiveRemoteTcpProcessIds();
        string windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        int currentPid = Environment.ProcessId;

        foreach (var proc in Process.GetProcesses())
        {
            using (proc)
            {
                try
                {
                    if (proc.Id == currentPid || IsHelperProcessName(proc.ProcessName))
                    {
                        continue;
                    }

                    IntPtr hwnd = proc.MainWindowHandle;
                    bool isKnownStem = KnownGameExecutableStems.Value.Contains(proc.ProcessName);
                    if (hwnd == IntPtr.Zero && !isKnownStem)
                    {
                        continue;
                    }

                    string windowTitle = hwnd != IntPtr.Zero ? GetWindowTitleSafe(hwnd) : string.Empty;
                    bool hasWindow = hwnd != IntPtr.Zero && !string.IsNullOrWhiteSpace(windowTitle);
                    if (!hasWindow && !isKnownStem)
                    {
                        continue;
                    }

                    string? exePath = null;
                    try
                    {
                        exePath = proc.MainModule?.FileName;
                    }
                    catch
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(windowsDir) &&
                        exePath.StartsWith(windowsDir, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!seenPaths.Add(exePath))
                    {
                        continue;
                    }

                    var matchedPreset = MatchPresetByPathOrMetadata(exePath, windowTitle, null, isSocialMode);
                    if (!hasWindow && matchedPreset == null && !LooksLikeGamePath(exePath))
                    {
                        continue;
                    }

                    string displayName = matchedPreset?.Name
                        ?? (!string.IsNullOrWhiteSpace(windowTitle)
                            ? TrimWindowTitle(windowTitle)
                            : InferFriendlyName(exePath, null, null, isSocialMode));

                    results.Add(new RunningAppInfo(
                        displayName,
                        exePath,
                        proc.ProcessName,
                        matchedPreset != null || LooksLikeGamePath(exePath),
                        activeNetPids.Contains(proc.Id)));
                }
                catch
                {
                }
            }
        }

        return results
            .OrderByDescending(r => r.MatchesKnownGame)
            .ThenByDescending(r => r.HasActiveNetwork)
            .ThenBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string TrimWindowTitle(string title)
    {
        string clean = title.Trim();
        if (clean.Length > 48)
        {
            return clean[..48].Trim();
        }
        return clean;
    }

    private static bool LooksLikeGamePath(string exePath)
    {
        string lower = exePath.ToLowerInvariant();
        return lower.Contains("\\steam\\")
            || lower.Contains("\\steamapps\\")
            || lower.Contains("\\epic games\\")
            || lower.Contains("\\riot games\\")
            || lower.Contains("\\battle.net\\")
            || lower.Contains("\\ubisoft\\")
            || lower.Contains("\\ea games\\")
            || lower.Contains("\\origin games\\")
            || lower.Contains("\\rockstar games\\")
            || lower.Contains("\\games\\")
            || lower.Contains("\\roblox\\")
            || lower.Contains("\\.minecraft\\")
            || lower.Contains("\\xboxgames\\");
    }

    public static GameAnalysisResult AnalyzeGameSource(string inputPath, bool isSocialMode = false, bool isEnglish = false)
    {
        var shortcut = ResolveShortcut(inputPath);
        string resolvedExe = shortcut?.TargetExecutable ?? string.Empty;
        string? shortcutName = shortcut?.DisplayName;
        string steamAppId = shortcut?.SteamAppId ?? string.Empty;
        string rawUrl = shortcut?.RawUrl ?? string.Empty;

        if (string.IsNullOrWhiteSpace(resolvedExe) &&
            !string.IsNullOrWhiteSpace(inputPath) &&
            inputPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(inputPath))
        {
            resolvedExe = inputPath;
        }

        var signals = new List<string>();
        var domains = new List<string>();
        var seenDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddDomainList(IEnumerable<string>? items, string? signalLabel, bool filterVendorNoise)
        {
            if (items == null) return;
            int before = domains.Count;
            foreach (string raw in items)
            {
                string? norm = DomainListBuilder.NormalizeDomain(raw);
                if (norm != null && (!filterVendorNoise || !IgnoredVendorDomains.Contains(norm)) && seenDomains.Add(norm))
                {
                    domains.Add(norm);
                }
            }
            if (domains.Count > before && !string.IsNullOrWhiteSpace(signalLabel) && !signals.Contains(signalLabel))
            {
                signals.Add(signalLabel);
            }
        }

        void AddDomains(IEnumerable<string>? items, string? signalLabel = null) =>
            AddDomainList(items, signalLabel, filterVendorNoise: true);

        string? searchDir = !string.IsNullOrWhiteSpace(resolvedExe) ? Path.GetDirectoryName(resolvedExe) : null;
        if (!isSocialMode && string.IsNullOrWhiteSpace(steamAppId) && !string.IsNullOrWhiteSpace(searchDir))
        {
            steamAppId = TryReadSteamAppIdNearDirectory(searchDir) ?? string.Empty;
        }

        FileVersionInfo? versionInfo = null;
        if (!string.IsNullOrWhiteSpace(resolvedExe) && File.Exists(resolvedExe))
        {
            try
            {
                versionInfo = FileVersionInfo.GetVersionInfo(resolvedExe);
            }
            catch
            {
            }
        }

        GamePreset? matchedPreset = null;
        if (!isSocialMode && !string.IsNullOrWhiteSpace(steamAppId))
        {
            matchedPreset = BypassCatalog.FindPresetBySteamAppId(steamAppId);
        }

        if (matchedPreset == null && !isSocialMode && !string.IsNullOrWhiteSpace(rawUrl) && rawUrl.Contains("epicgames", StringComparison.OrdinalIgnoreCase))
        {
            matchedPreset = BypassCatalog.FindPresetById("epic");
        }

        if (matchedPreset == null)
        {
            matchedPreset = MatchPresetByPathOrMetadata(resolvedExe, shortcutName, versionInfo, isSocialMode);
        }

        if (matchedPreset != null)
        {
            AddDomainList(matchedPreset.Domains, isEnglish ? $"Matched preset {matchedPreset.Name}" : $"تطبیق با پروفایل آماده {matchedPreset.Name}", filterVendorNoise: false);
        }

        if (!string.IsNullOrWhiteSpace(searchDir) && Directory.Exists(searchDir))
        {
            InspectDirectorySdkSignals(searchDir, AddDomains, isEnglish);
            if (matchedPreset == null && domains.Count < 10)
            {
                InspectNearbyConfigFiles(searchDir, AddDomains, isEnglish);
            }
        }

        if (domains.Count < 2 && !string.IsNullOrWhiteSpace(resolvedExe) && File.Exists(resolvedExe))
        {
            InspectSmallExecutableUrls(resolvedExe, AddDomains, isEnglish);
        }

        if (domains.Count > 12)
        {
            domains = domains.Take(12).ToList();
        }

        string suggestedName = matchedPreset?.Name ?? InferFriendlyName(resolvedExe, shortcutName, versionInfo, isSocialMode, isEnglish);
        string summary = BuildSummaryMessage(matchedPreset, domains.Count, signals, isSocialMode, isEnglish);

        return new GameAnalysisResult(
            suggestedName,
            resolvedExe,
            matchedPreset,
            domains,
            signals,
            summary
        );
    }

    internal static GamePreset? MatchPresetByPathOrMetadata(string? exePath, string? hintName, FileVersionInfo? versionInfo, bool isSocialMode = false)
    {
        string fileName = !string.IsNullOrWhiteSpace(exePath) ? Path.GetFileName(exePath) : string.Empty;
        string dirPath = !string.IsNullOrWhiteSpace(exePath) ? (Path.GetDirectoryName(exePath) ?? string.Empty) : string.Empty;
        string productName = versionInfo?.ProductName?.Trim() ?? string.Empty;
        string fileDesc = versionInfo?.FileDescription?.Trim() ?? string.Empty;

        IReadOnlyList<GamePreset> candidates = isSocialMode
            ? BypassCatalog.SocialPresets
            : BypassCatalog.GamePresets;

        foreach (var preset in candidates)
        {
            if (!string.IsNullOrWhiteSpace(fileName) &&
                preset.ExecutableNames.Any(e => string.Equals(e, fileName, StringComparison.OrdinalIgnoreCase)))
            {
                return preset;
            }
        }

        foreach (var preset in candidates)
        {
            if (GameScannerService.MatchesPreset(preset, hintName ?? string.Empty, productName, dirPath, out _))
            {
                return preset;
            }

            if (!string.IsNullOrWhiteSpace(fileDesc) &&
                (fileDesc.Contains(preset.Name, StringComparison.OrdinalIgnoreCase) ||
                 preset.FolderHints.Any(h => fileDesc.Contains(h, StringComparison.OrdinalIgnoreCase))))
            {
                return preset;
            }
        }

        return null;
    }

    internal static string InferFriendlyName(string? exePath, string? shortcutName, FileVersionInfo? versionInfo, bool isSocialMode = false, bool isEnglish = false)
    {
        if (!string.IsNullOrWhiteSpace(shortcutName))
        {
            string cleanedShortcut = CleanExecutableStem(shortcutName);
            if (!string.IsNullOrWhiteSpace(cleanedShortcut) && !GenericProductNames.Contains(cleanedShortcut))
            {
                return cleanedShortcut;
            }
        }

        string? product = versionInfo?.ProductName?.Trim();
        if (!string.IsNullOrWhiteSpace(product) && !GenericProductNames.Contains(product))
        {
            return product;
        }

        string? desc = versionInfo?.FileDescription?.Trim();
        if (!string.IsNullOrWhiteSpace(desc) && !GenericProductNames.Contains(desc))
        {
            return desc;
        }

        if (!string.IsNullOrWhiteSpace(exePath))
        {
            string stem = CleanExecutableStem(Path.GetFileNameWithoutExtension(exePath));
            if (!string.IsNullOrWhiteSpace(stem) && !GenericProductNames.Contains(stem))
            {
                return stem;
            }

            string? dir = Path.GetDirectoryName(exePath);
            for (int depth = 0; depth < 4 && !string.IsNullOrWhiteSpace(dir); depth++)
            {
                string folder = Path.GetFileName(dir);
                if (!string.IsNullOrWhiteSpace(folder) && !ContainerDirectoryNames.Contains(folder))
                {
                    return folder;
                }
                dir = Path.GetDirectoryName(dir);
            }
        }

        return isEnglish
            ? (isSocialMode ? "Custom App" : "Custom Game")
            : (isSocialMode ? "برنامه دلخواه" : "بازی دلخواه");
    }

    private static string CleanExecutableStem(string raw)
    {
        string name = raw.Trim();
        string[] suffixes = { "-Win64-Shipping", "-Win32-Shipping", "_Win64_Shipping", "_x64", "_x86", "Launcher" };
        foreach (string suffix in suffixes)
        {
            if (name.Length > suffix.Length + 2 && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                name = name[..^suffix.Length].TrimEnd('-', '_', ' ');
            }
        }
        return name;
    }

    private static string? TryReadSteamAppIdNearDirectory(string startDir)
    {
        string? dir = startDir;
        for (int depth = 0; depth < 4 && !string.IsNullOrWhiteSpace(dir); depth++)
        {
            string appIdFile = Path.Combine(dir, "steam_appid.txt");
            if (File.Exists(appIdFile))
            {
                try
                {
                    string raw = File.ReadAllText(appIdFile).Trim();
                    var digits = new string(raw.TakeWhile(char.IsDigit).ToArray());
                    if (!string.IsNullOrWhiteSpace(digits))
                    {
                        return digits;
                    }
                }
                catch
                {
                }
            }
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    private static void InspectDirectorySdkSignals(string exeDir, Action<IEnumerable<string>, string> addDomains, bool isEnglish)
    {
        var dirsToCheck = new List<string> { exeDir };
        string? parent = Path.GetDirectoryName(exeDir);
        if (!string.IsNullOrWhiteSpace(parent))
        {
            dirsToCheck.Add(parent);
            string? grandParent = Path.GetDirectoryName(parent);
            if (!string.IsNullOrWhiteSpace(grandParent))
            {
                dirsToCheck.Add(grandParent);
            }
        }

        foreach (string dir in dirsToCheck)
        {
            if (!Directory.Exists(dir)) continue;

            try
            {
                if (Directory.EnumerateFiles(dir, "steam_api*.dll", SearchOption.TopDirectoryOnly).Any() ||
                    File.Exists(Path.Combine(dir, "steam_appid.txt")))
                {
                    addDomains(new[] { "steampowered.com", "steamcommunity.com", "steamstatic.com", "steamcontent.com" }, isEnglish ? "Steamworks SDK" : "کتابخانه Steamworks");
                }

                if (Directory.EnumerateFiles(dir, "EOSSDK*.dll", SearchOption.TopDirectoryOnly).Any())
                {
                    addDomains(new[] { "epicgames.com", "ol.epicgames.com" }, isEnglish ? "Epic Online Services" : "سرویس آنلاین Epic");
                }

                if (Directory.EnumerateFiles(dir, "*EasyAntiCheat*.dll", SearchOption.TopDirectoryOnly).Any() ||
                    Directory.EnumerateFiles(dir, "EasyAntiCheat*.exe", SearchOption.TopDirectoryOnly).Any() ||
                    Directory.Exists(Path.Combine(dir, "EasyAntiCheat")))
                {
                    addDomains(new[] { "easy.ac" }, isEnglish ? "EasyAntiCheat" : "آنتی‌چیت EasyAntiCheat");
                }

                if (Directory.EnumerateFiles(dir, "*BEClient*.dll", SearchOption.TopDirectoryOnly).Any() ||
                    Directory.Exists(Path.Combine(dir, "BattlEye")))
                {
                    addDomains(new[] { "battleye.com" }, isEnglish ? "BattlEye" : "آنتی‌چیت BattlEye");
                }

                if (Directory.EnumerateFiles(dir, "*PlayFab*.dll", SearchOption.TopDirectoryOnly).Any())
                {
                    addDomains(new[] { "playfabapi.com" }, isEnglish ? "PlayFab SDK" : "سرویس شبکه PlayFab");
                }

                if (Directory.EnumerateFiles(dir, "*Photon*.dll", SearchOption.TopDirectoryOnly).Any())
                {
                    addDomains(new[] { "photonengine.com" }, isEnglish ? "Photon Engine" : "موتور چندنفره Photon");
                }

                if (Directory.EnumerateFiles(dir, "*vivox*.dll", SearchOption.TopDirectoryOnly).Any())
                {
                    addDomains(new[] { "vivox.com" }, isEnglish ? "Vivox Voice" : "چت صوتی Vivox");
                }

                if (Directory.EnumerateFiles(dir, "Galaxy*.dll", SearchOption.TopDirectoryOnly).Any())
                {
                    addDomains(new[] { "gog.com", "gogalaxy.com" }, isEnglish ? "GOG Galaxy SDK" : "سرویس شبکه GOG Galaxy");
                }
            }
            catch
            {
            }
        }
    }

    private static void InspectNearbyConfigFiles(string exeDir, Action<IEnumerable<string>, string> addDomains, bool isEnglish)
    {
        string[] patterns = { "*.ini", "*.cfg", "*.json", "*.xml", "*.yaml", "*.yml", "*.toml", "*.env" };
        var dirs = new List<string> { exeDir };

        string resourcesDir = Path.Combine(exeDir, "resources");
        if (Directory.Exists(resourcesDir))
        {
            dirs.Add(resourcesDir);
        }

        string appDir = Path.Combine(exeDir, "app");
        if (Directory.Exists(appDir))
        {
            dirs.Add(appDir);
        }

        int inspected = 0;

        foreach (string dir in dirs)
        {
            foreach (string pattern in patterns)
            {
                try
                {
                    foreach (string file in Directory.EnumerateFiles(dir, pattern, SearchOption.TopDirectoryOnly))
                    {
                        if (inspected >= 18) return;
                        var info = new FileInfo(file);
                        if (info.Length == 0 || info.Length > 524288 || (info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        inspected++;

                        string content = File.ReadAllText(file);
                        var found = ExtractDomainsFromText(content);
                        if (found.Count > 0)
                        {
                            addDomains(found, isEnglish ? "App config files" : "فایل‌های پیکربندی برنامه");
                        }
                    }
                }
                catch
                {
                }
            }
        }
    }

    public static GameAnalysisResult? SmartResolveUserInput(string? rawInput, bool isSocialMode = false, bool isEnglish = false)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return null;
        }

        string trimmed = rawInput.Trim().Trim('"');
        if (File.Exists(trimmed) || Directory.Exists(trimmed))
        {
            return AnalyzeGameSource(trimmed, isSocialMode, isEnglish);
        }

        var presetList = isSocialMode ? BypassCatalog.SocialPresets : BypassCatalog.GamePresets;
        var otherPresetList = isSocialMode ? BypassCatalog.GamePresets : BypassCatalog.SocialPresets;

        GamePreset? preset = FindPresetByText(presetList, trimmed) ?? FindPresetByText(otherPresetList, trimmed);
        if (preset != null)
        {
            return new GameAnalysisResult(
                preset.Name,
                string.Empty,
                preset,
                new List<string>(preset.Domains),
                new List<string> { isEnglish ? $"Matched preset {preset.Name}" : $"تطبیق با پروفایل آماده {preset.Name}" },
                isEnglish
                    ? $"\"{preset.Name}\" detected with {preset.Domains.Count} ready endpoints."
                    : $"«{preset.Name}» با {preset.Domains.Count} سرور آماده شناسایی و تنظیم شد.");
        }

        string? directDomain = DomainListBuilder.NormalizeDomain(trimmed);
        if (directDomain != null)
        {
            var domains = new List<string> { directDomain };
            string apex = CollapseSubdomainIfSafe(directDomain);
            if (!string.Equals(apex, directDomain, StringComparison.OrdinalIgnoreCase))
            {
                domains.Add(apex);
            }

            string friendly = InferFriendlyNameFromDomain(apex, isEnglish);
            return new GameAnalysisResult(
                friendly,
                string.Empty,
                null,
                domains,
                new List<string> { isEnglish ? "Entered URL/domain" : "آدرس اینترنتی واردشده" },
                isEnglish
                    ? $"Detected \"{string.Join(", ", domains)}\" and ready to bypass."
                    : $"آدرس «{string.Join("، ", domains)}» شناسایی و آماده عبور از فیلتر شد.");
        }

        var extracted = ExtractDomainsFromText(trimmed);
        if (extracted.Count > 0)
        {
            string friendly = InferFriendlyNameFromDomain(extracted[0], isEnglish);
            return new GameAnalysisResult(
                friendly,
                string.Empty,
                null,
                extracted,
                new List<string> { isEnglish ? "Entered link" : "لینک واردشده" },
                isEnglish
                    ? $"Extracted {extracted.Count} domain(s) from the link."
                    : $"تعداد {extracted.Count} دامنه از لینک واردشده استخراج و تنظیم شد.");
        }

        return null;
    }

    private static GamePreset? FindPresetByText(IReadOnlyList<GamePreset> presets, string query)
    {
        string q = query.Trim();
        if (q.Length < 2)
        {
            return null;
        }

        foreach (var preset in presets)
        {
            if (string.Equals(preset.Id, q, StringComparison.OrdinalIgnoreCase)
                || string.Equals(preset.Name, q, StringComparison.OrdinalIgnoreCase))
            {
                return preset;
            }
        }

        foreach (var preset in presets)
        {
            if (preset.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || preset.FolderHints.Any(h => h.Contains(q, StringComparison.OrdinalIgnoreCase))
                || preset.Domains.Any(d => d.Contains(q, StringComparison.OrdinalIgnoreCase)))
            {
                return preset;
            }
        }

        return null;
    }

    private static string InferFriendlyNameFromDomain(string domain, bool isEnglish)
    {
        if (string.IsNullOrWhiteSpace(domain))
        {
            return isEnglish ? "Custom App" : "برنامه دلخواه";
        }

        string label = domain.Split('.')[0];
        if (label.Length == 0)
        {
            return domain;
        }

        return char.ToUpperInvariant(label[0]) + label[1..];
    }

    private static void InspectSmallExecutableUrls(string exePath, Action<IEnumerable<string>, string> addDomains, bool isEnglish)
    {
        try
        {
            var info = new FileInfo(exePath);
            if (!info.Exists || info.Length == 0 || info.Length > 2 * 1024 * 1024 ||
                (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return;
            }

            byte[] bytes = File.ReadAllBytes(exePath);
            string ascii = Encoding.ASCII.GetString(bytes);
            var found = ExtractDomainsFromText(ascii);
            if (found.Count == 0)
            {
                string utf16 = Encoding.Unicode.GetString(bytes);
                found = ExtractDomainsFromText(utf16);
            }

            if (found.Count > 0)
            {
                addDomains(found.Take(6), isEnglish ? "Embedded client endpoints" : "آدرس‌های شبکه داخل کلاینت");
            }
        }
        catch
        {
        }
    }

    internal static List<string> ExtractDomainsFromText(string text)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(text))
        {
            return result;
        }

        foreach (Match m in UrlHostRegex().Matches(text))
        {
            if (!m.Success || m.Groups.Count < 2) continue;
            string? norm = DomainListBuilder.NormalizeDomain(m.Groups[1].Value);
            if (norm == null) continue;

            string tld = norm[(norm.LastIndexOf('.') + 1)..];
            if (IgnoredFileExtensions.Contains(tld)) continue;

            string candidate = CollapseSubdomainIfSafe(norm);
            if (IgnoredVendorDomains.Contains(candidate) || IgnoredVendorDomains.Contains(norm))
            {
                continue;
            }

            if (seen.Add(candidate))
            {
                result.Add(candidate);
                if (result.Count >= 10)
                {
                    break;
                }
            }
        }

        return result;
    }

    private static string CollapseSubdomainIfSafe(string host)
    {
        string[] parts = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 2)
        {
            return host;
        }

        string lastTwo = $"{parts[^2]}.{parts[^1]}";
        if (MultiTenantSuffixes.Contains(lastTwo) || TwoLabelPublicSuffixes.Contains(lastTwo))
        {
            return parts.Length >= 3 ? $"{parts[^3]}.{lastTwo}" : host;
        }

        return lastTwo;
    }

    private static string BuildSummaryMessage(GamePreset? preset, int domainCount, List<string> signals, bool isSocialMode, bool isEnglish)
    {
        if (isEnglish)
        {
            if (preset != null)
            {
                string kindEn = isSocialMode ? "App" : "Game";
                return $"{kindEn} \"{preset.Name}\" detected with full network settings.";
            }

            if (domainCount > 0)
            {
                string sourceHintEn = signals.Count > 0 ? $" ({string.Join(", ", signals)})" : string.Empty;
                return $"Network endpoints detected automatically{sourceHintEn}.";
            }

            return isSocialMode
                ? "App file selected! Optionally pick a platform below."
                : "Game file selected! Optionally pick a platform below.";
        }

        if (preset != null)
        {
            string kind = isSocialMode ? "شبکه اجتماعی" : "بازی";
            return $"{kind} «{preset.Name}» با تنظیمات کامل شبکه شناسایی و آماده شد.";
        }

        if (domainCount > 0)
        {
            string sourceHint = signals.Count > 0 ? $" ({string.Join("، ", signals)})" : string.Empty;
            return $"تنظیمات شبکه به‌صورت خودکار شناسایی شد{sourceHint}.";
        }

        return isSocialMode
            ? "فایل برنامه انتخاب شد! در صورت تمایل پلتفرم آن را هم مشخص کنید."
            : "فایل بازی انتخاب شد! در صورت تمایل پلتفرم اجرایی آن را هم مشخص کنید.";
    }
}
