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
    private static readonly string[] WarpApiHosts =
    [
        "zero-trust-client.cloudflareclient.com",
        "api.cloudflareclient.com"
    ];

    private static readonly string[] MtprotoFeedUrls =
    [
        "https://raw.githubusercontent.com/SoliSpirit/mtproto/master/verified.txt",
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

    private static readonly string[] WellKnownWarpEndpoints =
    [
        "162.159.192.1:2408",
        "162.159.195.1:500",
        "188.114.97.1:4500",
        "162.159.192.5:1701",
        "8.6.112.1:2408",
        "8.34.70.1:4500"
    ];

    private static readonly HashSet<int> PreferredTcpPorts = [443, 8443, 2053, 2083, 2096, 80, 8080];

    public static async Task<(string PrivateKey, string PublicKey)?> GenerateX25519Async(string coreDir, CancellationToken token)
    {
        string xrayPath = Path.Combine(coreDir, "xray.exe");
        if (File.Exists(xrayPath))
        {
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
                if (proc != null)
                {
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

                    if (priv.Length > 0 && pub.Length > 0)
                    {
                        return (priv, pub);
                    }
                }
            }
            catch
            {
            }
        }

        try
        {
            byte[] privBytes = WarpCrypto.GeneratePrivateKey();
            byte[] pubBytes = WarpCrypto.X25519Dh(privBytes);
            return (Convert.ToBase64String(privBytes), Convert.ToBase64String(pubBytes));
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

        foreach (string host in WarpApiHosts)
        {
            var v0iCreds = await TryRegisterV0iAsync(host, keys.Value, bootstrapSocksPort, token).ConfigureAwait(false);
            if (v0iCreds != null)
            {
                return v0iCreds;
            }
        }

        string legacyBody = JsonSerializer.Serialize(new
        {
            key = keys.Value.PublicKey,
            install_id = string.Empty,
            fcm_token = string.Empty,
            tos = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            model = "PC",
            type = "Android",
            locale = "en_US"
        });

        foreach (string host in WarpApiHosts)
        {
            string? response = await SendJsonWithStrategiesAsync(
                HttpMethod.Post,
                $"https://{host}/v0a2158/reg",
                legacyBody,
                null,
                "okhttp/3.12.1",
                "a-6.11-2223",
                bootstrapSocksPort,
                token).ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(response))
            {
                continue;
            }

            var parsed = ParseWarpConfigResponse(response, keys.Value.PrivateKey);
            if (parsed != null)
            {
                return parsed;
            }
        }

        return null;
    }

    public static async Task<List<(string Endpoint, long RttMs)>> ScanCleanWarpEndpointsAsync(
        IspProfile profile,
        int maxResults,
        CancellationToken token,
        WarpCredentials? creds = null,
        WarpRouteBook? routeBook = null,
        DisguiseKind? preferredDisguise = null)
    {
        var rng = new Random();
        var orderedPrefixes = new List<string>();
        var seenPrefix = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string p in profile.PreferredWarpPrefixes)
        {
            if (seenPrefix.Add(p)) orderedPrefixes.Add(p);
        }
        foreach (string p in IspProfileService.AllConsumerWarpPrefixes)
        {
            if (seenPrefix.Add(p)) orderedPrefixes.Add(p);
        }

        var candidates = new List<(string Ip, int Port)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int[] sampleHosts = [1, 2, 3, 5, 7, 10, 15, 24, 38, 65, 101, 137, 192, 200];

        foreach (string fixedEp in WellKnownWarpEndpoints)
        {
            if (seen.Add(fixedEp))
            {
                int c = fixedEp.LastIndexOf(':');
                candidates.Add((fixedEp[..c], int.Parse(fixedEp[(c + 1)..])));
            }
        }

        foreach (string prefix in orderedPrefixes)
        {
            for (int i = 0; i < 2; i++)
            {
                int host = sampleHosts[rng.Next(sampleHosts.Length)];
                string ip = $"{prefix}.{host}";
                int port = i == 0 && profile.PreferredWarpPorts.Length > 0
                    ? profile.PreferredWarpPorts[rng.Next(profile.PreferredWarpPorts.Length)]
                    : IspProfileService.AllWarpPorts[rng.Next(IspProfileService.AllWarpPorts.Length)];
                if (seen.Add($"{ip}:{port}"))
                {
                    candidates.Add((ip, port));
                }
            }
        }

        byte[] privKey;
        if (creds != null && !string.IsNullOrWhiteSpace(creds.PrivateKey))
        {
            try
            {
                privKey = Convert.FromBase64String(NormalizeBase64Key(creds.PrivateKey));
                if (privKey.Length != 32) privKey = WarpCrypto.GeneratePrivateKey();
            }
            catch
            {
                privKey = WarpCrypto.GeneratePrivateKey();
            }
        }
        else
        {
            privKey = WarpCrypto.GeneratePrivateKey();
        }
        byte[] staticPub = WarpCrypto.X25519Dh(privKey);

        byte[] peerPub;
        try
        {
            string peerKeyStr = creds != null && !string.IsNullOrWhiteSpace(creds.PeerPublicKey)
                ? creds.PeerPublicKey
                : DefaultWarpPeerPubKey;
            peerPub = Convert.FromBase64String(NormalizeBase64Key(peerKeyStr));
            if (peerPub.Length != 32) peerPub = Convert.FromBase64String(DefaultWarpPeerPubKey);
        }
        catch
        {
            peerPub = Convert.FromBase64String(DefaultWarpPeerPubKey);
        }

        DisguiseKind disguise = preferredDisguise ?? (profile.PreferredDisguises.Length > 0 ? profile.PreferredDisguises[0] : DisguiseKind.Quic);
        var results = new List<(string Endpoint, DisguiseKind Disguise, long RttMs)>();
        var resultsLock = new object();
        using var gate = new SemaphoreSlim(16);

        var tasks = candidates.Take(34).Select(async cand =>
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                long rtt = await WarpHandshakeScanner.ProbeEndpointAsync(
                    cand.Ip, cand.Port, privKey, staticPub, peerPub, disguise, 1100, token).ConfigureAwait(false);
                if (rtt > 0)
                {
                    lock (resultsLock)
                    {
                        results.Add(($"{cand.Ip}:{cand.Port}", disguise, rtt));
                    }
                }
            }
            finally
            {
                gate.Release();
            }
        }).ToArray();

        try { await Task.WhenAll(tasks).ConfigureAwait(false); } catch { }

        var book = routeBook ?? new WarpRouteBook();
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return book.AttemptOrder(results, nowMs)
            .Take(Math.Max(1, maxResults))
            .Select(r => (r.Endpoint, r.RttMs))
            .ToList();
    }

    public static string BuildFreedomFragmentXrayConfigJson(XrayFragmentSpec spec, int localSocksPort)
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

        var fragmentOut = new JsonObject
        {
            ["tag"] = "fragment-out",
            ["protocol"] = "freedom",
            ["settings"] = new JsonObject
            {
                ["domainStrategy"] = "AsIs",
                ["fragment"] = new JsonObject
                {
                    ["packets"] = string.IsNullOrWhiteSpace(spec.Packets) ? "tlshello" : spec.Packets,
                    ["length"] = string.IsNullOrWhiteSpace(spec.Length) ? "10-20" : spec.Length,
                    ["interval"] = string.IsNullOrWhiteSpace(spec.Interval) ? "10-20" : spec.Interval
                }
            },
            ["streamSettings"] = new JsonObject
            {
                ["sockopt"] = new JsonObject
                {
                    ["tcpNoDelay"] = true
                }
            }
        };

        var rule = new JsonObject
        {
            ["type"] = "field",
            ["inboundTag"] = new JsonArray("socks-in"),
            ["outboundTag"] = "fragment-out"
        };

        var config = new JsonObject
        {
            ["log"] = new JsonObject { ["loglevel"] = "warning" },
            ["inbounds"] = new JsonArray(inbound),
            ["outbounds"] = new JsonArray(fragmentOut),
            ["routing"] = new JsonObject { ["rules"] = new JsonArray(rule) }
        };

        return config.ToJsonString();
    }

    public static string BuildWarpXrayConfigJson(
        WarpCredentials outer,
        string outerEndpoint,
        WarpCredentials? inner,
        string? innerEndpoint,
        IspProfile profile,
        int localSocksPort,
        DisguiseKind? disguise = null)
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

        DisguiseKind activeDisguise = disguise ?? (profile.PreferredDisguises.Length > 0 ? profile.PreferredDisguises[0] : DisguiseKind.Quic);
        var noiseRules = PacketDisguise.BuildXrayNoises(activeDisguise);
        var noises = new JsonArray();
        foreach (var nr in noiseRules)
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
        settings.RouteBookByIsp ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        settings.WarpEndpointsByIsp ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var routeBook = WarpRouteBook.FromJson(
            settings.RouteBookByIsp.TryGetValue(profile.Id, out string? savedBookJson) ? savedBookJson : null);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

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

        var candidateRoutes = new List<(string Endpoint, DisguiseKind Disguise)>();
        var seenRoutes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DisguiseKind primaryDisguise = profile.PreferredDisguises.Length > 0 ? profile.PreferredDisguises[0] : DisguiseKind.Quic;

        foreach (var known in routeBook.KnownGood(nowMs))
        {
            if (seenRoutes.Add($"{known.Endpoint}|{known.Disguise}"))
            {
                candidateRoutes.Add((known.Endpoint, known.Disguise));
            }
        }

        if (settings.WarpEndpointsByIsp.TryGetValue(profile.Id, out string? savedEp) &&
            !string.IsNullOrWhiteSpace(savedEp) &&
            !savedEp.Contains("162.159.193.", StringComparison.Ordinal))
        {
            string ep = savedEp.Trim();
            if (seenRoutes.Add($"{ep}|{primaryDisguise}"))
            {
                candidateRoutes.Add((ep, primaryDisguise));
            }
        }

        if (accA != null)
        {
            var scanDisguises = profile.PreferredDisguises.Length >= 2
                ? new[] { profile.PreferredDisguises[0], profile.PreferredDisguises[1] }
                : new[] { primaryDisguise };

            foreach (var d in scanDisguises)
            {
                var scanned = await ScanCleanWarpEndpointsAsync(profile, 4, token, accA, routeBook, d).ConfigureAwait(false);
                foreach (var (ep, _) in scanned)
                {
                    if (seenRoutes.Add($"{ep}|{d}"))
                    {
                        candidateRoutes.Add((ep, d));
                    }
                }
                if (candidateRoutes.Count >= 4) break;
            }

            if (candidateRoutes.Count == 0)
            {
                foreach (string fallbackEp in WellKnownWarpEndpoints.Take(2))
                {
                    if (seenRoutes.Add($"{fallbackEp}|{primaryDisguise}"))
                    {
                        candidateRoutes.Add((fallbackEp, primaryDisguise));
                    }
                }
            }
        }

        (string Endpoint, DisguiseKind Disguise, string ModeLabel, long LatencyMs, string Config)? degraded = null;

        if (accA != null && profile.PreferWarpInWarp && accB != null && candidateRoutes.Count >= 1)
        {
            var outerRoute = candidateRoutes[0];
            string innerEp = candidateRoutes.Count > 1 ? candidateRoutes[1].Endpoint : outerRoute.Endpoint;
            int tunnelPort = SocksRelayService.ReserveFreeLoopbackPort();
            string cfg = BuildWarpXrayConfigJson(accA, outerRoute.Endpoint, accB, innerEp, profile, tunnelPort, outerRoute.Disguise);
            var (ok, err) = await runner.StartRawConfigAsync(coreDir, cfg, tunnelPort, token).ConfigureAwait(false);
            if (ok)
            {
                var (lat, tgOk) = await VerifyTunnelSocksAsync(tunnelPort, token).ConfigureAwait(false);
                if (lat > 0 && tgOk)
                {
                    routeBook.RecordSuccess(outerRoute.Endpoint, outerRoute.Disguise, true, nowMs);
                    settings.RouteBookByIsp[profile.Id] = routeBook.ToJson();
                    settings.WarpEndpointsByIsp[profile.Id] = outerRoute.Endpoint;
                    return (true, tunnelPort, "WARP-in-WARP", lat, string.Empty);
                }
                if (lat > 0)
                {
                    routeBook.RecordSuccess(outerRoute.Endpoint, outerRoute.Disguise, false, nowMs);
                    degraded = (outerRoute.Endpoint, outerRoute.Disguise, "WARP-in-WARP", lat, cfg);
                }
                else
                {
                    routeBook.RecordFailure(outerRoute.Endpoint, outerRoute.Disguise);
                    lastError = "WARP-in-WARP probe failed";
                }
            }
            else
            {
                routeBook.RecordFailure(outerRoute.Endpoint, outerRoute.Disguise);
                lastError = err;
            }
            runner.Stop();
        }

        if (accA != null)
        {
            foreach (var cand in candidateRoutes.Take(4))
            {
                token.ThrowIfCancellationRequested();
                int tunnelPort = SocksRelayService.ReserveFreeLoopbackPort();
                string cfg = BuildWarpXrayConfigJson(accA, cand.Endpoint, null, null, profile, tunnelPort, cand.Disguise);
                var (ok, err) = await runner.StartRawConfigAsync(coreDir, cfg, tunnelPort, token).ConfigureAwait(false);
                if (ok)
                {
                    var (lat, tgOk) = await VerifyTunnelSocksAsync(tunnelPort, token).ConfigureAwait(false);
                    if (lat > 0 && tgOk)
                    {
                        routeBook.RecordSuccess(cand.Endpoint, cand.Disguise, true, nowMs);
                        settings.RouteBookByIsp[profile.Id] = routeBook.ToJson();
                        settings.WarpEndpointsByIsp[profile.Id] = cand.Endpoint;
                        return (true, tunnelPort, "WARP+Noise", lat, string.Empty);
                    }
                    if (lat > 0)
                    {
                        routeBook.RecordSuccess(cand.Endpoint, cand.Disguise, false, nowMs);
                        degraded ??= (cand.Endpoint, cand.Disguise, "WARP+Noise", lat, cfg);
                    }
                    else
                    {
                        routeBook.RecordFailure(cand.Endpoint, cand.Disguise);
                        lastError = "WARP+Noise probe failed";
                    }
                }
                else
                {
                    routeBook.RecordFailure(cand.Endpoint, cand.Disguise);
                    lastError = err;
                }
                runner.Stop();
            }
        }

        if (degraded != null && accA != null)
        {
            int tunnelPort = SocksRelayService.ReserveFreeLoopbackPort();
            var dVal = degraded.Value;
            string cfg = dVal.ModeLabel == "WARP-in-WARP" && accB != null
                ? BuildWarpXrayConfigJson(accA, dVal.Endpoint, accB, dVal.Endpoint, profile, tunnelPort, dVal.Disguise)
                : BuildWarpXrayConfigJson(accA, dVal.Endpoint, null, null, profile, tunnelPort, dVal.Disguise);
            var (ok, _) = await runner.StartRawConfigAsync(coreDir, cfg, tunnelPort, token).ConfigureAwait(false);
            if (ok)
            {
                settings.RouteBookByIsp[profile.Id] = routeBook.ToJson();
                settings.WarpEndpointsByIsp[profile.Id] = dVal.Endpoint;
                return (true, tunnelPort, dVal.ModeLabel, dVal.LatencyMs, string.Empty);
            }
            runner.Stop();
        }

        settings.RouteBookByIsp[profile.Id] = routeBook.ToJson();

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
                    var (lat, _) = await VerifyTunnelSocksAsync(tunnelPort, token).ConfigureAwait(false);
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

    private static async Task<WarpCredentials?> TryRegisterV0iAsync(
        string host,
        (string PrivateKey, string PublicKey) keys,
        int? bootstrapSocksPort,
        CancellationToken token)
    {
        string regBody = JsonSerializer.Serialize(new
        {
            install_id = string.Empty,
            tos = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            key = keys.PublicKey,
            fcm_token = string.Empty,
            type = "ios",
            locale = "en_US"
        });

        string? regResp = await SendJsonWithStrategiesAsync(
            HttpMethod.Post,
            $"https://{host}/v0i1909051800/reg",
            regBody,
            null,
            "CloudflareWarp/1.0",
            null,
            bootstrapSocksPort,
            token).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(regResp))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(regResp);
            var root = doc.RootElement.TryGetProperty("result", out var resEl) ? resEl : doc.RootElement;
            string id = root.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
            string authToken = root.TryGetProperty("token", out var tokEl) ? tokEl.GetString() ?? string.Empty : string.Empty;
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(authToken))
            {
                return ParseWarpConfigResponse(regResp, keys.PrivateKey);
            }

            string patchResp = await SendJsonWithStrategiesAsync(
                HttpMethod.Patch,
                $"https://{host}/v0i1909051800/reg/{id}",
                "{\"warp_enabled\":true}",
                authToken,
                "CloudflareWarp/1.0",
                null,
                bootstrapSocksPort,
                token).ConfigureAwait(false) ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(patchResp))
            {
                var patched = ParseWarpConfigResponse(patchResp, keys.PrivateKey);
                if (patched != null)
                {
                    return patched;
                }
            }

            return ParseWarpConfigResponse(regResp, keys.PrivateKey);
        }
        catch
        {
            return null;
        }
    }

    private static WarpCredentials? ParseWarpConfigResponse(string response, string privateKey)
    {
        try
        {
            using var doc = JsonDocument.Parse(response);
            var root = doc.RootElement.TryGetProperty("result", out var resEl) ? resEl : doc.RootElement;
            var cfg = root.GetProperty("config");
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

            return new WarpCredentials(privateKey, v4, v6, reserved, peerPub);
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

    private static async Task<(long LatencyMs, bool TelegramVerified)> VerifyTunnelSocksAsync(int socksPort, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromSeconds(7));

        var mtprotoTask = TelegramMtprotoProbe.ProbeAnyDcViaSocks5Async(socksPort, 3500, cts.Token);
        var httpsTask = ProbeTunnelHttpsAsync(socksPort, cts.Token);
        await Task.WhenAll(mtprotoTask, httpsTask).ConfigureAwait(false);

        long mtprotoMs = mtprotoTask.Result;
        long httpsMs = httpsTask.Result;
        bool tgVerified = mtprotoMs > 0;
        long best = mtprotoMs > 0 ? mtprotoMs : httpsMs;
        return (best, tgVerified);
    }

    private static async Task<long> ProbeTunnelHttpsAsync(int socksPort, CancellationToken token)
    {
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
                    req.Headers.Add("User-Agent", "Mozilla/5.0 Beshkan/0.4.0");
                    using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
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
        string? direct = await TryHttpGetAsync(url, null, useSplit: false, token).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(direct)) return direct;

        string? split = await TryHttpGetAsync(url, null, useSplit: true, token).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(split)) return split;

        if (socksPort is > 0)
        {
            return await TryHttpGetAsync(url, socksPort, useSplit: false, token).ConfigureAwait(false);
        }
        return null;
    }

    private static async Task<string?> TryHttpGetAsync(string url, int? socksPort, bool useSplit, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            HttpClient client;
            if (useSplit && socksPort == null)
            {
                client = SplitHelloHttp.CreateSplitHttpClient(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(5.5));
            }
            else
            {
                var handler = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(4) };
                if (socksPort is > 0)
                {
                    handler.Proxy = new WebProxy($"socks5://127.0.0.1:{socksPort.Value}");
                    handler.UseProxy = true;
                }
                client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
            }

            using (client)
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Beshkan/0.4.0");
                return await client.GetStringAsync(url, cts.Token).ConfigureAwait(false);
            }
        }
        catch
        {
            return null;
        }
    }

    private static async Task<string?> SendJsonWithStrategiesAsync(
        HttpMethod method,
        string url,
        string jsonBody,
        string? bearerToken,
        string userAgent,
        string? cfClientVersion,
        int? socksPort,
        CancellationToken token)
    {
        string? direct = await TrySendJsonAsync(method, url, jsonBody, bearerToken, userAgent, cfClientVersion, null, useSplit: false, token).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(direct)) return direct;

        string? split = await TrySendJsonAsync(method, url, jsonBody, bearerToken, userAgent, cfClientVersion, null, useSplit: true, token).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(split)) return split;

        if (socksPort is > 0)
        {
            return await TrySendJsonAsync(method, url, jsonBody, bearerToken, userAgent, cfClientVersion, socksPort, useSplit: false, token).ConfigureAwait(false);
        }
        return null;
    }

    private static async Task<string?> TrySendJsonAsync(
        HttpMethod method,
        string url,
        string jsonBody,
        string? bearerToken,
        string userAgent,
        string? cfClientVersion,
        int? socksPort,
        bool useSplit,
        CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromSeconds(7));
        try
        {
            HttpClient client;
            if (useSplit && socksPort == null)
            {
                client = SplitHelloHttp.CreateSplitHttpClient(TimeSpan.FromSeconds(4.5), TimeSpan.FromSeconds(6.5));
            }
            else
            {
                var handler = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(4.5) };
                if (socksPort is > 0)
                {
                    handler.Proxy = new WebProxy($"socks5://127.0.0.1:{socksPort.Value}");
                    handler.UseProxy = true;
                }
                client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5.5) };
            }

            using (client)
            using (var req = new HttpRequestMessage(method, url)
            {
                Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
            })
            {
                req.Headers.Add("User-Agent", userAgent);
                if (!string.IsNullOrWhiteSpace(cfClientVersion))
                {
                    req.Headers.Add("CF-Client-Version", cfClientVersion);
                }
                if (!string.IsNullOrWhiteSpace(bearerToken))
                {
                    req.Headers.Add("Authorization", "Bearer " + bearerToken);
                }
                using var resp = await client.SendAsync(req, cts.Token).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) return null;
                return await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            }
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
