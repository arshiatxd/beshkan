namespace Beshkan.Services;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

public static class SystemUtilities
{
    [DllImport("wininet.dll", SetLastError = true)]
    private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

    private const int InternetOptionSettingsChanged = 39;
    private const int InternetOptionRefresh = 37;
    private const string InternetSettingsKey = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    private const string BeshkanRegistryKey = @"Software\Beshkan";
    private const string SavedPacValueName = "SavedAutoConfigURL";
    private const int DefaultPacPort = 1085;
    private const string PacEndpoint = "http://127.0.0.1:1085/beshkan.pac";

    private static readonly string[] DiscordFlavors = { "Discord", "DiscordPTB", "DiscordCanary", "DiscordDevelopment" };
    private static readonly string[] EngineProcessNames = { "ciadpi", "BeshkanEngine", "DiscordShieldEngine", "goodbyedpi" };

    private static HttpListener? _pacListener;
    private static CancellationTokenSource? _pacCts;

    public static void TerminateProcessByName(string name)
    {
        try
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    try
                    {
                        process.Kill();
                        process.WaitForExit(400);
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

    public static void TerminateEngineProcesses()
    {
        foreach (string name in EngineProcessNames)
        {
            TerminateProcessByName(name);
        }
    }

    public static void StopDriverService() => RunSystemTool("sc.exe", "stop WinDivert", 800);

    public static void FlushDnsCache() => RunSystemTool("ipconfig.exe", "/flushdns", 800);

    public static void DeployDiscordBridge(string coreDir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(coreDir) || !Directory.Exists(coreDir))
            {
                return;
            }

            string versionDllSource = Path.Combine(coreDir, "version.dll");
            string droverIniSource = Path.Combine(coreDir, "drover.ini");
            string droverPacketSource = Path.Combine(coreDir, "drover-packet.bin");
            if (!File.Exists(versionDllSource) || !File.Exists(droverIniSource))
            {
                return;
            }

            long sourceDllLength = new FileInfo(versionDllSource).Length;
            byte[] sourceIniBytes = File.ReadAllBytes(droverIniSource);
            byte[]? sourcePacketBytes = File.Exists(droverPacketSource) ? File.ReadAllBytes(droverPacketSource) : null;
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData) || !Directory.Exists(localAppData))
            {
                return;
            }

