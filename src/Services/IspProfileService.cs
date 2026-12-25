namespace Beshkan.Services;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Beshkan.Models;

public sealed record IspNoiseRule(string Type, string Packet, string Delay);

public sealed record IspProfile(
    string Id,
    string NameFa,
    string NameEn,
    string ShortName,
    int[] Asns,
    string[] OrgKeywords,
    string[] PreferredStrategies,
    string[] PreferredAntiSanctionDns,
    int[] PreferredWarpPorts,
    string[] PreferredWarpPrefixes,
    IspNoiseRule[] WarpNoises,
    bool PreferWarpInWarp,
    int[] PreferredMtprotoPorts,
    DisguiseKind[] PreferredDisguises);

public static class IspProfileService
{
    public static readonly int[] AllWarpPorts =
    [
        500, 854, 859, 864, 878, 880, 890, 891, 894, 903, 908, 928, 934, 939, 942, 943, 945, 946,
        955, 968, 987, 988, 1002, 1010, 1014, 1018, 1070, 1074, 1180, 1387, 1701, 1843, 2371, 2408,
        2506, 3138, 3476, 3581, 3854, 4177, 4198, 4233, 4500, 5279, 5956, 7103, 7152, 7156, 7281,
        7559, 8319, 8742, 8854, 8886
    ];

    public static readonly string[] AllConsumerWarpPrefixes =
    [
        "162.159.192", "162.159.195",
        "188.114.96", "188.114.97", "188.114.98", "188.114.99",
        "8.6.112", "8.34.70", "8.34.146", "8.35.211", "8.39.125", "8.39.204", "8.39.214", "8.47.69"
    ];

    private static readonly DisguiseKind[] MobileStrictDisguises =
        [DisguiseKind.Quic, DisguiseKind.Stun, DisguiseKind.Dns, DisguiseKind.Sip, DisguiseKind.Heavy];

    private static readonly DisguiseKind[] StunFirstDisguises =
        [DisguiseKind.Stun, DisguiseKind.Quic, DisguiseKind.Dns, DisguiseKind.Sip, DisguiseKind.Heavy];

    private static readonly DisguiseKind[] DefaultDisguises =
        [DisguiseKind.Quic, DisguiseKind.Dns, DisguiseKind.Stun, DisguiseKind.Sip, DisguiseKind.Heavy];

    private static readonly object CacheLock = new();
    private static (DateTime UtcTime, string IspId) _cachedDetection = (DateTime.MinValue, "auto");

