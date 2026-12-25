namespace Beshkan.Services;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Beshkan.Models;

public sealed record WarpCredentials(
    string PrivateKey,
    string AddressV4,
    string AddressV6,
    int[] Reserved,
    string PeerPublicKey);

public sealed record MtprotoProxyItem(
    string Server,
    int Port,
    string Secret,
    bool IsFakeTls,
    long LatencyMs)
{
    public string TgUri => $"tg://proxy?server={Uri.EscapeDataString(Server)}&port={Port}&secret={Uri.EscapeDataString(Secret)}";
}

public static class SmartTunnelService
{
    private const string DefaultWarpPeerPubKey = "bmXOC+F1FxEMF9dyiK2H5/1SUtzH0JuVo51h2wPfgyo=";
    private static readonly string[] MtprotoFeedUrls =
    [
        "https://raw.githubusercontent.com/tgmtproxy/telegram-mtproto-proxy-list/main/proxies.txt",
        "https://raw.githubusercontent.com/SoliSpirit/mtproto/master/all_proxies.txt",
        "https://raw.githubusercontent.com/Grim1313/mtproto-for-telegram/master/all_proxies.txt"
    ];

    private static readonly string[] PublicFallbackFeedUrls =
    [
        "https://raw.githubusercontent.com/barry-far/V2ray-Config/main/Sub1.txt",
        "https://raw.githubusercontent.com/barry-far/V2ray-Config/main/Sub2.txt",
        "https://raw.githubusercontent.com/mahdibland/ShadowsocksAggregator/master/sub/sub_merge.txt"
    ];

    private static readonly HashSet<int> PreferredTcpPorts = [443, 8443, 2053, 2083, 2096, 80, 8080];

    public static async Task<(string PrivateKey, string PublicKey)?> GenerateX25519Async(string coreDir, CancellationToken token)
    {
        string xrayPath = Path.Combine(coreDir, "xray.exe");
        if (!File.Exists(xrayPath))
        {
            return null;
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = xrayPath,
                Arguments = "x25519",
                WorkingDirectory = coreDir,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var proc = Process.Start(psi);
            if (proc == null) return null;

            string output = await proc.StandardOutput.ReadToEndAsync(token).ConfigureAwait(false);
            await proc.WaitForExitAsync(token).ConfigureAwait(false);

            string priv = string.Empty;
            string pub = string.Empty;
            foreach (string rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim();
                int colon = line.IndexOf(':');
                if (colon < 0) continue;
                string key = line[..colon].Trim();
                string val = line[(colon + 1)..].Trim();
                if (key.Contains("Private", StringComparison.OrdinalIgnoreCase))
                {
                    priv = NormalizeBase64Key(val);
                }
                else if (key.Contains("Public", StringComparison.OrdinalIgnoreCase))
                {
                    pub = NormalizeBase64Key(val);
                }
            }

            return priv.Length > 0 && pub.Length > 0 ? (priv, pub) : null;
        }
        catch
        {
            return null;
        }
    }

    public static async Task<WarpCredentials?> RegisterWarpAccountAsync(
        string coreDir,
        int? bootstrapSocksPort,
        CancellationToken token)
    {
        var keys = await GenerateX25519Async(coreDir, token).ConfigureAwait(false);
        if (keys == null)
        {
            return null;
        }

        string bodyJson = JsonSerializer.Serialize(new
        {
            key = keys.Value.PublicKey,
            install_id = string.Empty,
            fcm_token = string.Empty,
            tos = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            model = "PC",
            type = "Android",
            locale = "en_US"
        });

        string? response = await PostWithOptionalProxyAsync(
            "https://api.cloudflareclient.com/v0a2158/reg",
            bodyJson,
            bootstrapSocksPort,
            token).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(response))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(response);
            var cfg = doc.RootElement.GetProperty("config");
            string clientId = cfg.TryGetProperty("client_id", out var cidEl) ? cidEl.GetString() ?? string.Empty : string.Empty;
            var addrs = cfg.GetProperty("interface").GetProperty("addresses");
            string v4 = addrs.TryGetProperty("v4", out var v4El) ? v4El.GetString() ?? "172.16.0.2" : "172.16.0.2";
            string v6 = addrs.TryGetProperty("v6", out var v6El) ? v6El.GetString() ?? "2606:4700:110:8a88::2" : "2606:4700:110:8a88::2";
            string peerPub = DefaultWarpPeerPubKey;
            if (cfg.TryGetProperty("peers", out var peersEl) && peersEl.GetArrayLength() > 0)
            {
                var p0 = peersEl[0];
                if (p0.TryGetProperty("public_key", out var pkEl))
                {
                    peerPub = pkEl.GetString() ?? DefaultWarpPeerPubKey;
                }
            }