            foreach (string flavor in DiscordFlavors)
            {
                string basePath = Path.Combine(localAppData, flavor);
                if (!Directory.Exists(basePath))
                {
                    continue;
                }

                foreach (string appDir in EnumerateDiscordClientDirectories(basePath))
                {
                    try
                    {
                        string targetDll = Path.Combine(appDir, "version.dll");
                        string targetIni = Path.Combine(appDir, "drover.ini");

                        if (!File.Exists(targetDll) || new FileInfo(targetDll).Length != sourceDllLength)
                        {
                            File.Copy(versionDllSource, targetDll, true);
                        }

                        if (!File.Exists(targetIni) || !File.ReadAllBytes(targetIni).AsSpan().SequenceEqual(sourceIniBytes))
                        {
                            File.Copy(droverIniSource, targetIni, true);
                        }

                        if (sourcePacketBytes != null)
                        {
                            string targetPacket = Path.Combine(appDir, "drover-packet.bin");
                            if (!File.Exists(targetPacket) || !File.ReadAllBytes(targetPacket).AsSpan().SequenceEqual(sourcePacketBytes))
                            {
                                File.Copy(droverPacketSource, targetPacket, true);
                            }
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

    public static void CleanupDiscordBridge()
    {
        try
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData) || !Directory.Exists(localAppData))
            {
                return;
            }

            foreach (string flavor in DiscordFlavors)
            {
                string basePath = Path.Combine(localAppData, flavor);
                if (!Directory.Exists(basePath))
                {
                    continue;
                }

                foreach (string appDir in EnumerateDiscordClientDirectories(basePath))
                {
                    DeleteFileQuietly(Path.Combine(appDir, "drover.ini"));
                    DeleteFileQuietly(Path.Combine(appDir, "drover-packet.bin"));
                    DeleteFileQuietly(Path.Combine(appDir, "version.dll"));
                }
            }
        }
        catch
        {
        }
    }

    private static IEnumerable<string> EnumerateDiscordClientDirectories(string basePath)
    {
        foreach (string pattern in new[] { "app-*", "phoenix-*" })
        {
            string[] dirs;
            try
            {
                dirs = Directory.GetDirectories(basePath, pattern);
            }
            catch
            {
                continue;
            }

            foreach (string dir in dirs)
            {
                if (File.Exists(Path.Combine(dir, "Discord.exe")))
                {
                    yield return dir;
                }
            }
        }
    }

    public static void CleanupLegacyArtifacts()
    {
        try
        {
            string hostsPath = Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts");
            if (!File.Exists(hostsPath))
            {
                return;
            }

            string current = File.ReadAllText(hostsPath);
            const string header = "# Discord Shield Managed Hosts";
            const string footer = "# End Discord Shield Managed Hosts";
            int start = current.IndexOf(header, StringComparison.Ordinal);
            if (start < 0)
            {
                return;
            }

            int end = current.IndexOf(footer, StringComparison.Ordinal);
            end = end >= 0 ? end + footer.Length : current.Length;

            string updated = current.Remove(start, end - start).TrimEnd();
            File.WriteAllText(hostsPath, string.IsNullOrEmpty(updated) ? string.Empty : updated + Environment.NewLine);
            FlushDnsCache();
        }
        catch
        {
        }
    }

    public static void EnablePacProxy(IReadOnlyList<string> domains)
    {
        string pacScript = DomainListBuilder.BuildPacScript(domains);
        StopPacServer();

        try
        {
            var (listener, cts) = StartPacServerForScript(pacScript, DefaultPacPort);
            _pacListener = listener;
            _pacCts = cts;
        }
        catch
        {
        }

        if (_pacListener is not { IsListening: true })
        {
            return;
        }

        try
        {
            using var internetKey = Registry.CurrentUser.OpenSubKey(InternetSettingsKey, writable: true);
            if (internetKey == null)
            {
                return;
            }

            if (internetKey.GetValue("AutoConfigURL") is string currentUrl &&
                !string.IsNullOrWhiteSpace(currentUrl) &&
                !currentUrl.Contains("127.0.0.1:1085", StringComparison.OrdinalIgnoreCase) &&
                !currentUrl.Contains("discord-shield.pac", StringComparison.OrdinalIgnoreCase))
            {
                using var appKey = Registry.CurrentUser.CreateSubKey(BeshkanRegistryKey);
                appKey?.SetValue(SavedPacValueName, currentUrl, RegistryValueKind.String);
            }

            internetKey.SetValue("AutoConfigURL", PacEndpoint, RegistryValueKind.String);
            RefreshWinINet();
        }
        catch
        {
        }
    }

    public static void DisablePacProxy()
    {
        StopPacServer();

        try
        {
            using var internetKey = Registry.CurrentUser.OpenSubKey(InternetSettingsKey, writable: true);
            if (internetKey == null)
            {
                return;
            }

            if (internetKey.GetValue("AutoConfigURL") is string currentUrl &&
                (currentUrl.Contains("127.0.0.1:1085", StringComparison.OrdinalIgnoreCase) ||
                 currentUrl.Contains("discord-shield.pac", StringComparison.OrdinalIgnoreCase)))
            {
                using var appKey = Registry.CurrentUser.OpenSubKey(BeshkanRegistryKey, writable: true);
                if (appKey?.GetValue(SavedPacValueName) is string previousUrl &&
                    !string.IsNullOrWhiteSpace(previousUrl))
                {
                    internetKey.SetValue("AutoConfigURL", previousUrl, RegistryValueKind.String);
                    appKey.DeleteValue(SavedPacValueName, throwOnMissingValue: false);
                }
                else
                {
                    internetKey.DeleteValue("AutoConfigURL", throwOnMissingValue: false);
                }

                RefreshWinINet();
            }
        }
        catch
        {
        }
    }

    internal static (HttpListener Listener, CancellationTokenSource Cts) StartPacServerForScript(string pacScript, int port)
    {
        var cts = new CancellationTokenSource();
        var token = cts.Token;

        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();

        token.Register(() =>
        {
            try
            {
                listener.Stop();
            }
            catch
            {
            }
        });

        byte[] pacBytes = Encoding.UTF8.GetBytes(pacScript);

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested && listener.IsListening)
            {
                try
                {
                    var ctx = await listener.GetContextAsync().ConfigureAwait(false);
                    ctx.Response.ContentType = "application/x-ns-proxy-autoconfig";
                    ctx.Response.Headers["Cache-Control"] = "no-store";
                    ctx.Response.ContentLength64 = pacBytes.Length;
                    await ctx.Response.OutputStream.WriteAsync(pacBytes, 0, pacBytes.Length, token).ConfigureAwait(false);
                    ctx.Response.Close();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (HttpListenerException)
                {
                    break;
                }
                catch
                {
                }
            }
        }, token);

