namespace Beshkan.Services;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Beshkan.Models;

public static class ProxyPingService
{
    public const int DefaultTimeoutMs = 1800;
    public const int DefaultMaxConcurrency = 48;

    public static (string Host, int Port)? ExtractHostPort(string? uriOrJson)
    {
        if (string.IsNullOrWhiteSpace(uriOrJson)) return null;
        if (ProxyUriParser.TryParse(uriOrJson, out var parsed, out _) && parsed != null)
        {
            if (!string.IsNullOrWhiteSpace(parsed.Host) && parsed.Port is >= 1 and <= 65535)
            {
                return (parsed.Host.Trim(), parsed.Port);
            }
            string? jsonStr = parsed.RawXrayConfigJson ?? parsed.XrayOutboundJson;
            if (!string.IsNullOrWhiteSpace(jsonStr))
            {
                return TryExtractFromXrayJson(jsonStr);
            }
        }
        return null;
    }

    private static (string Host, int Port)? TryExtractFromXrayJson(string json)
    {
        try
        {
            var root = JsonNode.Parse(json) as JsonObject;
            if (root == null) return null;
            JsonObject? outbound = null;
            if (root["outbounds"] is JsonArray arr)
            {
                foreach (var n in arr)
                {
                    if (n is not JsonObject ob) continue;
                    string proto = ob["protocol"]?.ToString()?.ToLowerInvariant() ?? string.Empty;
                    if (proto.Length > 0 && proto is not ("freedom" or "blackhole" or "dns" or "loopback"))
                    {
                        outbound = ob;
                        break;
                    }
                }
            }
            else if (root.ContainsKey("protocol"))
            {
                outbound = root;
            }
            var settings = outbound?["settings"] as JsonObject;
            if (settings == null) return null;

            JsonObject? target = (settings["vnext"] as JsonArray)?[0] as JsonObject
                ?? (settings["servers"] as JsonArray)?[0] as JsonObject
                ?? settings;

            string host = target?["address"]?.ToString()?.Trim() ?? string.Empty;
            int port = int.TryParse(target?["port"]?.ToString(), out int p) ? p : 0;
            if (host.Length > 0 && port is >= 1 and <= 65535)
            {
                return (host, port);
            }
        }
        catch
        {
        }
        return null;
    }

    public static async Task<Dictionary<string, long>> PingAllAsync(
        IReadOnlyList<ProxyConfigEntry> configs,
        int timeoutMs = DefaultTimeoutMs,
        int maxConcurrency = DefaultMaxConcurrency,
        IProgress<(int Completed, int Total)>? progress = null,
        CancellationToken token = default)
    {
        var results = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        int total = configs.Count;
        if (total == 0)
        {
            return new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        }

        var endpointProbes = new ConcurrentDictionary<string, Task<long>>(StringComparer.OrdinalIgnoreCase);
        using var gate = new SemaphoreSlim(Math.Max(1, maxConcurrency));
        int done = 0;

        Task<long> GetOrProbeAsync(string host, int port)
        {
            string key = $"{host}:{port}";
            return endpointProbes.GetOrAdd(key, _ => ProbeEndpointAsync(host, port, timeoutMs, gate, token));
        }

        var tasks = configs.Select(async entry =>
        {
            long ping = -1;
            try
            {
                var hp = ExtractHostPort(entry.UriOrJson);
                if (hp.HasValue)
                {
                    ping = await GetOrProbeAsync(hp.Value.Host, hp.Value.Port).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                ping = -1;
            }

            results[entry.Id] = ping;
            int current = Interlocked.Increment(ref done);
            if (current == total || current % 10 == 0 || total <= 60)
            {
                progress?.Report((current, total));
            }
        }).ToArray();

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return new Dictionary<string, long>(results, StringComparer.OrdinalIgnoreCase);
    }

    public static async Task<List<ProxyConfigEntry>> PingAllAndSortAsync(
        IReadOnlyList<ProxyConfigEntry> configs,
        IProgress<(int Done, int Total)>? progress = null,
        CancellationToken token = default,
        int timeoutMs = DefaultTimeoutMs)
    {
        var map = await PingAllAsync(configs, timeoutMs, DefaultMaxConcurrency, progress, token).ConfigureAwait(false);
        foreach (var entry in configs)
        {
            if (map.TryGetValue(entry.Id, out long rtt))
            {
                entry.PingMs = rtt;
            }
        }
        return SortByPing(configs);
    }

    public static List<ProxyConfigEntry> SortByPing(IEnumerable<ProxyConfigEntry> configs)
    {
        return configs
            .OrderBy(c => c.PingMs is > 0 ? 0 : (c.PingMs is null or 0 ? 1 : 2))
            .ThenBy(c => c.PingMs is > 0 ? c.PingMs.Value : long.MaxValue)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static async Task<long> ProbeEndpointAsync(
        string host,
        int port,
        int timeoutMs,
        SemaphoreSlim gate,
        CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            attemptCts.CancelAfter(Math.Max(300, timeoutMs));
            using var tcp = new TcpClient { NoDelay = true };
            var sw = Stopwatch.StartNew();
            await tcp.ConnectAsync(host, port, attemptCts.Token).ConfigureAwait(false);
            sw.Stop();
            return Math.Max(1, sw.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return -1;
        }
        finally
        {
            gate.Release();
        }
    }
}