    public static IReadOnlyList<IspProfile> Profiles { get; } = new List<IspProfile>
    {
        new(
            "auto",
            "تشخیص خودکار اپراتور",
            "Auto-Detect ISP",
            "Auto",
            Array.Empty<int>(),
            Array.Empty<string>(),
            new[]
            {
                "فراگیر ایران (Universal Multi-Split)",
                "موبایل (MCI / Irancell / Rightel)",
                "خط ثابت (Shatel / TCI)",
                "ضد فیلتر شدید (MCI / TCI Aggressive)"
            },
            new[] { "78.157.42.100", "10.202.10.202", "10.202.10.10", "178.22.122.100" },
            new[] { 2408, 1701, 4500, 500, 894, 908 },
            new[] { "162.159.192", "162.159.195", "188.114.96", "188.114.97", "8.6.112", "8.34.70" },
            new[]
            {
                new IspNoiseRule("rand", "10-20", "10-16"),
                new IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "5-12")
            },
            true,
            new[] { 443, 8443, 2096, 2083, 2053 },
            DefaultDisguises
        ),
        new(
            "mci",
            "همراه اول (MCI)",
            "MCI (Hamrah Aval)",
            "MCI",
            new[] { 197207 },
            new[] { "mci", "mobile communication company of iran", "hamrah", "nakhl" },
            new[]
            {
                "ضد فیلتر شدید (MCI / TCI Aggressive)",
                "موبایل (MCI / Irancell / Rightel)",
                "SNI داخلی چندمرحله‌ای (Domestic SNI Cascade)",
                "حالت سنگین هسته (Fake + WrongSeq + DisOOB)"
            },
            new[] { "10.202.10.202", "10.202.10.102", "10.202.10.10", "78.157.42.100" },
            new[] { 894, 908, 1701, 4500, 500, 2408 },
            new[] { "188.114.96", "188.114.97", "188.114.98", "162.159.195", "162.159.192", "8.34.146" },
            new[]
            {
                new IspNoiseRule("rand", "12-28", "10-18"),
                new IspNoiseRule("str", "GET", "8-14"),
                new IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "5-12")
            },
            true,
            new[] { 443, 8443, 2083, 2096 },
            MobileStrictDisguises
        ),
        new(
            "irancell",
            "ایرانسل (Irancell)",
            "MTN Irancell",
            "Irancell",
            new[] { 44244 },
            new[] { "irancell", "mtn" },
            new[]
            {
                "موبایل (MCI / Irancell / Rightel)",
                "حالت معکوس تطبیقی (Adaptive Disorder)",
                "SNI داخلی چندمرحله‌ای (Domestic SNI Cascade)",
                "فراگیر ایران (Universal Multi-Split)"
            },
            new[] { "10.202.10.10", "10.202.10.11", "78.157.42.100", "10.202.10.202" },
            new[] { 4500, 1701, 2408, 500, 908, 894 },
            new[] { "162.159.192", "162.159.195", "188.114.96", "188.114.99", "8.35.211", "8.39.125" },
            new[]
            {
                new IspNoiseRule("rand", "16-32", "10-20"),
                new IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "8-15")
            },
            true,
            new[] { 443, 8443, 2053, 2096 },
            StunFirstDisguises
        ),
        new(
            "rightel",
            "رایتل (Rightel)",
            "Rightel",
            "Rightel",
            new[] { 57218 },
            new[] { "rightel" },
            new[]
            {
                "مبین‌نت و زیتل (MobinNet / Zitel / TD-LTE)",
                "موبایل (MCI / Irancell / Rightel)",
                "فراگیر ایران (Universal Multi-Split)"
            },
            new[] { "10.202.10.10", "78.157.42.100", "178.22.122.100", "10.202.10.202" },
            new[] { 2408, 4500, 1701, 500, 894 },
            new[] { "162.159.192", "188.114.97", "162.159.195", "8.39.204" },
            new[]
            {
                new IspNoiseRule("rand", "10-24", "10-16"),
                new IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "5-12")
            },
            true,
            new[] { 443, 8443, 2096 },
            StunFirstDisguises
        ),
        new(
            "tci",
            "مخابرات (TCI)",
            "TCI (Mokhaberat)",
            "TCI",
            new[] { 58224 },
            new[] { "telecommunication company of iran", "tci", "mokhaberat", "iran telecom" },
            new[]
            {
                "خط ثابت (Shatel / TCI)",
                "ضد فیلتر شدید (MCI / TCI Aggressive)",
                "حالت سنگین هسته (Fake + WrongSeq + DisOOB)",
                "فراگیر ایران (Universal Multi-Split)"
            },
            new[] { "178.22.122.100", "185.51.200.2", "10.202.10.202", "78.157.42.100" },
            new[] { 2408, 1701, 4500, 500, 894 },
            new[] { "162.159.192", "162.159.195", "188.114.96", "188.114.97", "8.39.214", "8.47.69" },
            new[]
            {
                new IspNoiseRule("rand", "14-26", "10-16"),
                new IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "6-14")
            },
            true,
            new[] { 443, 8443, 2053, 2083, 2096 },
            MobileStrictDisguises
        ),
        new(
            "shatel",
            "شاتل (Shatel)",
            "Shatel",
            "Shatel",
            new[] { 31549 },
            new[] { "shatel", "aria shatel" },
            new[]
            {
                "خط ثابت (Shatel / TCI)",
                "تفکیک سبک با تأخیر کم (Low-Latency Split)",
                "فراگیر ایران (Universal Multi-Split)",
                "فریب CDN جهانی (Global CDN Fake SNI + OOB)"
            },
            new[] { "85.15.1.14", "85.15.1.15", "78.157.42.100", "10.202.10.202" },
            new[] { 2408, 500, 1701, 4500 },
            new[] { "162.159.192", "162.159.195", "188.114.96", "8.6.112" },
            new[]
            {
                new IspNoiseRule("rand", "8-18", "8-14"),
                new IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "5-10")
            },
            false,
            new[] { 443, 8443, 2096, 2083, 2053 },
            DefaultDisguises
        ),
        new(
            "asiatech",
            "آسیاتک (Asiatech)",
            "Asiatech",
            "Asiatech",
            new[] { 43754 },
            new[] { "asiatech" },
            new[]
            {
                "آسیاتک و های‌وب (Asiatech / HiWeb / ParsOnline)",
                "حالت معکوس تطبیقی (Adaptive Disorder)",
                "فراگیر ایران (Universal Multi-Split)"
            },
            new[] { "78.157.42.100", "78.157.42.101", "10.202.10.202", "178.22.122.100" },
            new[] { 2408, 1701, 4500, 894, 500 },
            new[] { "162.159.192", "162.159.195", "188.114.97", "8.34.70" },
            new[]
            {
                new IspNoiseRule("rand", "10-20", "10-16"),
                new IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "5-12")
            },
            true,
            new[] { 443, 8443, 2053, 2096 },
            DefaultDisguises
        ),
        new(
            "hiweb",
            "های‌وب / پارس‌آنلاین",
            "HiWeb / ParsOnline",
            "HiWeb",
            new[] { 56402, 16322, 49100 },
            new[] { "hiweb", "dadeh gostar", "parsonline", "pars online" },
            new[]
            {
                "آسیاتک و های‌وب (Asiatech / HiWeb / ParsOnline)",
                "خط ثابت (Shatel / TCI)",
                "فراگیر ایران (Universal Multi-Split)"
            },
            new[] { "78.157.42.100", "10.202.10.10", "10.202.10.202", "178.22.122.100" },
            new[] { 2408, 4500, 1701, 500, 908 },
            new[] { "162.159.192", "188.114.96", "188.114.98", "8.34.146" },
            new[]
            {
                new IspNoiseRule("rand", "10-22", "10-16"),
                new IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "5-12")
            },
            true,
            new[] { 443, 8443, 2083, 2096 },
            DefaultDisguises
        ),
        new(
            "mobinnet",
            "مبین‌نت (MobinNet)",
            "MobinNet",
            "MobinNet",
            new[] { 50810 },
            new[] { "mobinnet", "mobin net" },
            new[]
            {
                "مبین‌نت و زیتل (MobinNet / Zitel / TD-LTE)",
                "SNI داخلی چندمرحله‌ای (Domestic SNI Cascade)",
                "فراگیر ایران (Universal Multi-Split)"
            },
            new[] { "10.202.10.202", "78.157.42.100", "10.202.10.10", "178.22.122.100" },
            new[] { 1701, 4500, 894, 2408, 500 },
            new[] { "188.114.96", "188.114.97", "162.159.195", "8.35.211" },
            new[]
            {
                new IspNoiseRule("rand", "12-26", "10-18"),
                new IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "6-14")
            },
            true,
            new[] { 443, 8443, 2096 },
            MobileStrictDisguises
        ),
        new(
            "zitel",
            "زیتل (Zitel)",
            "Zitel",
            "Zitel",
            new[] { 206065 },
            new[] { "zitel", "pasargad arian", "fanap" },
            new[]
            {
                "مبین‌نت و زیتل (MobinNet / Zitel / TD-LTE)",
                "حالت معکوس تطبیقی (Adaptive Disorder)",
                "فراگیر ایران (Universal Multi-Split)"
            },
            new[] { "78.157.42.100", "10.202.10.202", "178.22.122.100", "10.202.10.10" },
            new[] { 2408, 1701, 4500, 908, 500 },
            new[] { "162.159.192", "162.159.195", "188.114.97", "8.39.125" },
            new[]
            {
                new IspNoiseRule("rand", "10-24", "8-16"),
                new IspNoiseRule("base64", "7nQBAAABAAAAAAAABnQtcmluZwZtc2VkZ2UDbmV0AAABAAE=", "5-12")
            },
            true,
            new[] { 443, 8443, 2053, 2096 },
            DefaultDisguises
        )
    };

    public static IspProfile GetProfile(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return Profiles[0];
        }
        return Profiles.FirstOrDefault(p => string.Equals(p.Id, id.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Profiles[0];
    }

    public static IspProfile MapAsnOrOrg(int asn, string? orgText)
    {
        if (asn > 0)
        {
            foreach (var p in Profiles)
            {
                if (p.Asns.Contains(asn))
                {
                    return p;
                }
            }
        }

        string normalized = (orgText ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length > 0)
        {
            foreach (var p in Profiles)
            {
                if (p.OrgKeywords.Any(kw => normalized.Contains(kw, StringComparison.OrdinalIgnoreCase)))
                {
                    return p;
                }
            }
        }

        return Profiles[0];
    }

    public static List<BypassStrategy> OrderStrategiesForIsp(string? ispId, string? lastWorkingName)
    {
        var profile = GetProfile(ispId);
        var ordered = new List<BypassStrategy>(BypassCatalog.IranStrategies.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(lastWorkingName))
        {
            var prev = BypassCatalog.IranStrategies.FirstOrDefault(
                s => string.Equals(s.Name, lastWorkingName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (prev != null && seen.Add(prev.Name))
            {
                ordered.Add(prev);
            }
        }

        foreach (string preferredName in profile.PreferredStrategies)
        {
            var match = BypassCatalog.IranStrategies.FirstOrDefault(
                s => string.Equals(s.Name, preferredName, StringComparison.OrdinalIgnoreCase));
            if (match != null && seen.Add(match.Name))
            {
                ordered.Add(match);
            }
        }

        foreach (var strategy in BypassCatalog.IranStrategies)
        {
            if (seen.Add(strategy.Name))
            {
                ordered.Add(strategy);
            }
        }

        return ordered;
    }

    public static string? DetectFromLocalDns()
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var props = nic.GetIPProperties();
                foreach (var dns in props.DnsAddresses)
                {
                    if (dns.AddressFamily != AddressFamily.InterNetwork)
                    {
                        continue;
                    }
                    string ip = dns.ToString();
                    if (ip.StartsWith("85.15.1.", StringComparison.Ordinal)) return "shatel";
                    if (ip.StartsWith("217.218.", StringComparison.Ordinal) || ip.StartsWith("217.219.", StringComparison.Ordinal)) return "tci";
                    if (ip.StartsWith("194.225.", StringComparison.Ordinal) || ip.StartsWith("37.32.", StringComparison.Ordinal)) return "asiatech";
                    if (ip.StartsWith("91.98.", StringComparison.Ordinal)) return "parsonline";
                }
            }
        }
        catch
        {
        }
        return null;
    }

    public static async Task<IspProfile> DetectIspAsync(CancellationToken token)
    {
        lock (CacheLock)
        {
            if ((DateTime.UtcNow - _cachedDetection.UtcTime) < TimeSpan.FromMinutes(5) &&
                !string.Equals(_cachedDetection.IspId, "auto", StringComparison.OrdinalIgnoreCase))
            {
                return GetProfile(_cachedDetection.IspId);
            }
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromMilliseconds(2200));

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(2000) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Beshkan/0.3.1");

            string json = await client.GetStringAsync("http://ip-api.com/json/?fields=status,as,isp,org", cts.Token).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string asField = root.TryGetProperty("as", out var asEl) ? asEl.GetString() ?? string.Empty : string.Empty;
            string ispField = root.TryGetProperty("isp", out var ispEl) ? ispEl.GetString() ?? string.Empty : string.Empty;
            string orgField = root.TryGetProperty("org", out var orgEl) ? orgEl.GetString() ?? string.Empty : string.Empty;
            int asn = ParseAsnNumber(asField);
            var matched = MapAsnOrOrg(asn, $"{asField} {ispField} {orgField}");
            if (!string.Equals(matched.Id, "auto", StringComparison.OrdinalIgnoreCase))
            {
                lock (CacheLock) { _cachedDetection = (DateTime.UtcNow, matched.Id); }
                return matched;
            }
        }
        catch
        {
        }

        string? dnsHint = DetectFromLocalDns();
        if (string.Equals(dnsHint, "parsonline", StringComparison.OrdinalIgnoreCase))
        {
            dnsHint = "hiweb";
        }
        if (!string.IsNullOrWhiteSpace(dnsHint))
        {
            var matched = GetProfile(dnsHint);
            lock (CacheLock) { _cachedDetection = (DateTime.UtcNow, matched.Id); }
            return matched;
        }

        return Profiles[0];
    }

    public static void InvalidateCache()
    {
        lock (CacheLock)
        {
            _cachedDetection = (DateTime.MinValue, "auto");
        }
    }

    private static int ParseAsnNumber(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0;
        string s = raw.Trim();
        int idx = s.IndexOf("AS", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return 0;
        int start = idx + 2;
        int end = start;
        while (end < s.Length && char.IsDigit(s[end])) end++;
        return end > start && int.TryParse(s[start..end], out int asn) ? asn : 0;
    }
}