        return (listener, cts);
    }

    private static void RefreshWinINet()
    {
        InternetSetOption(IntPtr.Zero, InternetOptionSettingsChanged, IntPtr.Zero, 0);
        InternetSetOption(IntPtr.Zero, InternetOptionRefresh, IntPtr.Zero, 0);
    }

    private static void StopPacServer()
    {
        try
        {
            _pacCts?.Cancel();
        }
        catch
        {
        }

        try
        {
            _pacListener?.Stop();
        }
        catch
        {
        }

        try
        {
            _pacListener?.Close();
        }
        catch
        {
        }

        _pacListener = null;
        _pacCts?.Dispose();
        _pacCts = null;
    }

    private static void DeleteFileQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static void RunSystemTool(string fileName, string arguments, int timeoutMs)
    {
        try
        {
            string path = Path.Combine(Environment.SystemDirectory, fileName);
            if (!File.Exists(path))
            {
                return;
            }

            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = path,
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false
            });
            if (process == null)
            {
                return;
            }

            if (!process.WaitForExit(timeoutMs))
            {
                try
                {
                    process.Kill();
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

    public static string AdaptEngineArgumentsForIsp(string engineArgs, bool yandex1253Ok, bool openDns5353Ok) =>
        AdaptEngineArgumentsForIsp(engineArgs, yandex1253Ok, openDns5353Ok, null);

    public static string AdaptEngineArgumentsForIsp(string engineArgs, bool yandex1253Ok, bool openDns5353Ok, IPEndPoint? detectedDnsRedirect)
    {
        if (string.IsNullOrWhiteSpace(engineArgs))
        {
            return string.Empty;
        }

        string[] parts = engineArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string? configuredDnsAddr = null;
        string? configuredDnsPort = null;

        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Equals("--dns-addr", StringComparison.OrdinalIgnoreCase) && i + 1 < parts.Length)
            {
                configuredDnsAddr = parts[i + 1];
            }
            else if (parts[i].Equals("--dns-port", StringComparison.OrdinalIgnoreCase) && i + 1 < parts.Length)
            {
                configuredDnsPort = parts[i + 1];
            }
        }

        if (configuredDnsAddr is null)
        {
            if (detectedDnsRedirect != null)
            {
                return $"{engineArgs} --dns-addr {detectedDnsRedirect.Address} --dns-port {detectedDnsRedirect.Port}";
            }

            return engineArgs;
        }

        bool wantsYandex = configuredDnsAddr == "77.88.8.8" || configuredDnsPort == "1253";
        bool wantsOpenDns = configuredDnsAddr == "208.67.222.222" || configuredDnsPort == "5353";

        if ((wantsYandex && yandex1253Ok) || (wantsOpenDns && openDns5353Ok))
        {
            return engineArgs;
        }

        var filtered = new List<string>(parts.Length);
        for (int i = 0; i < parts.Length; i++)
        {
            string token = parts[i];
            if (token.Equals("--dns-addr", StringComparison.OrdinalIgnoreCase)
                || token.Equals("--dns-port", StringComparison.OrdinalIgnoreCase)
                || token.Equals("--dnsv6-addr", StringComparison.OrdinalIgnoreCase)
                || token.Equals("--dnsv6-port", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < parts.Length)
                {
                    i++;
                }
                continue;
            }

            if (token.StartsWith("--dns-addr=", StringComparison.OrdinalIgnoreCase)
                || token.StartsWith("--dns-port=", StringComparison.OrdinalIgnoreCase)
                || token.StartsWith("--dnsv6-addr=", StringComparison.OrdinalIgnoreCase)
                || token.StartsWith("--dnsv6-port=", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            filtered.Add(token);
        }

        if (detectedDnsRedirect != null)
        {
            filtered.Add("--dns-addr");
            filtered.Add(detectedDnsRedirect.Address.ToString());
            filtered.Add("--dns-port");
            filtered.Add(detectedDnsRedirect.Port.ToString());
        }
        else if (wantsYandex && openDns5353Ok)
        {
            filtered.Add("--dns-addr");
            filtered.Add("208.67.222.222");
            filtered.Add("--dns-port");
            filtered.Add("5353");
        }
        else if (wantsOpenDns && yandex1253Ok)
        {
            filtered.Add("--dns-addr");
            filtered.Add("77.88.8.8");
            filtered.Add("--dns-port");
            filtered.Add("1253");
        }

        return string.Join(' ', filtered);
    }
}
