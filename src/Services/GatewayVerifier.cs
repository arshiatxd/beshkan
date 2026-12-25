using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Beshkan.Models;

namespace Beshkan.Services
{
    public sealed class GatewayVerifier : IDisposable
    {
        private const string GatewayUrl = "https://discord.com/api/v9/gateway";
        private const string UpdaterProbeUrl = "https://stable.dl2.discordapp.net/";
        private const string FallbackUpdaterIp = "34.126.226.51";
        private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Beshkan/0.4.0";
        private static readonly string[] FallbackCloudflareEdges =
        {
            "162.159.135.232",
            "162.159.137.232",
            "162.159.136.232",
            "162.159.138.232"
        };

        private readonly int _socksPort;
        private readonly CleanDnsService? _dnsService;
        private readonly HttpClient _proxied;

        public GatewayVerifier(int socksPort = 1080)
            : this(null, socksPort)
        {
        }

        public GatewayVerifier(CleanDnsService? dnsService, int socksPort = 1080)
        {
            _dnsService = dnsService;
            _socksPort = socksPort;
            _proxied = new HttpClient(new SocketsHttpHandler
            {
                Proxy = new WebProxy($"socks5://127.0.0.1:{_socksPort}"),
                UseProxy = true,
                ConnectTimeout = TimeSpan.FromSeconds(3.2)
            })
            {
                Timeout = TimeSpan.FromSeconds(4.2)
            };
        }

        public static bool IsPoisonedIp(IPAddress? addr)
        {
            if (addr == null)
            {
                return true;
            }

            if (IPAddress.IsLoopback(addr) ||
                addr.Equals(IPAddress.Any) ||
                addr.Equals(IPAddress.IPv6Any) ||
                addr.Equals(IPAddress.None) ||
                addr.Equals(IPAddress.IPv6None))
            {
                return true;
            }

            if (CleanDnsService.IsKnownIspBlockIp(addr))
            {
                return true;
            }

            if (addr.AddressFamily == AddressFamily.InterNetwork)
            {
                return CleanDnsService.IsPoisonedOrInvalidIPv4(addr);
            }

            if (addr.AddressFamily == AddressFamily.InterNetworkV6 && addr.IsIPv4MappedToIPv6)
            {
                return CleanDnsService.IsPoisonedOrInvalidIPv4(addr.MapToIPv4());
            }

            return false;
        }

        public async Task<(bool Success, long LatencyMs, string Detail)> VerifyDiscordAsync(int maxAttempts, CancellationToken token)
        {
            string lastDetail = "Discord Gateway unreachable (network filtered)";

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                token.ThrowIfCancellationRequested();

                var gatewayTask = MeasureGatewayAsync(token, attempt);
                var updaterTask = VerifyUpdaterReachableAsync(token);
                await Task.WhenAll(gatewayTask, updaterTask).ConfigureAwait(false);

                long latency = gatewayTask.Result;
                bool updaterOk = updaterTask.Result;

                if (latency > 0 && updaterOk)
                {
                    return (true, latency, "Gateway and Updater verified");
                }

                lastDetail = latency > 0
                    ? "Discord Updater CDN unreachable (stable.dl2.discordapp.net)"
                    : "Discord Gateway unreachable (network filtered)";

                if (attempt < maxAttempts)
                {
                    await Task.Delay(300, token).ConfigureAwait(false);
                }
            }

            return (false, 0, lastDetail);
        }

        public async Task<long> PingDiscordAsync(CancellationToken token) =>
            await MeasureGatewayAsync(token, 1).ConfigureAwait(false);

        public async Task<(bool Success, long LatencyMs, string Detail)> VerifyGameDomainsAsync(IReadOnlyList<string>? domains, int maxAttempts, CancellationToken token)
        {
            if (domains == null || domains.Count == 0)
            {
                return (false, 0, "No domains configured for verification");
            }

            var targets = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in domains)
            {
                string? norm = DomainListBuilder.NormalizeDomain(d);
                if (norm != null && seen.Add(norm))
                {
                    targets.Add(norm);
                    if (targets.Count == 5)
                    {
                        break;
                    }
                }
            }