            int[] reserved = [0, 0, 0];
            if (clientId.Length > 0)
            {
                try
                {
                    byte[] rawCid = Convert.FromBase64String(clientId);
                    if (rawCid.Length >= 3)
                    {
                        reserved = [rawCid[0], rawCid[1], rawCid[2]];
                    }
                }
                catch
                {
                }
            }

            return new WarpCredentials(keys.Value.PrivateKey, v4, v6, reserved, peerPub);
        }
        catch
        {
            return null;
        }
    }

    public static async Task<List<(string Endpoint, long RttMs)>> ScanCleanWarpEndpointsAsync(
        IspProfile profile,
        int maxResults,
        CancellationToken token)
    {
        var rng = new Random();
        var candidates = new List<(string Ip, int Port)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int[] sampleHosts = [1, 2, 3, 5, 7, 10, 15, 24, 38, 65, 101, 137, 192, 200];

        foreach (string prefix in profile.PreferredWarpPrefixes)
        {
            for (int i = 0; i < 3; i++)
            {
                int host = sampleHosts[rng.Next(sampleHosts.Length)];
                string ip = $"{prefix}.{host}";
                int port = profile.PreferredWarpPorts[i % profile.PreferredWarpPorts.Length];
                if (seen.Add($"{ip}:{port}"))
                {
                    candidates.Add((ip, port));
                }
            }
        }

        foreach (string fixedEp in new[] { "162.159.192.1:2408", "162.159.193.10:1701", "162.159.195.1:4500", "188.114.96.1:894", "188.114.97.2:500", "188.114.98.1:908" })
        {
            if (seen.Add(fixedEp))
            {
                int c = fixedEp.LastIndexOf(':');
                candidates.Add((fixedEp[..c], int.Parse(fixedEp[(c + 1)..])));
            }
        }

        var results = new List<(string Endpoint, long RttMs)>();
        var resultsLock = new object();
        using var gate = new SemaphoreSlim(12);

        var tasks = candidates.Take(36).Select(async cand =>
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                long rtt = await ProbeCloudflareEdgeRttAsync(cand.Ip, cand.Port, token).ConfigureAwait(false);
                if (rtt > 0)
                {
                    lock (resultsLock)
                    {
                        results.Add(($"{cand.Ip}:{cand.Port}", rtt));
                    }
                }
            }
            finally
            {
                gate.Release();
            }
        }).ToArray();

        try { await Task.WhenAll(tasks).ConfigureAwait(false); } catch { }

        return results.OrderBy(r => r.RttMs).Take(Math.Max(1, maxResults)).ToList();
    }

    public static string BuildWarpXrayConfigJson(
        WarpCredentials outer,
        string outerEndpoint,
        WarpCredentials? inner,
        string? innerEndpoint,
        IspProfile profile,
        int localSocksPort)
    {
        var inbound = new JsonObject
        {
            ["tag"] = "socks-in",
            ["listen"] = "127.0.0.1",
            ["port"] = localSocksPort,
            ["protocol"] = "socks",
            ["settings"] = new JsonObject
            {
                ["auth"] = "noauth",
                ["udp"] = true
            }
        };

        var noises = new JsonArray();
        foreach (var nr in profile.WarpNoises)
        {
            noises.Add(new JsonObject
            {
                ["type"] = nr.Type,
                ["packet"] = nr.Packet,
                ["delay"] = nr.Delay
            });
        }

        var noiseOut = new JsonObject
        {
            ["tag"] = "noise-out",
            ["protocol"] = "freedom",
            ["settings"] = new JsonObject
            {
                ["domainStrategy"] = "AsIs",
                ["noises"] = noises
            }
        };

        var outerOut = BuildWireguardOutbound("warp-outer", outer, outerEndpoint, "noise-out");
        var outbounds = new JsonArray { outerOut };
        string targetTag = "warp-outer";

        if (inner != null && !string.IsNullOrWhiteSpace(innerEndpoint))
        {
            var innerOut = BuildWireguardOutbound("warp-inner", inner, innerEndpoint, "warp-outer");
            outbounds.Insert(0, innerOut);
            targetTag = "warp-inner";
        }

        outbounds.Add(noiseOut);
        outbounds.Add(new JsonObject { ["tag"] = "direct", ["protocol"] = "freedom" });

        var root = new JsonObject
        {
            ["log"] = new JsonObject { ["loglevel"] = "warning" },
            ["inbounds"] = new JsonArray(inbound),
            ["outbounds"] = outbounds,
            ["routing"] = new JsonObject
            {
                ["rules"] = new JsonArray(new JsonObject
                {
                    ["type"] = "field",
                    ["inboundTag"] = new JsonArray("socks-in"),
                    ["outboundTag"] = targetTag
                })
            }
        };

        return root.ToJsonString();
    }

    public static async Task<List<MtprotoProxyItem>> FetchBestMtprotoProxiesAsync(
        IspProfile profile,
        int? bootstrapSocksPort,
        int maxResults,
        CancellationToken token)
    {
        var rawCandidates = new List<MtprotoProxyItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string url in MtprotoFeedUrls)
        {
            string? body = await GetWithOptionalProxyAsync(url, bootstrapSocksPort, token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(body)) continue;

            foreach (string line in body.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var item = ParseMtprotoLine(line.Trim());
                if (item != null && seen.Add($"{item.Server}:{item.Port}"))
                {
                    rawCandidates.Add(item);
                }
            }
            if (rawCandidates.Count >= 60) break;
        }

        if (rawCandidates.Count == 0)
        {
            return new List<MtprotoProxyItem>();
        }

        var rankedCandidates = rawCandidates
            .OrderByDescending(x => x.IsFakeTls)
            .ThenByDescending(x => profile.PreferredMtprotoPorts.Contains(x.Port))
            .Take(30)
            .ToList();

        var alive = new List<MtprotoProxyItem>();
        var aliveLock = new object();
        using var gate = new SemaphoreSlim(10);

        var tasks = rankedCandidates.Select(async item =>
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                long rtt = await ProbeTcpConnectRttAsync(item.Server, item.Port, 1500, token).ConfigureAwait(false);
                if (rtt > 0)
                {
                    lock (aliveLock)
                    {
                        alive.Add(item with { LatencyMs = rtt });
                    }
                }
            }
            finally
            {
                gate.Release();
            }
        }).ToArray();

        try { await Task.WhenAll(tasks).ConfigureAwait(false); } catch { }

        return alive
            .OrderByDescending(x => x.IsFakeTls)
            .ThenBy(x => x.LatencyMs)
            .Take(Math.Max(1, maxResults))
            .ToList();
    }

    public static async Task<List<ImportedProxyEntry>> FetchPublicTcpFallbackConfigsAsync(
        int? bootstrapSocksPort,
        int maxCandidates,
        CancellationToken token)
    {
        var pool = new List<(ImportedProxyEntry Entry, string Host, int Port)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (string url in PublicFallbackFeedUrls)
        {
            string? body = await GetWithOptionalProxyAsync(url, bootstrapSocksPort, token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(body)) continue;

            if (!ProxyFileImporter.TryImportText(body, "fallback.txt", out var imported, out _) || imported == null)
            {
                continue;
            }

            foreach (var entry in imported.Entries)
            {
                if (!seen.Add(entry.UriOrJson)) continue;
                if (!ProxyUriParser.TryParse(entry.UriOrJson, out var parsed, out _) || parsed == null) continue;
                if (parsed.Kind != ProxyTransportKind.Xray) continue;
                if (!PreferredTcpPorts.Contains(parsed.Port)) continue;
                if (string.IsNullOrWhiteSpace(parsed.Host)) continue;
                pool.Add((entry, parsed.Host, parsed.Port));
                if (pool.Count >= 40) break;
            }
            if (pool.Count >= 40) break;
        }

        if (pool.Count == 0)
        {
            return new List<ImportedProxyEntry>();
        }

        var alive = new List<(ImportedProxyEntry Entry, long RttMs)>();
        var aliveLock = new object();
        using var gate = new SemaphoreSlim(10);

        var tasks = pool.Take(24).Select(async cand =>
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                long rtt = await ProbeTcpConnectRttAsync(cand.Host, cand.Port, 1400, token).ConfigureAwait(false);
                if (rtt > 0)
                {
                    lock (aliveLock)
                    {
                        alive.Add((cand.Entry, rtt));
                    }
                }
            }
            finally
            {
                gate.Release();
            }
        }).ToArray();

        try { await Task.WhenAll(tasks).ConfigureAwait(false); } catch { }

        return alive
            .OrderBy(x => x.RttMs)
            .Take(Math.Max(1, maxCandidates))
            .Select(x => x.Entry)
            .ToList();
    }

    public static async Task<(bool Success, int TunnelPort, string ModeLabel, long LatencyMs, string Error)> StartSmartTunnelAsync(
        string coreDir,
        AppSettings settings,
        IspProfile profile,
        int? bootstrapSocksPort,
        CustomProxyService runner,
        CancellationToken token)
    {
        string lastError = "Smart tunnel could not connect.";
        var accA = TryLoadWarp(settings.WarpAccountAJson);
        var accB = TryLoadWarp(settings.WarpAccountBJson);

        if (accA == null)
        {
            accA = await RegisterWarpAccountAsync(coreDir, bootstrapSocksPort, token).ConfigureAwait(false);
            if (accA != null)
            {
                settings.WarpAccountAJson = JsonSerializer.Serialize(accA);
            }
        }

        if (accA != null && profile.PreferWarpInWarp && accB == null)
        {
            accB = await RegisterWarpAccountAsync(coreDir, bootstrapSocksPort, token).ConfigureAwait(false);
            if (accB != null)
            {
                settings.WarpAccountBJson = JsonSerializer.Serialize(accB);
            }
        }

        var endpoints = new List<string>();
        if (settings.WarpEndpointsByIsp != null &&
            settings.WarpEndpointsByIsp.TryGetValue(profile.Id, out string? savedEp) &&
            !string.IsNullOrWhiteSpace(savedEp))
        {
            endpoints.Add(savedEp.Trim());
        }

        if (accA != null)
        {
            var scanned = await ScanCleanWarpEndpointsAsync(profile, 4, token).ConfigureAwait(false);
            foreach (var (ep, _) in scanned)
            {
                if (!endpoints.Contains(ep, StringComparer.OrdinalIgnoreCase))
                {
                    endpoints.Add(ep);
                }
            }
            if (endpoints.Count == 0)
            {
                endpoints.Add($"162.159.192.1:{profile.PreferredWarpPorts[0]}");
                endpoints.Add($"188.114.96.1:{profile.PreferredWarpPorts[0]}");
            }
        }

        if (accA != null && profile.PreferWarpInWarp && accB != null && endpoints.Count >= 1)
        {
            int tunnelPort = SocksRelayService.ReserveFreeLoopbackPort();
            string outerEp = endpoints[0];
            string innerEp = endpoints.Count > 1 ? endpoints[1] : outerEp;
            string cfg = BuildWarpXrayConfigJson(accA, outerEp, accB, innerEp, profile, tunnelPort);
            var (ok, err) = await runner.StartRawConfigAsync(coreDir, cfg, tunnelPort, token).ConfigureAwait(false);
            if (ok)
            {
                long lat = await VerifyTunnelSocksAsync(tunnelPort, token).ConfigureAwait(false);
                if (lat > 0)
                {
                    settings.WarpEndpointsByIsp ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    settings.WarpEndpointsByIsp[profile.Id] = outerEp;
                    return (true, tunnelPort, "WARP-in-WARP", lat, string.Empty);
                }
                lastError = "WARP-in-WARP probe failed";
            }
            else
            {
                lastError = err;
            }
            runner.Stop();
        }

        if (accA != null)
        {
            foreach (string ep in endpoints.Take(3))
            {
                token.ThrowIfCancellationRequested();
                int tunnelPort = SocksRelayService.ReserveFreeLoopbackPort();
                string cfg = BuildWarpXrayConfigJson(accA, ep, null, null, profile, tunnelPort);
                var (ok, err) = await runner.StartRawConfigAsync(coreDir, cfg, tunnelPort, token).ConfigureAwait(false);
                if (ok)
                {
                    long lat = await VerifyTunnelSocksAsync(tunnelPort, token).ConfigureAwait(false);
                    if (lat > 0)
                    {
                        settings.WarpEndpointsByIsp ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        settings.WarpEndpointsByIsp[profile.Id] = ep;
                        return (true, tunnelPort, "WARP+Noise", lat, string.Empty);
                    }
                    lastError = "WARP+Noise probe failed";
                }
                else
                {
                    lastError = err;
                }
                runner.Stop();
            }
        }

        if (settings.PublicFallbackEnabled)
        {
            var fallbacks = await FetchPublicTcpFallbackConfigsAsync(bootstrapSocksPort, 6, token).ConfigureAwait(false);
            foreach (var entry in fallbacks)
            {
                token.ThrowIfCancellationRequested();
                if (!ProxyUriParser.TryParse(entry.UriOrJson, out var parsed, out _) || parsed == null) continue;
                int tunnelPort = SocksRelayService.ReserveFreeLoopbackPort();
                var (ok, err) = await runner.StartAsync(coreDir, parsed, tunnelPort, token).ConfigureAwait(false);
                if (ok)
                {
                    long lat = await VerifyTunnelSocksAsync(tunnelPort, token).ConfigureAwait(false);
                    if (lat > 0)
                    {
                        return (true, tunnelPort, $"Fallback ({parsed.ProtocolLabel})", lat, string.Empty);
                    }
                    lastError = "Fallback node probe failed";
                }
                else
                {
                    lastError = err;
                }
                runner.Stop();
            }
        }

        return (false, 0, string.Empty, 0, lastError);
    }

    public static WarpCredentials? TryLoadWarp(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var creds = JsonSerializer.Deserialize<WarpCredentials>(json);
            if (creds == null || string.IsNullOrWhiteSpace(creds.PrivateKey) || string.IsNullOrWhiteSpace(creds.AddressV4))
            {
                return null;
            }
            return creds;
        }
        catch
        {
            return null;
        }
    }

    public static MtprotoProxyItem? ParseMtprotoLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) return null;
        if (!line.Contains("proxy?", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            string normalized = line.StartsWith("tg://", StringComparison.OrdinalIgnoreCase)
                ? "https://t.me/" + line["tg://".Length..]
                : line;
            var uri = new Uri(normalized);
            string query = uri.Query.TrimStart('?');
            string server = string.Empty;
            int port = 0;
            string secret = string.Empty;
            foreach (string part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part[..eq].ToLowerInvariant();
                string v = Uri.UnescapeDataString(part[(eq + 1)..]).Trim();
                if (k == "server") server = v;
                else if (k == "port") int.TryParse(v, out port);
                else if (k == "secret") secret = v;
            }
            if (string.IsNullOrWhiteSpace(server) || port is < 1 or > 65535 || string.IsNullOrWhiteSpace(secret))
            {
                return null;
            }
            bool fakeTls = secret.StartsWith("ee", StringComparison.OrdinalIgnoreCase);
            return new MtprotoProxyItem(server, port, secret, fakeTls, 0);
        }
        catch
        {
            return null;
        }
    }

    private static JsonObject BuildWireguardOutbound(string tag, WarpCredentials creds, string endpoint, string dialerProxy)
    {
        var reservedArr = new JsonArray();
        foreach (int r in creds.Reserved ?? [0, 0, 0])
        {
            reservedArr.Add(r);
        }
        return new JsonObject
        {
            ["tag"] = tag,
            ["protocol"] = "wireguard",
            ["settings"] = new JsonObject
            {
                ["secretKey"] = creds.PrivateKey,
                ["address"] = new JsonArray($"{creds.AddressV4}/32", $"{creds.AddressV6}/128"),
                ["peers"] = new JsonArray(new JsonObject
                {
                    ["publicKey"] = string.IsNullOrWhiteSpace(creds.PeerPublicKey) ? DefaultWarpPeerPubKey : creds.PeerPublicKey,
                    ["endpoint"] = endpoint,
                    ["allowedIPs"] = new JsonArray("0.0.0.0/0", "::/0")
                }),
                ["mtu"] = 1280,
                ["reserved"] = reservedArr
            },
            ["streamSettings"] = new JsonObject
            {
                ["sockopt"] = new JsonObject
                {
                    ["dialerProxy"] = dialerProxy
                }
            }
        };
    }

    private static async Task<long> ProbeCloudflareEdgeRttAsync(string ip, int port, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(850);
        try
        {
            using var udp = new UdpClient();
            udp.Client.ReceiveTimeout = 750;
            var sw = Stopwatch.StartNew();
            byte[] probe = new byte[148];
            probe[0] = 0x01;
            Random.Shared.NextBytes(probe.AsSpan(4));
            await udp.SendAsync(probe, probe.Length, ip, port).ConfigureAwait(false);
            var receiveTask = udp.ReceiveAsync(cts.Token).AsTask();
            var completed = await Task.WhenAny(receiveTask, Task.Delay(700, cts.Token)).ConfigureAwait(false);
            sw.Stop();
            if (completed == receiveTask && receiveTask.IsCompletedSuccessfully)
            {
                return Math.Max(1, sw.ElapsedMilliseconds);
            }
        }
        catch
        {
        }

        return await ProbeTcpConnectRttAsync(ip, 443, 750, token).ConfigureAwait(false);
    }

    private static async Task<long> ProbeTcpConnectRttAsync(string host, int port, int timeoutMs, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(timeoutMs);
        using var tcp = new TcpClient { NoDelay = true };
        var sw = Stopwatch.StartNew();
        try
        {
            await tcp.ConnectAsync(host, port, cts.Token).ConfigureAwait(false);
            sw.Stop();
            return Math.Max(1, sw.ElapsedMilliseconds);
        }
        catch
        {
            return 0;
        }
    }

    private static async Task<long> VerifyTunnelSocksAsync(int socksPort, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromSeconds(7));
        try
        {
            using var client = new HttpClient(new SocketsHttpHandler
            {
                Proxy = new WebProxy($"socks5://127.0.0.1:{socksPort}"),
                UseProxy = true,
                ConnectTimeout = TimeSpan.FromSeconds(4.5)
            })
            {
                Timeout = TimeSpan.FromSeconds(6)
            };

            foreach (string url in new[] { "https://api.telegram.org/", "https://www.cloudflare.com/cdn-cgi/trace" })
            {
                try
                {
                    var sw = Stopwatch.StartNew();
                    using var req = new HttpRequestMessage(HttpMethod.Get, url);
                    req.Headers.Add("User-Agent", "Mozilla/5.0 Beshkan/0.3.0");
                    using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
                    sw.Stop();
                    if ((int)resp.StatusCode is >= 200 and < 500)
                    {
                        return Math.Max(1, sw.ElapsedMilliseconds);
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
        return 0;
    }

    private static async Task<string?> GetWithOptionalProxyAsync(string url, int? socksPort, CancellationToken token)
    {
        string? direct = await TryHttpGetAsync(url, null, token).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(direct)) return direct;
        if (socksPort is > 0)
        {
            return await TryHttpGetAsync(url, socksPort, token).ConfigureAwait(false);
        }
        return null;
    }

    private static async Task<string?> TryHttpGetAsync(string url, int? socksPort, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromSeconds(5.5));
        try
        {
            var handler = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(4) };
            if (socksPort is > 0)
            {
                handler.Proxy = new WebProxy($"socks5://127.0.0.1:{socksPort.Value}");
                handler.UseProxy = true;
            }
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Beshkan/0.3.0");
            return await client.GetStringAsync(url, cts.Token).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<string?> PostWithOptionalProxyAsync(string url, string jsonBody, int? socksPort, CancellationToken token)
    {
        string? direct = await TryHttpPostAsync(url, jsonBody, null, token).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(direct)) return direct;
        if (socksPort is > 0)
        {
            return await TryHttpPostAsync(url, jsonBody, socksPort, token).ConfigureAwait(false);
        }
        return null;
    }

    private static async Task<string?> TryHttpPostAsync(string url, string jsonBody, int? socksPort, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            var handler = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(4.5) };
            if (socksPort is > 0)
            {
                handler.Proxy = new WebProxy($"socks5://127.0.0.1:{socksPort.Value}");
                handler.UseProxy = true;
            }
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5.5) };
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
            };
            req.Headers.Add("User-Agent", "okhttp/3.12.1");
            req.Headers.Add("CF-Client-Version", "a-6.11-2223");
            using var resp = await client.SendAsync(req, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private static string NormalizeBase64Key(string raw)
    {
        string s = raw.Trim().Replace('-', '+').Replace('_', '/');
        while (s.Length % 4 != 0) s += '=';
        return s;
    }
}
