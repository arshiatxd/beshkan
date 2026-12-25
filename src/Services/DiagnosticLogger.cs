namespace Beshkan.Services;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public sealed class DiagnosticLogger
{
    private const int MaxEntries = 200;

    private static readonly Regex UriAuthRegex = new(@"([a-z0-9+.-]+://)([^/\s@]+)@", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SecretParamRegex = new(@"((?:password|secret|privateKey|private_key|pbk|sid|token|auth|uuid)=)([^&\s""']+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex JsonSecretRegex = new(@"(""(?:password|secret|privateKey|private_key|id|uuid|token)""\s*:\s*"")([^""]+)("")", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly object _lock = new();
    private readonly List<string> _events = new(MaxEntries);
    private readonly List<string> _attempts = new(32);

    private string _appVersion = "0.4.0";
    private string _mode = "Direct DPI";
    private string _ispSummary = "Auto";
    private string _dnsProbeSummary = "pending";
    private string _targetsSummary = "none";
    private string _activeStrategy = "none";
    private string _smartTunnelSummary = "idle";
    private string _statusSummary = "Disconnected";
    private DateTimeOffset _sessionStart = DateTimeOffset.Now;

    public void BeginSession(
        string appVersion,
        string mode,
        string ispSummary,
        string targetsSummary)
    {
        lock (_lock)
        {
            _sessionStart = DateTimeOffset.Now;
            _appVersion = appVersion;
            _mode = mode;
            _ispSummary = ispSummary;
            _targetsSummary = targetsSummary;
            _dnsProbeSummary = "pending";
            _activeStrategy = "none";
            _smartTunnelSummary = "idle";
            _statusSummary = "Connecting";
            _attempts.Clear();
            AppendEventLocked("SESSION", $"Start mode={mode} | isp={ispSummary} | targets={targetsSummary}");
        }
    }

    public void SetIsp(string ispSummary)
    {
        lock (_lock)
        {
            _ispSummary = ispSummary;
            AppendEventLocked("ISP", ispSummary);
        }
    }

    public void SetDnsProbe(string summary)
    {
        lock (_lock)
        {
            _dnsProbeSummary = summary;
            AppendEventLocked("DNS", summary);
        }
    }

    public void SetSmartTunnel(string summary)
    {
        lock (_lock)
        {
            _smartTunnelSummary = summary;
            AppendEventLocked("TUNNEL", summary);
        }
    }

    public void SetStatus(string status, string? activeStrategy = null)
    {
        lock (_lock)
        {
            _statusSummary = status;
            if (!string.IsNullOrWhiteSpace(activeStrategy))
            {
                _activeStrategy = activeStrategy;
            }
            AppendEventLocked("STATE", activeStrategy != null ? $"{status} ({activeStrategy})" : status);
        }
    }

    public void RecordAttempt(string strategyName, string engineKind, long elapsedMs, bool ok, string detail)
    {
        string safeDetail = ScrubSecrets(detail);
        string mark = ok ? "OK" : "FAIL";
        string line = $"[{DateTimeOffset.Now:HH:mm:ss}] [{mark}] {strategyName} [{engineKind}] ({elapsedMs}ms): {safeDetail}";
        lock (_lock)
        {
            _attempts.Add(line);
            if (_attempts.Count > 64)
            {
                _attempts.RemoveAt(0);
            }
            AppendEventLocked("TRY", $"{mark} {strategyName} [{engineKind}] {elapsedMs}ms -> {safeDetail}");
        }
    }

    public void Log(string category, string message)
    {
        lock (_lock)
        {
            AppendEventLocked(category, message);
        }
    }

    public string BuildReport(
        CleanDnsService? dns,
        SocksRelayService? relay,
        KernelShieldService? kernel,
        int storedConfigCount)
    {
        lock (_lock)
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine($"=== Beshkan Desktop Diagnostics v{_appVersion} ===");
            sb.AppendLine($"Time: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} | Session: {_sessionStart:HH:mm:ss}");
            sb.AppendLine($"OS: {Environment.OSVersion} | x64={Environment.Is64BitOperatingSystem} | Status: {_statusSummary}");
            sb.AppendLine($"Mode: {_mode} | ISP: {_ispSummary} | Configs: {storedConfigCount}");
            sb.AppendLine($"Active Strategy: {_activeStrategy}");
            sb.AppendLine($"Smart Tunnel: {_smartTunnelSummary}");
            sb.AppendLine($"Targets: {_targetsSummary}");
            sb.AppendLine($"DNS Probe: {_dnsProbeSummary}");
            if (dns != null)
            {
                sb.AppendLine($"DNS Engine: last={dns.LastDohSummary} | resolved={dns.DohResolutionCount} | edgeFallback={dns.EdgeFallbackCount} | antiSanction={dns.HasWorkingAntiSanctionDns}");
            }
            if (relay != null)
            {
                sb.AppendLine($"SOCKS Relay: port={relay.ListenPort} | backend={relay.BackendPort} | secondaryTunnel={relay.SecondaryTunnelPort}");
            }
            if (kernel != null)
            {
                sb.AppendLine($"Kernel Shield: tcp={kernel.IsTcpDesyncActive} (flows={kernel.DesyncedTcpFlows}) | quicDrop={kernel.IsQuicDropActive} (dropped={kernel.DroppedQuicPackets}) | splitDns={kernel.IsSplitDnsActive} (answered={kernel.AnsweredDnsQueries}) | err={kernel.LastErrorCode}");
            }
            if (_attempts.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("--- Strategy / Config Attempts ---");
                foreach (string a in _attempts)
                {
                    sb.AppendLine(a);
                }
            }
            if (_events.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("--- Recent Events ---");
                foreach (string e in _events.TakeLast(60))
                {
                    sb.AppendLine(e);
                }
            }
            return ScrubSecrets(sb.ToString().TrimEnd());
        }
    }

    public static string ScrubSecrets(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }
        string s = UriAuthRegex.Replace(input, "$1***@");
        s = SecretParamRegex.Replace(s, "$1***");
        s = JsonSecretRegex.Replace(s, "$1***$3");
        return s;
    }

    private void AppendEventLocked(string category, string message)
    {
        string line = $"[{DateTimeOffset.Now:HH:mm:ss}] [{category}] {ScrubSecrets(message)}";
        _events.Add(line);
        if (_events.Count > MaxEntries)
        {
            _events.RemoveAt(0);
        }
    }
}