            if (targets.Count == 0)
            {
                return (false, 0, "No valid domain candidates found");
            }

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                token.ThrowIfCancellationRequested();

                using var batchCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                var winnerTcs = new TaskCompletionSource<(long LatencyMs, string Domain)?>(TaskCreationOptions.RunContinuationsAsynchronously);
                var probeTasks = new List<Task>(targets.Count);

                foreach (string domain in targets)
                {
                    probeTasks.Add(ProbeCandidateToWinnerAsync(domain, winnerTcs, batchCts));
                }

                await Task.WhenAll(probeTasks).ConfigureAwait(false);
                if (winnerTcs.Task.IsCompletedSuccessfully && winnerTcs.Task.Result is { LatencyMs: > 0 } winner)
                {
                    return (true, winner.LatencyMs, $"Connected to {winner.Domain}");
                }

                if (attempt < maxAttempts)
                {
                    await Task.Delay(300, token).ConfigureAwait(false);
                }
            }

            return (false, 0, "Target domains unreachable (network filtered)");
        }

        private async Task ProbeCandidateToWinnerAsync(
            string domain,
            TaskCompletionSource<(long LatencyMs, string Domain)?> winnerTcs,
            CancellationTokenSource batchCts)
        {
            try
            {
                long latency = await ProbeDomainLatencyAsync(domain, batchCts.Token).ConfigureAwait(false);
                if (latency > 0 && winnerTcs.TrySetResult((latency, domain)))
                {
                    try
                    {
                        batchCts.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
            }
        }

        public async Task<(bool Success, long LatencyMs, string Detail)> VerifySocialAppAsync(GameEntry socialApp, CancellationToken token)
        {
            if (socialApp is null)
            {
                return (false, 0, "Invalid social app entry");
            }

            string id = (socialApp.Id ?? string.Empty).Trim().ToLowerInvariant();
            if (id == "spotify")
            {
                var webTask = ProbeFirstReachableAsync(new[] { "open.spotify.com", "api-partner.spotify.com", "accounts.spotify.com" }, token);
                var scdnImageTask = ProbeFirstReachableAsync(new[] { "i.scdn.co", "mosaic.scdn.co" }, token);
                var spotifyCdnImageTask = ProbeFirstReachableAsync(new[] { "image-cdn-fa.spotifycdn.com", "image-cdn-ak.spotifycdn.com", "pickasso.spotifycdn.com" }, token);
                await Task.WhenAll(webTask, scdnImageTask, spotifyCdnImageTask).ConfigureAwait(false);

                long webLatency = webTask.Result.LatencyMs;
                long scdnLatency = scdnImageTask.Result.LatencyMs;
                long cdnLatency = spotifyCdnImageTask.Result.LatencyMs;

                if (webLatency > 0 && scdnLatency > 0 && cdnLatency > 0)
                {
                    return (true, webLatency, "Spotify Web and Artwork CDNs verified");
                }

                if (webLatency > 0)
                {
                    return (false, 0, "Spotify artwork CDNs unreachable (i.scdn.co / image-cdn)");
                }

                return (false, 0, "Spotify unreachable (network filtered)");
            }

            if (id == "telegram")
            {
                var mtprotoTask = TelegramMtprotoProbe.ProbeAnyDcViaSocks5Async(_socksPort, 3000, token);
                var webTask = ProbeFirstReachableAsync(new[] { "web.telegram.org", "t.me" }, token);
                var wsTask = ProbeFirstReachableAsync(new[] { "kws2.web.telegram.org", "venus.web.telegram.org", "pluto.web.telegram.org", "flora.web.telegram.org" }, token);
                await Task.WhenAll(mtprotoTask, webTask, wsTask).ConfigureAwait(false);

                long mtprotoLatency = mtprotoTask.Result;
                long webLatency = webTask.Result.LatencyMs;
                long wsLatency = wsTask.Result.LatencyMs;

                if (mtprotoLatency > 0)
                {
                    return (true, mtprotoLatency, "Telegram MTProto DC verified");
                }

                if (webLatency > 0 && wsLatency > 0)
                {
                    return (true, Math.Min(webLatency, wsLatency), "Telegram Web and DC endpoints verified");
                }

                return (false, 0, webLatency > 0
                    ? "Telegram DC nodes unreachable (149.154.* filtered)"
                    : "Telegram unreachable (149.154.* / ISP filtered)");
            }

            if (id == "youtube")
            {
                var webTask = ProbeFirstReachableAsync(new[] { "www.youtube.com", "m.youtube.com", "youtu.be" }, token);
                var mediaTask = ProbeFirstReachableAsync(new[] { "i.ytimg.com", "youtubei.googleapis.com", "yt3.ggpht.com" }, token);
                await Task.WhenAll(webTask, mediaTask).ConfigureAwait(false);

                long webLatency = webTask.Result.LatencyMs;
                long mediaLatency = mediaTask.Result.LatencyMs;

                if (webLatency > 0 && mediaLatency > 0)
                {
                    return (true, Math.Min(webLatency, mediaLatency), "YouTube Web and Media CDNs verified");
                }

                return (false, 0, webLatency > 0
                    ? "YouTube media CDN unreachable (ytimg / googleapis filtered)"
                    : "YouTube unreachable (network filtered)");
            }

            if (id == "instagram")
            {
                var webTask = ProbeFirstReachableAsync(new[] { "www.instagram.com", "i.instagram.com" }, token);
                var cdnTask = ProbeFirstReachableAsync(new[] { "static.cdninstagram.com", "scontent.cdninstagram.com" }, token);
                await Task.WhenAll(webTask, cdnTask).ConfigureAwait(false);

                long webLatency = webTask.Result.LatencyMs;
                long cdnLatency = cdnTask.Result.LatencyMs;

                if (webLatency > 0 && cdnLatency > 0)
                {
                    return (true, Math.Min(webLatency, cdnLatency), "Instagram Web and CDN verified");
                }

                return (false, 0, webLatency > 0
                    ? "Instagram CDN unreachable (cdninstagram.com filtered)"
                    : "Instagram unreachable (network filtered)");
            }

            return await VerifyGameDomainsAsync(socialApp.Domains, 2, token).ConfigureAwait(false);
        }

        public async Task<long> PingGameDomainAsync(string domain, CancellationToken token)
        {
            string? normalized = DomainListBuilder.NormalizeDomain(domain);
            if (normalized == null)
            {
                return 0;
            }

            return await ProbeDomainLatencyAsync(normalized, token).ConfigureAwait(false);
        }

        private async Task<(long LatencyMs, string? Domain)> ProbeFirstReachableAsync(IReadOnlyList<string> candidates, CancellationToken token)
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                string? norm = DomainListBuilder.NormalizeDomain(candidates[i]);
                if (norm is null)
                {
                    continue;
                }

                long latency = await ProbeDomainLatencyAsync(norm, token).ConfigureAwait(false);
                if (latency > 0)
                {
                    return (latency, norm);
                }
            }

            return (0, null);
        }

        private async Task<long> ProbeDomainLatencyAsync(string normalizedDomain, CancellationToken token)
        {
            long latency = await ProbeDomainViaSocks5Async(normalizedDomain, token).ConfigureAwait(false);
            if (latency > 0)
            {
                return latency;
            }

            return await ProbeDomainDirectAsync(normalizedDomain, token).ConfigureAwait(false);
        }

        private async Task<long> MeasureGatewayAsync(CancellationToken token, int attempt)
        {
            long latency = await MeasureProxiedHttpAsync(token).ConfigureAwait(false);
            if (latency > 0)
            {
                return latency;
            }

            return await Task.Run(() => MeasureWithCurl(token, attempt), token).ConfigureAwait(false);
        }

        private async Task<bool> VerifyUpdaterReachableAsync(CancellationToken token)
        {
            if (await VerifyUpdaterHttpAsync(token).ConfigureAwait(false))
            {
                return true;
            }

            return await Task.Run(() => VerifyUpdaterWithCurl(token), token).ConfigureAwait(false);
        }

        private async Task<long> MeasureProxiedHttpAsync(CancellationToken token)
        {
            try
            {
                var timer = Stopwatch.StartNew();
                using var request = new HttpRequestMessage(HttpMethod.Get, GatewayUrl);
                request.Headers.Add("User-Agent", UserAgent);

                using var response = await _proxied.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return 0;
                }

                string body = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                timer.Stop();
                return IsGatewayPayload(body) ? Math.Max(1, timer.ElapsedMilliseconds) : 0;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return 0;
            }
        }

        private async Task<bool> VerifyUpdaterHttpAsync(CancellationToken token)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, UpdaterProbeUrl);
                request.Headers.Add("User-Agent", UserAgent);

                using var response = await _proxied.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                return IsValidHttpStatus((int)response.StatusCode);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        private long MeasureWithCurl(CancellationToken token, int attempt)
        {
            token.ThrowIfCancellationRequested();

            string curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
            if (!File.Exists(curl))
            {
                return 0;
            }

            int safeAttempt = Math.Max(1, attempt);
            int idx1 = (safeAttempt - 1) * 2 % FallbackCloudflareEdges.Length;
            int idx2 = ((safeAttempt - 1) * 2 + 1) % FallbackCloudflareEdges.Length;

            string edge1 = FallbackCloudflareEdges[idx1];
            var (out1, ms1) = RunCurlCommand(curl, $"-s -m 3 --socks5 127.0.0.1:{_socksPort} --resolve discord.com:443:{edge1} {GatewayUrl}", token);
            if (ms1 > 0 && IsGatewayPayload(out1))
            {
                return ms1;
            }

            token.ThrowIfCancellationRequested();

            string edge2 = FallbackCloudflareEdges[idx2];
            var (out2, ms2) = RunCurlCommand(curl, $"-s -m 3 --socks5 127.0.0.1:{_socksPort} --resolve discord.com:443:{edge2} {GatewayUrl}", token);
            if (ms2 > 0 && IsGatewayPayload(out2))
            {
                return ms2;
            }

            token.ThrowIfCancellationRequested();

            var (outRelay, msRelay) = RunCurlCommand(curl, $"-s -m 3 --socks5-hostname 127.0.0.1:{_socksPort} {GatewayUrl}", token);
            return msRelay > 0 && IsGatewayPayload(outRelay) ? msRelay : 0;
        }

        private bool VerifyUpdaterWithCurl(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();

            string curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
            if (!File.Exists(curl))
            {
                return false;
            }

            var (relayOut, relayMs) = RunCurlCommand(curl, $"-s -o NUL -w \"%{{http_code}}\" -m 3 --socks5-hostname 127.0.0.1:{_socksPort} {UpdaterProbeUrl}", token);
            if (relayMs > 0 && int.TryParse(relayOut.Trim(), out int relayCode) && IsValidHttpStatus(relayCode))
            {
                return true;
            }

            token.ThrowIfCancellationRequested();

            var (pinnedOut, pinnedMs) = RunCurlCommand(curl, $"-s -o NUL -w \"%{{http_code}}\" -m 3 --socks5 127.0.0.1:{_socksPort} --resolve stable.dl2.discordapp.net:443:{FallbackUpdaterIp} {UpdaterProbeUrl}", token);
            return pinnedMs > 0 && int.TryParse(pinnedOut.Trim(), out int pinnedCode) && IsValidHttpStatus(pinnedCode);
        }

        private static (string Output, long ElapsedMs) RunCurlCommand(string curlPath, string arguments, CancellationToken token)
        {
            try
            {
                var timer = Stopwatch.StartNew();
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = curlPath,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
                if (process == null)
                {
                    return (string.Empty, 0);
                }

                using var registration = token.Register(() =>
                {
                    try
                    {
                        process.Kill();
                    }
                    catch
                    {
                    }
                });

                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(3400);
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                    }
                }
                catch
                {
                }

                timer.Stop();
                token.ThrowIfCancellationRequested();
                return (output, Math.Max(1, timer.ElapsedMilliseconds));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return (string.Empty, 0);
            }
        }

        private async Task<long> ProbeDomainViaSocks5Async(string domain, CancellationToken token)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeoutCts.CancelAfter(3500);
                var linkedToken = timeoutCts.Token;

                var timer = Stopwatch.StartNew();
                using var client = new TcpClient
                {
                    NoDelay = true
                };
                await client.ConnectAsync(IPAddress.Loopback, _socksPort, linkedToken).ConfigureAwait(false);

                using var netStream = client.GetStream();

                byte[] greeting = new byte[] { 0x05, 0x01, 0x00 };
                await netStream.WriteAsync(greeting, 0, greeting.Length, linkedToken).ConfigureAwait(false);

                byte[] greetingResponse = new byte[2];
                await ReadExactAsync(netStream, greetingResponse, 0, 2, linkedToken).ConfigureAwait(false);
                if (greetingResponse[0] != 0x05 || greetingResponse[1] != 0x00)
                {
                    return 0;
                }

                byte[] domainBytes = Encoding.ASCII.GetBytes(domain);
                if (domainBytes.Length == 0 || domainBytes.Length > 255)
                {
                    return 0;
                }

                byte[] connectRequest = new byte[7 + domainBytes.Length];
                connectRequest[0] = 0x05;
                connectRequest[1] = 0x01;
                connectRequest[2] = 0x00;
                connectRequest[3] = 0x03;
                connectRequest[4] = (byte)domainBytes.Length;
                Buffer.BlockCopy(domainBytes, 0, connectRequest, 5, domainBytes.Length);
                connectRequest[5 + domainBytes.Length] = 0x01;
                connectRequest[6 + domainBytes.Length] = 0xBB;

                await netStream.WriteAsync(connectRequest, 0, connectRequest.Length, linkedToken).ConfigureAwait(false);

                byte[] connectHeader = new byte[4];
                await ReadExactAsync(netStream, connectHeader, 0, 4, linkedToken).ConfigureAwait(false);
                if (connectHeader[0] != 0x05 || connectHeader[1] != 0x00)
                {
                    return 0;
                }

                int boundAddrLen = connectHeader[3] switch
                {
                    0x01 => 4,
                    0x04 => 16,
                    0x03 => -1,
                    _ => throw new InvalidOperationException()
                };

                if (boundAddrLen == -1)
                {
                    byte[] lenBuf = new byte[1];
                    await ReadExactAsync(netStream, lenBuf, 0, 1, linkedToken).ConfigureAwait(false);
                    boundAddrLen = lenBuf[0];
                }

                byte[] boundRemainder = new byte[boundAddrLen + 2];
                await ReadExactAsync(netStream, boundRemainder, 0, boundRemainder.Length, linkedToken).ConfigureAwait(false);

                using var sslStream = new SslStream(netStream, false);
                var sslOptions = CreateTlsOptions(domain);

                await sslStream.AuthenticateAsClientAsync(sslOptions, linkedToken).ConfigureAwait(false);
                if (!await SendHttpHeadProbeAsync(sslStream, domain, linkedToken).ConfigureAwait(false))
                {
                    return 0;
                }

                timer.Stop();
                return Math.Max(1, timer.ElapsedMilliseconds);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return 0;
            }
        }

        private async Task<long> ProbeDomainDirectAsync(string domain, CancellationToken token)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeoutCts.CancelAfter(3000);
                var linkedToken = timeoutCts.Token;

                IPAddress? targetIp = null;
                if (_dnsService != null)
                {
                    targetIp = await _dnsService.ResolveIPv4Async(domain, 0, linkedToken).ConfigureAwait(false);
                }

                if (targetIp == null)
                {
                    var addresses = await Dns.GetHostAddressesAsync(domain, linkedToken).ConfigureAwait(false);
                    foreach (var addr in addresses)
                    {
                        if (!IsPoisonedIp(addr))
                        {
                            targetIp = addr;
                            break;
                        }
                    }
                }

                if (targetIp == null)
                {
                    return 0;
                }

                var timer = Stopwatch.StartNew();
                using var client = new TcpClient
                {
                    NoDelay = true
                };
                await client.ConnectAsync(targetIp, 443, linkedToken).ConfigureAwait(false);

                using var netStream = client.GetStream();
                using var sslStream = new SslStream(netStream, false);
                var sslOptions = CreateTlsOptions(domain);

                await sslStream.AuthenticateAsClientAsync(sslOptions, linkedToken).ConfigureAwait(false);
                if (!await SendHttpHeadProbeAsync(sslStream, domain, linkedToken).ConfigureAwait(false))
                {
                    return 0;
                }

                timer.Stop();
                return Math.Max(1, timer.ElapsedMilliseconds);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return 0;
            }
        }

        private static SslClientAuthenticationOptions CreateTlsOptions(string domain) =>
            new()
            {
                TargetHost = domain,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                ApplicationProtocols = new List<SslApplicationProtocol> { SslApplicationProtocol.Http11 }
            };

        private static async Task<bool> SendHttpHeadProbeAsync(SslStream sslStream, string domain, CancellationToken token)
        {
            string req = $"HEAD / HTTP/1.1\r\nHost: {domain}\r\nUser-Agent: {UserAgent}\r\nAccept: */*\r\nConnection: close\r\n\r\n";
            byte[] reqBytes = Encoding.ASCII.GetBytes(req);
            await sslStream.WriteAsync(reqBytes, token).ConfigureAwait(false);
            await sslStream.FlushAsync(token).ConfigureAwait(false);

            byte[] buffer = new byte[2048];
            int totalRead = 0;
            while (totalRead < buffer.Length)
            {
                int read = await sslStream.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead), token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                totalRead += read;
                string partial = Encoding.ASCII.GetString(buffer, 0, totalRead);
                if (partial.Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    break;
                }
            }

            if (totalRead < 12)
            {
                return false;
            }

            string responseText = Encoding.ASCII.GetString(buffer, 0, totalRead);
            int headerEnd = responseText.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            string headerBlock = headerEnd >= 0 ? responseText[..headerEnd] : responseText;

            if (headerBlock.Contains("peyvandha.ir", StringComparison.OrdinalIgnoreCase)
                || headerBlock.Contains("10.10.34.", StringComparison.Ordinal)
                || headerBlock.Contains("195.175.254.", StringComparison.Ordinal))
            {
                return false;
            }

            int lineEnd = headerBlock.IndexOf("\r\n", StringComparison.Ordinal);
            string statusLine = lineEnd >= 0 ? headerBlock[..lineEnd] : headerBlock;
            if (!statusLine.StartsWith("HTTP/", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            int spaceIdx = statusLine.IndexOf(' ');
            if (spaceIdx < 0)
            {
                return false;
            }

            string remainder = statusLine[(spaceIdx + 1)..].TrimStart();
            if (remainder.Length < 3)
            {
                return false;
            }

            return int.TryParse(remainder.AsSpan(0, 3), out int statusCode)
                && IsValidHttpStatus(statusCode);
        }

        private static async Task ReadExactAsync(Stream stream, byte[] buffer, int offset, int count, CancellationToken token)
        {
            int total = 0;
            while (total < count)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(offset + total, count - total), token).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new EndOfStreamException();
                }

                total += read;
            }
        }

        private static bool IsValidHttpStatus(int statusCode) =>
            statusCode is >= 200 and < 500 and not 421 and not 451;

        private static bool IsGatewayPayload(string body) =>
            body.Contains("gateway.discord.gg", StringComparison.Ordinal) || body.Contains("\"url\"", StringComparison.Ordinal);

        public void Dispose() => _proxied.Dispose();
    }
}
