using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Beshkan.Services
{
    public sealed class SocksRelayService : IDisposable
    {
        public enum UpstreamMode
        {
            LocalByeDpi,
            CustomSocks5,
            CustomHttp
        }

        private readonly object _syncRoot = new();
        private readonly CleanDnsService _dnsService;
        private TcpListener? _listener;
        private CancellationTokenSource? _cts;
        private UpstreamMode _upstreamMode = UpstreamMode.LocalByeDpi;
        private string _upstreamHost = "127.0.0.1";
        private int _backendPort;
        private int _secondaryTunnelPort;
        private bool _autoFailoverToSecondary = true;
        private readonly ConcurrentDictionary<string, byte> _tunnelFailoverHosts = new(StringComparer.OrdinalIgnoreCase);
        private string? _upstreamUsername;
        private string? _upstreamPassword;
        private long _totalConnections;
        private bool _isListening;
        private bool _disposed;
        private const int BackendAttemptTimeoutMs = 4500;
        private const int MaxCandidateAttempts = 3;

        public SocksRelayService(CleanDnsService dnsService, int listenPort = 1080)
        {
            _dnsService = dnsService ?? throw new ArgumentNullException(nameof(dnsService));
            if (listenPort is < 1 or > 65535)
            {
                throw new ArgumentOutOfRangeException(nameof(listenPort), "Listen port must be between 1 and 65535.");
            }

            ListenPort = listenPort;
        }

        public int ListenPort { get; }

        public int BackendPort
        {
            get => Volatile.Read(ref _backendPort);
            set
            {
                lock (_syncRoot)
                {
                    _upstreamMode = UpstreamMode.LocalByeDpi;
                    _upstreamHost = "127.0.0.1";
                    _upstreamUsername = null;
                    _upstreamPassword = null;
                    Volatile.Write(ref _backendPort, value);
                }
            }
        }

        public void ConfigureUpstream(UpstreamMode mode, string host, int port, string? username = null, string? password = null)
        {
            lock (_syncRoot)
            {
                _upstreamMode = mode;
                _upstreamHost = string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim();
                Volatile.Write(ref _backendPort, port);
                _upstreamUsername = username;
                _upstreamPassword = password;
            }
        }

        public (UpstreamMode Mode, string Host, int Port, string? User, string? Pass) GetUpstreamSnapshot()
        {
            lock (_syncRoot)
            {
                return (_upstreamMode, _upstreamHost, Volatile.Read(ref _backendPort), _upstreamUsername, _upstreamPassword);
            }
        }

        public int SecondaryTunnelPort
        {
            get => Volatile.Read(ref _secondaryTunnelPort);
            set => Volatile.Write(ref _secondaryTunnelPort, value);
        }

        public bool AutoFailoverToSecondary
        {
            get => Volatile.Read(ref _autoFailoverToSecondary);
            set => Volatile.Write(ref _autoFailoverToSecondary, value);
        }

        public void MarkHostForTunnelFailover(string? host)
        {
            string normalized = (host ?? string.Empty).Trim().TrimEnd('.').ToLowerInvariant();
            if (normalized.Length > 0)
            {
                _tunnelFailoverHosts.TryAdd(normalized, 0);
            }
        }

        public void ClearTunnelFailoverHosts() => _tunnelFailoverHosts.Clear();

        private bool IsFailoverHost(string? host)
        {
            if (string.IsNullOrWhiteSpace(host) || _tunnelFailoverHosts.IsEmpty)
            {
                return false;
            }
            string h = host.Trim().TrimEnd('.').ToLowerInvariant();
            if (_tunnelFailoverHosts.ContainsKey(h))
            {
                return true;
            }
            int dot = h.IndexOf('.');
            while (dot >= 0 && dot + 1 < h.Length)
            {
                string parent = h[(dot + 1)..];
                if (_tunnelFailoverHosts.ContainsKey(parent))
                {
                    return true;
                }
                dot = h.IndexOf('.', dot + 1);
            }
            return false;
        }

        private static readonly (uint Network, uint Mask)[] TelegramIpv4Cidrs =
        [
            (0x959AA000u, 0xFFFFF000u),
            (0x5B6C0400u, 0xFFFFFC00u),
            (0x5B6C0800u, 0xFFFFFC00u),
            (0x5B6C0C00u, 0xFFFFFC00u),
            (0x5B6C1000u, 0xFFFFFC00u),
            (0x5B6C1400u, 0xFFFFFC00u),
            (0x5B6C3800u, 0xFFFFFC00u),
            (0x5FA14000u, 0xFFFFF000u),
            (0xB94C9700u, 0xFFFFFF00u)
        ];

        private static readonly string[] UnlimitedTunnelSuffixes =
        [
            "telegram.org", "t.me", "telegram.me", "telesco.pe",
            "cdn-telegram.org", "telegram-cdn.org", "telegra.ph", "tx.me", "tg.dev", "tdesktop.com",
            "chatgpt.com", "openai.com", "oaistatic.com", "oaiusercontent.com", "sora.com",
            "claude.ai", "anthropic.com", "claudeusercontent.com",
            "gemini.google.com", "aistudio.google.com", "generativelanguage.googleapis.com",
            "makersuite.google.com", "notebooklm.google.com", "ai.google.dev",
            "alkalimakersuite-pa.clients6.google.com", "proactivebackend-pa.googleapis.com",
            "signaler-pa.clients6.google.com", "bard.google.com",
            "copilot-proxy.githubusercontent.com", "api.githubcopilot.com",
            "cursor.sh", "cursor.com", "api2.cursor.sh",
            "huggingface.co", "registry-1.docker.io", "auth.docker.io",
            "open.spotify.com", "accounts.spotify.com", "login5.spotify.com",
            "spclient.wg.spotify.com", "api-partner.spotify.com"
        ];

        public static bool IsTelegramDcIp(IPAddress? ip)
        {
            if (ip == null) return false;
            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                Span<byte> b = stackalloc byte[4];
                if (!ip.TryWriteBytes(b, out _)) return false;
                uint v = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
                foreach (var (net, mask) in TelegramIpv4Cidrs)
                {
                    if ((v & mask) == net) return true;
                }
                return false;
            }
            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            {
                string s = ip.ToString().ToLowerInvariant();
                return s.StartsWith("2001:b28:f23d:", StringComparison.Ordinal)
                    || s.StartsWith("2001:b28:f23f:", StringComparison.Ordinal)
                    || s.StartsWith("2001:67c:4e8:", StringComparison.Ordinal);
            }
            return false;
        }

        public static bool RequiresUnlimitedTunnel(string? host, IPAddress? ip = null)
        {
            if (ip != null && IsTelegramDcIp(ip)) return true;
            if (string.IsNullOrWhiteSpace(host)) return false;
            string h = host.Trim().TrimEnd('.').ToLowerInvariant();
            if (IPAddress.TryParse(h, out var parsedIp) && IsTelegramDcIp(parsedIp))
            {
                return true;
            }
            foreach (string suffix in UnlimitedTunnelSuffixes)
            {
                if (string.Equals(h, suffix, StringComparison.OrdinalIgnoreCase) ||
                    h.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public long TotalConnections => Interlocked.Read(ref _totalConnections);

        public bool IsListening
        {
            get
            {
                lock (_syncRoot)
                {
                    return _isListening;
                }
            }
        }

        public static int ReserveFreeLoopbackPort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        public void Start()
        {
            lock (_syncRoot)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_isListening)
                {
                    return;
                }

                try
                {
                    var listener = new TcpListener(IPAddress.Loopback, ListenPort);
                    listener.Start();
                    _listener = listener;
                }
                catch (SocketException ex)
                {
                    throw new InvalidOperationException($"Local port {ListenPort} is already in use.", ex);
                }

                _cts = new CancellationTokenSource();
                _isListening = true;
                _ = AcceptLoopAsync(_listener, _cts.Token);
            }
        }

        public void Stop()
        {
            lock (_syncRoot)
            {
                if (!_isListening)
                {
                    return;
                }

                _isListening = false;

                try
                {
                    _cts?.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }

                try
                {
                    _listener?.Stop();
                }
                catch (Exception)
                {
                }

                _listener = null;

                _cts?.Dispose();
                _cts = null;
            }
        }

        public void Dispose()
        {
            lock (_syncRoot)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                Stop();
            }
        }

        private async Task AcceptLoopAsync(TcpListener listener, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException)
                {
                    break;
                }
                catch (Exception)
                {
                    break;
                }

                _ = Task.Run(() => HandleClientAsync(client, token));
            }
        }

        private async Task HandleClientAsync(TcpClient client, CancellationToken token)
        {
            TcpClient? upstream = null;
            try
            {
                client.NoDelay = true;
                var clientStream = client.GetStream();

                byte[] greetingHeader = new byte[2];
                await clientStream.ReadExactlyAsync(greetingHeader, token).ConfigureAwait(false);

                if (greetingHeader[0] == 0x05)
                {
                    upstream = await HandleSocks5HandshakeAsync(clientStream, greetingHeader[1], token).ConfigureAwait(false);
                }
                else if (greetingHeader[0] == 0x04)
                {
                    upstream = await HandleSocks4HandshakeAsync(clientStream, greetingHeader[1], token).ConfigureAwait(false);
                }
                else if (IsHttpMethodStart(greetingHeader[0]))
                {
                    upstream = await HandleHttpHandshakeAsync(clientStream, greetingHeader, token).ConfigureAwait(false);
                }

                if (upstream is null)
                {
                    return;
                }

                using var relayCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                var clientToUpstream = PumpAsync(client, upstream, relayCts, relayCts.Token);
                var upstreamToClient = PumpAsync(upstream, client, relayCts, relayCts.Token);
                await Task.WhenAll(clientToUpstream, upstreamToClient).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
            finally
            {
                try
                {
                    upstream?.Dispose();
                }
                catch (Exception)
                {
                }

                try
                {
                    client.Dispose();
                }
                catch (Exception)
                {
                }
            }
        }

        private async Task<TcpClient?> HandleSocks5HandshakeAsync(NetworkStream clientStream, byte nmethods, CancellationToken token)
        {
            if (nmethods == 0)
            {
                return null;
            }

            byte[] methods = new byte[nmethods];
            await clientStream.ReadExactlyAsync(methods, token).ConfigureAwait(false);

            bool supportsNoAuth = false;
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i] == 0x00)
                {
                    supportsNoAuth = true;
                    break;
                }
            }

            if (!supportsNoAuth)
            {
                byte[] noAcceptable = new byte[] { 0x05, 0xFF };
                await clientStream.WriteAsync(noAcceptable, token).ConfigureAwait(false);
                await clientStream.FlushAsync(token).ConfigureAwait(false);
                return null;
            }

            byte[] authChoice = new byte[] { 0x05, 0x00 };
            await clientStream.WriteAsync(authChoice, token).ConfigureAwait(false);
            await clientStream.FlushAsync(token).ConfigureAwait(false);

            byte[] requestHeader = new byte[4];
            await clientStream.ReadExactlyAsync(requestHeader, token).ConfigureAwait(false);
            byte reqVer = requestHeader[0];
            byte cmd = requestHeader[1];
            byte rsv = requestHeader[2];
            byte atyp = requestHeader[3];

            if (reqVer != 5)
            {
                byte[] unsupportedReply = new byte[] { 0x05, 0x08, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                await clientStream.WriteAsync(unsupportedReply, token).ConfigureAwait(false);
                await clientStream.FlushAsync(token).ConfigureAwait(false);
                return null;
            }

            byte[] addrAndPort;
            string? domain = null;
            byte portHi;
            byte portLo;

            var upCfg = GetUpstreamSnapshot();
            int secPort = Volatile.Read(ref _secondaryTunnelPort);
            if (atyp == 0x01)
            {
                addrAndPort = new byte[6];
                await clientStream.ReadExactlyAsync(addrAndPort, token).ConfigureAwait(false);
                portHi = addrAndPort[4];
                portLo = addrAndPort[5];
                var targetIpv4 = new IPAddress(addrAndPort.AsSpan(0, 4));
                bool isTgDc = secPort > 0 && IsTelegramDcIp(targetIpv4);

                if (!isTgDc && upCfg.Mode == UpstreamMode.LocalByeDpi && cmd == 0x01 && !CleanDnsService.IsValidAntiSanctionIPv4(targetIpv4))
                {
                    byte[] blockedReply = new byte[] { 0x05, 0x02, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                    await clientStream.WriteAsync(blockedReply, token).ConfigureAwait(false);
                    await clientStream.FlushAsync(token).ConfigureAwait(false);
                    return null;
                }
            }
            else if (atyp == 0x04)
            {
                addrAndPort = new byte[18];
                await clientStream.ReadExactlyAsync(addrAndPort, token).ConfigureAwait(false);
                portHi = addrAndPort[16];
                portLo = addrAndPort[17];
            }
            else if (atyp == 0x03)
            {
                byte[] lenBuf = new byte[1];
                await clientStream.ReadExactlyAsync(lenBuf, token).ConfigureAwait(false);
                byte domainLen = lenBuf[0];
                if (domainLen == 0)
                {
                    byte[] unsupportedReply = new byte[] { 0x05, 0x08, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                    await clientStream.WriteAsync(unsupportedReply, token).ConfigureAwait(false);
                    await clientStream.FlushAsync(token).ConfigureAwait(false);
                    return null;
                }

                addrAndPort = new byte[domainLen + 2];
                await clientStream.ReadExactlyAsync(addrAndPort, token).ConfigureAwait(false);
                domain = Encoding.ASCII.GetString(addrAndPort, 0, domainLen);
                portHi = addrAndPort[domainLen];
                portLo = addrAndPort[domainLen + 1];
            }
            else
            {
                byte[] unsupportedReply = new byte[] { 0x05, 0x08, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                await clientStream.WriteAsync(unsupportedReply, token).ConfigureAwait(false);
                await clientStream.FlushAsync(token).ConfigureAwait(false);
                return null;
            }

            int backendPort = upCfg.Port;
            if (backendPort <= 0 && secPort <= 0)
            {
                byte[] failReply = new byte[] { 0x05, 0x01, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                await clientStream.WriteAsync(failReply, token).ConfigureAwait(false);
                await clientStream.FlushAsync(token).ConfigureAwait(false);
                return null;
            }

            Interlocked.Increment(ref _totalConnections);

            if (upCfg.Mode == UpstreamMode.LocalByeDpi && cmd == 0x01 && secPort > 0)
            {
                bool forceSecondary = atyp == 0x01 && IsTelegramDcIp(new IPAddress(addrAndPort.AsSpan(0, 4)))
                    || atyp == 0x04 && IsTelegramDcIp(new IPAddress(addrAndPort.AsSpan(0, 16)))
                    || atyp == 0x03 && domain is not null && (RequiresUnlimitedTunnel(domain, null) || IsFailoverHost(domain))
                    || backendPort <= 0;

                if (forceSecondary)
                {
                    try
                    {
                        var secUp = await ConnectToCustomSocks5Async("127.0.0.1", secPort, null, null, BuildCustomTargetRequest(atyp, domain, addrAndPort, portHi, portLo), token).ConfigureAwait(false);
                        if (secUp is not null)
                        {
                            byte[] okReply = new byte[] { 0x05, 0x00, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                            await clientStream.WriteAsync(okReply, token).ConfigureAwait(false);
                            await clientStream.FlushAsync(token).ConfigureAwait(false);
                            return secUp;
                        }
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch
                    {
                    }
                    if (backendPort <= 0)
                    {
                        await WriteSocks5ErrorAsync(clientStream, 0x05, token).ConfigureAwait(false);
                        return null;
                    }
                }
            }

            if (upCfg.Mode != UpstreamMode.LocalByeDpi && cmd == 0x01)
            {
                string targetHost = atyp == 0x03 && domain is not null
                    ? domain
                    : atyp == 0x01
                        ? new IPAddress(addrAndPort.AsSpan(0, 4)).ToString()
                        : new IPAddress(addrAndPort.AsSpan(0, 16)).ToString();
                ushort targetPort = (ushort)((portHi << 8) | portLo);

                try
                {
                    TcpClient? customUp = upCfg.Mode == UpstreamMode.CustomSocks5
                        ? await ConnectToCustomSocks5Async(upCfg.Host, upCfg.Port, upCfg.User, upCfg.Pass, BuildCustomTargetRequest(atyp, domain, addrAndPort, portHi, portLo), token).ConfigureAwait(false)
                        : await ConnectToCustomHttpAsync(upCfg.Host, upCfg.Port, upCfg.User, upCfg.Pass, targetHost, targetPort, token).ConfigureAwait(false);

                    if (customUp is not null)
                    {
                        byte[] okReply = new byte[] { 0x05, 0x00, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                        await clientStream.WriteAsync(okReply, token).ConfigureAwait(false);
                        await clientStream.FlushAsync(token).ConfigureAwait(false);
                        return customUp;
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                }

                await WriteSocks5ErrorAsync(clientStream, 0x05, token).ConfigureAwait(false);
                return null;
            }

            if (cmd == 0x01 && atyp == 0x03 && domain is not null)
            {
                try
                {
                    (TcpClient? upstream, byte[]? socksReply) = await ConnectBackendWithFailoverAsync(
                        domain,
                        (ushort)((portHi << 8) | portLo),
                        cmd,
                        rsv,
                        backendPort,
                        token).ConfigureAwait(false);

                    if (upstream is not null && socksReply is not null)
                    {
                        await clientStream.WriteAsync(socksReply, token).ConfigureAwait(false);
                        await clientStream.FlushAsync(token).ConfigureAwait(false);
                        return upstream;
                    }

                    if (secPort > 0 && Volatile.Read(ref _autoFailoverToSecondary))
                    {
                        var secUp = await ConnectToCustomSocks5Async("127.0.0.1", secPort, null, null, BuildCustomTargetRequest(atyp, domain, addrAndPort, portHi, portLo), token).ConfigureAwait(false);
                        if (secUp is not null)
                        {
                            MarkHostForTunnelFailover(domain);
                            byte[] okReply = new byte[] { 0x05, 0x00, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                            await clientStream.WriteAsync(okReply, token).ConfigureAwait(false);
                            await clientStream.FlushAsync(token).ConfigureAwait(false);
                            return secUp;
                        }
                    }

                    if (clientStream.CanWrite)
                    {
                        byte[] failureReply = socksReply is { Length: >= 4 }
                            ? socksReply
                            : new byte[] { 0x05, 0x05, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                        await clientStream.WriteAsync(failureReply, token).ConfigureAwait(false);
                        await clientStream.FlushAsync(token).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                }
                catch (Exception)
                {
                }

                return null;
            }

            byte[] forwardedRequest;
            if (atyp == 0x01)
            {
                var rawIpv4 = new IPAddress(addrAndPort.AsSpan(0, 4));
                if (cmd == 0x01 && CleanDnsService.IsKnownIspBlockIp(rawIpv4))
                {
                    await WriteSocks5ErrorAsync(clientStream, 0x04, token).ConfigureAwait(false);
                    return null;
                }

                forwardedRequest = new byte[4 + 6];
                forwardedRequest[0] = 0x05;
                forwardedRequest[1] = cmd;
                forwardedRequest[2] = rsv;
                forwardedRequest[3] = 0x01;
                Buffer.BlockCopy(addrAndPort, 0, forwardedRequest, 4, 6);
            }
            else if (atyp == 0x04)
            {
                var rawIpv6 = new IPAddress(addrAndPort.AsSpan(0, 16));
                if (cmd == 0x01 && CleanDnsService.IsKnownIspBlockIp(rawIpv6))
                {
                    await WriteSocks5ErrorAsync(clientStream, 0x04, token).ConfigureAwait(false);
                    return null;
                }

                forwardedRequest = new byte[4 + 18];
                forwardedRequest[0] = 0x05;
                forwardedRequest[1] = cmd;
                forwardedRequest[2] = rsv;
                forwardedRequest[3] = 0x04;
                Buffer.BlockCopy(addrAndPort, 0, forwardedRequest, 4, 18);
            }
            else
            {
                forwardedRequest = new byte[4 + 1 + addrAndPort.Length];
                forwardedRequest[0] = 0x05;
                forwardedRequest[1] = cmd;
                forwardedRequest[2] = rsv;
                forwardedRequest[3] = 0x03;
                forwardedRequest[4] = (byte)(addrAndPort.Length - 2);
                Buffer.BlockCopy(addrAndPort, 0, forwardedRequest, 5, addrAndPort.Length);
            }

            try
            {
                return await ConnectToBackendSocksAsync(backendPort, forwardedRequest, token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                try
                {
                    if (clientStream.CanWrite)
                    {
                        byte[] connRefused = new byte[] { 0x05, 0x05, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                        await clientStream.WriteAsync(connRefused, token).ConfigureAwait(false);
                        await clientStream.FlushAsync(token).ConfigureAwait(false);
                    }
                }
                catch (Exception)
                {
                }

                return null;
            }
        }

        private static bool IsHttpMethodStart(byte firstByte) =>
            firstByte is (byte)'C' or (byte)'G' or (byte)'P' or (byte)'H' or (byte)'D' or (byte)'O';

        private async Task<TcpClient?> HandleSocks4HandshakeAsync(NetworkStream clientStream, byte cmd, CancellationToken token)
        {
            if (cmd != 0x01)
            {
                byte[] rejected = new byte[] { 0x00, 0x5B, 0, 0, 0, 0, 0, 0 };
                await clientStream.WriteAsync(rejected, token).ConfigureAwait(false);
                await clientStream.FlushAsync(token).ConfigureAwait(false);
                return null;
            }

            byte[] portAndIp = new byte[6];
            await clientStream.ReadExactlyAsync(portAndIp, token).ConfigureAwait(false);
            ushort port = (ushort)((portAndIp[0] << 8) | portAndIp[1]);

            string? userId = await ReadNullTerminatedAsciiAsync(clientStream, 256, token).ConfigureAwait(false);
            if (userId is null)
            {
                return null;
            }

            bool isSocks4a = portAndIp[2] == 0 && portAndIp[3] == 0 && portAndIp[4] == 0 && portAndIp[5] != 0;
            string? domain = null;
            if (isSocks4a)
            {
                domain = await ReadNullTerminatedAsciiAsync(clientStream, 255, token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(domain))
                {
                    byte[] rejected = new byte[] { 0x00, 0x5B, 0, 0, 0, 0, 0, 0 };
                    await clientStream.WriteAsync(rejected, token).ConfigureAwait(false);
                    await clientStream.FlushAsync(token).ConfigureAwait(false);
                    return null;
                }
            }
            else if (!CleanDnsService.IsValidAntiSanctionIPv4(new IPAddress(portAndIp.AsSpan(2, 4))))
            {
                byte[] rejected = new byte[] { 0x00, 0x5B, 0, 0, 0, 0, 0, 0 };
                await clientStream.WriteAsync(rejected, token).ConfigureAwait(false);
                await clientStream.FlushAsync(token).ConfigureAwait(false);
                return null;
            }

            int backendPort = Volatile.Read(ref _backendPort);
            if (backendPort <= 0)
            {
                byte[] rejected = new byte[] { 0x00, 0x5B, 0, 0, 0, 0, 0, 0 };
                await clientStream.WriteAsync(rejected, token).ConfigureAwait(false);
                await clientStream.FlushAsync(token).ConfigureAwait(false);
                return null;
            }

            Interlocked.Increment(ref _totalConnections);

            TcpClient? upstream = null;
            try
            {
                bool socksOk;
                if (domain is not null)
                {
                    byte[]? replyBytes;
                    (upstream, replyBytes) = await ConnectBackendWithFailoverAsync(domain, port, 0x01, 0x00, backendPort, token).ConfigureAwait(false);
                    socksOk = upstream is not null && replyBytes is { Length: >= 4 } && replyBytes[0] == 0x05 && replyBytes[1] == 0x00;
                }
                else
                {
                    byte[] forwardedRequest = new byte[]
                    {
                        0x05, 0x01, 0x00, 0x01,
                        portAndIp[2], portAndIp[3], portAndIp[4], portAndIp[5],
                        portAndIp[0], portAndIp[1]
                    };
                    upstream = await ConnectToBackendSocksAsync(backendPort, forwardedRequest, token).ConfigureAwait(false);
                    byte[]? replyBytes = await ReadSocks5ConnectReplyBytesAsync(upstream.GetStream(), token).ConfigureAwait(false);
                    socksOk = replyBytes is { Length: >= 4 } && replyBytes[0] == 0x05 && replyBytes[1] == 0x00;
                }

                if (!socksOk || upstream is null)
                {
                    upstream?.Dispose();
                    byte[] rejected = new byte[] { 0x00, 0x5B, 0, 0, 0, 0, 0, 0 };
                    await clientStream.WriteAsync(rejected, token).ConfigureAwait(false);
                    await clientStream.FlushAsync(token).ConfigureAwait(false);
                    return null;
                }

                byte[] granted = new byte[]
                {
                    0x00, 0x5A,
                    portAndIp[0], portAndIp[1],
                    portAndIp[2], portAndIp[3], portAndIp[4], portAndIp[5]
                };
                await clientStream.WriteAsync(granted, token).ConfigureAwait(false);
                await clientStream.FlushAsync(token).ConfigureAwait(false);
                return upstream;
            }
            catch (Exception)
            {
                upstream?.Dispose();
                try
                {
                    if (clientStream.CanWrite)
                    {
                        byte[] rejected = new byte[] { 0x00, 0x5B, 0, 0, 0, 0, 0, 0 };
                        await clientStream.WriteAsync(rejected, token).ConfigureAwait(false);
                        await clientStream.FlushAsync(token).ConfigureAwait(false);
                    }
                }
                catch (Exception)
                {
                }
                return null;
            }
        }

        private static async Task<string?> ReadNullTerminatedAsciiAsync(NetworkStream stream, int maxLength, CancellationToken token)
        {
            var bytes = new byte[maxLength + 1];
            int count = 0;
            while (count < bytes.Length)
            {
                int read = await stream.ReadAsync(bytes.AsMemory(count, 1), token).ConfigureAwait(false);
                if (read == 0)
                {
                    return null;
                }

                if (bytes[count] == 0x00)
                {
                    return Encoding.ASCII.GetString(bytes, 0, count);
                }

                count++;
            }
            return null;
        }

        private async Task<TcpClient?> HandleHttpHandshakeAsync(NetworkStream clientStream, byte[] initialTwoBytes, CancellationToken token)
        {
            byte[] headerBuffer = new byte[16384];
            headerBuffer[0] = initialTwoBytes[0];
            headerBuffer[1] = initialTwoBytes[1];
            int totalLen = 2;
            int terminatorIdx = -1;

            while (totalLen < headerBuffer.Length)
            {
                int read = await clientStream.ReadAsync(headerBuffer.AsMemory(totalLen, headerBuffer.Length - totalLen), token).ConfigureAwait(false);
                if (read == 0)
                {
                    return null;
                }

                totalLen += read;
                terminatorIdx = headerBuffer.AsSpan(0, totalLen).IndexOf("\r\n\r\n"u8);
                if (terminatorIdx >= 0)
                {
                    break;
                }
            }

            if (terminatorIdx < 0)
            {
                await WriteHttpErrorAsync(clientStream, "431 Request Header Fields Too Large", token).ConfigureAwait(false);
                return null;
            }

            int headerEnd = terminatorIdx + 4;
            string headerText = Encoding.ASCII.GetString(headerBuffer, 0, terminatorIdx);
            int lineEnd = headerText.IndexOf("\r\n", StringComparison.Ordinal);
            string requestLine = lineEnd >= 0 ? headerText[..lineEnd] : headerText;
            string[] parts = requestLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3)
            {
                await WriteHttpErrorAsync(clientStream, "400 Bad Request", token).ConfigureAwait(false);
                return null;
            }

            string method = parts[0].ToUpperInvariant();
            bool isConnect = method == "CONNECT";

            string host;
            ushort port;
            string originRequestLine = requestLine;

            if (isConnect)
            {
                if (!TryParseHostPort(parts[1], out host, out port))
                {
                    await WriteHttpErrorAsync(clientStream, "400 Bad Request", token).ConfigureAwait(false);
                    return null;
                }
            }
            else if (IsSupportedHttpForwardMethod(method))
            {
                if (!TryParsePlainHttpTarget(parts[1], headerText, out host, out port, out string relativePath))
                {
                    await WriteHttpErrorAsync(clientStream, "400 Bad Request", token).ConfigureAwait(false);
                    return null;
                }

                originRequestLine = $"{method} {relativePath} {parts[2]}";
            }
            else
            {
                await WriteHttpErrorAsync(clientStream, "405 Method Not Allowed", token).ConfigureAwait(false);
                return null;
            }

            var upCfg = GetUpstreamSnapshot();
            int backendPort = upCfg.Port;
            int secPort = Volatile.Read(ref _secondaryTunnelPort);
            if (backendPort <= 0 && secPort <= 0)
            {
                await WriteHttpErrorAsync(clientStream, "502 Bad Gateway", token).ConfigureAwait(false);
                return null;
            }

            Interlocked.Increment(ref _totalConnections);

            TcpClient? upstream = null;
            try
            {
                if (upCfg.Mode == UpstreamMode.CustomSocks5)
                {
                    byte[] domReq = BuildSocks5DomainRequest(0x01, 0x00, host, (byte)(port >> 8), (byte)(port & 0xFF));
                    upstream = await ConnectToCustomSocks5Async(upCfg.Host, upCfg.Port, upCfg.User, upCfg.Pass, domReq, token).ConfigureAwait(false);
                }
                else if (upCfg.Mode == UpstreamMode.CustomHttp)
                {
                    upstream = await ConnectToCustomHttpAsync(upCfg.Host, upCfg.Port, upCfg.User, upCfg.Pass, host, port, token).ConfigureAwait(false);
                }
                else if (secPort > 0 && (backendPort <= 0 || RequiresUnlimitedTunnel(host, null) || IsFailoverHost(host)))
                {
                    byte[] domReq = BuildSocks5DomainRequest(0x01, 0x00, host, (byte)(port >> 8), (byte)(port & 0xFF));
                    upstream = await ConnectToCustomSocks5Async("127.0.0.1", secPort, null, null, domReq, token).ConfigureAwait(false);
                }
                else
                {
                    (upstream, _) = await ConnectBackendWithFailoverAsync(host, port, 0x01, 0x00, backendPort, token).ConfigureAwait(false);
                    if (upstream is null && secPort > 0 && Volatile.Read(ref _autoFailoverToSecondary))
                    {
                        byte[] domReq = BuildSocks5DomainRequest(0x01, 0x00, host, (byte)(port >> 8), (byte)(port & 0xFF));
                        upstream = await ConnectToCustomSocks5Async("127.0.0.1", secPort, null, null, domReq, token).ConfigureAwait(false);
                        if (upstream is not null)
                        {
                            MarkHostForTunnelFailover(host);
                        }
                    }
                }
                if (upstream is null)
                {
                    await WriteHttpErrorAsync(clientStream, "502 Bad Gateway", token).ConfigureAwait(false);
                    return null;
                }

                var upstreamStream = upstream.GetStream();

                if (isConnect)
                {
                    byte[] established = Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n");
                    await clientStream.WriteAsync(established, token).ConfigureAwait(false);
                    await clientStream.FlushAsync(token).ConfigureAwait(false);
                }
                else
                {
                    byte[] rewrittenHeaders = BuildOriginHttpRequestHeaders(originRequestLine, lineEnd >= 0 ? headerText[(lineEnd + 2)..] : string.Empty);
                    await upstreamStream.WriteAsync(rewrittenHeaders, token).ConfigureAwait(false);
                }

                if (totalLen > headerEnd)
                {
                    await upstreamStream.WriteAsync(headerBuffer.AsMemory(headerEnd, totalLen - headerEnd), token).ConfigureAwait(false);
                }

                if (!isConnect || totalLen > headerEnd)
                {
                    await upstreamStream.FlushAsync(token).ConfigureAwait(false);
                }

                return upstream;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                upstream?.Dispose();
                return null;
            }
            catch (Exception)
            {
                upstream?.Dispose();
                try
                {
                    if (clientStream.CanWrite)
                    {
                        await WriteHttpErrorAsync(clientStream, "502 Bad Gateway", token).ConfigureAwait(false);
                    }
                }
                catch (Exception)
                {
                }

                return null;
            }
        }

        private static bool IsSupportedHttpForwardMethod(string method) =>
            method is "GET" or "HEAD" or "POST" or "PUT" or "DELETE" or "OPTIONS" or "PATCH";

        private static bool TryParsePlainHttpTarget(
            string target,
            string fullHeaders,
            out string host,
            out ushort port,
            out string relativePath)
        {
            host = string.Empty;
            port = 80;
            relativePath = "/";

            if (Uri.TryCreate(target, UriKind.Absolute, out Uri? absUri)
                && absUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(absUri.Host))
            {
                host = absUri.Host;
                port = (ushort)(absUri.Port > 0 && absUri.Port <= 65535 ? absUri.Port : 80);
                relativePath = string.IsNullOrEmpty(absUri.PathAndQuery) ? "/" : absUri.PathAndQuery;
                return true;
            }

            if (target.StartsWith('/'))
            {
                relativePath = target;
                foreach (string line in fullHeaders.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
                {
                    if (line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                    {
                        string hostHeader = line[5..].Trim();
                        if (TryParseHostPort(hostHeader, out host, out port, 80))
                        {
                            return true;
                        }

                        if (!string.IsNullOrWhiteSpace(hostHeader) && !hostHeader.Contains(':', StringComparison.Ordinal))
                        {
                            host = hostHeader;
                            port = 80;
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static byte[] BuildOriginHttpRequestHeaders(string requestLine, string rawRemainder)
        {
            var sb = new StringBuilder(rawRemainder.Length + requestLine.Length + 32);
            sb.Append(requestLine).Append("\r\n");

            string[] lines = rawRemainder.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.StartsWith("Proxy-Connection:", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("Proxy-Authorization:", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("Connection:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                sb.Append(line).Append("\r\n");
            }

            sb.Append("Connection: close\r\n\r\n");
            return Encoding.ASCII.GetBytes(sb.ToString());
        }

        private async Task<(TcpClient? Upstream, byte[]? Socks5Reply)> ConnectBackendWithFailoverAsync(
            string host,
            ushort port,
            byte cmd,
            byte rsv,
            int backendPort,
            CancellationToken token)
        {
            byte portHi = (byte)(port >> 8);
            byte portLo = (byte)(port & 0xFF);
            bool isDirectIpv4 = IPAddress.TryParse(host, out var directIp) && directIp.AddressFamily == AddressFamily.InterNetwork;

            IPAddress[] candidates = await _dnsService.ResolveIPv4CandidatesAsync(host, backendPort, token).ConfigureAwait(false);
            if (cmd == 0x01)
            {
                for (int i = 0; i < candidates.Length && i < MaxCandidateAttempts; i++)
                {
                    IPAddress ip = candidates[i];
                    if (ip.AddressFamily != AddressFamily.InterNetwork || !_dnsService.IsKnownAntiSanctionProxyIp(ip))
                    {
                        continue;
                    }

                    using var directCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    directCts.CancelAfter(BackendAttemptTimeoutMs);
                    var directClient = new TcpClient { NoDelay = true };
                    try
                    {
                        await directClient.ConnectAsync(ip, port, directCts.Token).ConfigureAwait(false);
                        byte[] granted = new byte[] { 0x05, 0x00, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                        return (directClient, granted);
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        directClient.Dispose();
                        throw;
                    }
                    catch
                    {
                        directClient.Dispose();
                        _dnsService.ReportIpFailure(host, ip);
                    }
                }
            }

            var attempts = new List<(IPAddress? Ip, byte[] Request)>(MaxCandidateAttempts + 1);

            int count = Math.Min(candidates.Length, MaxCandidateAttempts);
            for (int i = 0; i < count; i++)
            {
                IPAddress ip = candidates[i];
                if (ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    attempts.Add((ip, BuildSocks5IpRequest(cmd, rsv, ip, portHi, portLo)));
                }
            }

            if (!isDirectIpv4)
            {
                attempts.Add((null, BuildSocks5DomainRequest(cmd, rsv, host, portHi, portLo)));
            }

            byte[]? lastReply = null;
            for (int i = 0; i < attempts.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var (candidateIp, requestBytes) = attempts[i];
                TcpClient? upstream = null;
                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                attemptCts.CancelAfter(BackendAttemptTimeoutMs);

                try
                {
                    upstream = await ConnectToBackendSocksAsync(backendPort, requestBytes, attemptCts.Token).ConfigureAwait(false);
                    byte[]? replyBytes = await ReadSocks5ConnectReplyBytesAsync(upstream.GetStream(), attemptCts.Token).ConfigureAwait(false);
                    if (replyBytes is { Length: >= 4 } && replyBytes[0] == 0x05 && replyBytes[1] == 0x00)
                    {
                        return (upstream, replyBytes);
                    }

                    lastReply = replyBytes;
                    upstream.Dispose();
                    if (candidateIp is not null)
                    {
                        _dnsService.ReportIpFailure(host, candidateIp);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    upstream?.Dispose();
                    throw;
                }
                catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or InvalidOperationException)
                {
                    upstream?.Dispose();
                    if (candidateIp is not null)
                    {
                        _dnsService.ReportIpFailure(host, candidateIp);
                    }
                }
            }

            return (null, lastReply);
        }

        private static byte[] BuildSocks5IpRequest(byte cmd, byte rsv, IPAddress ip, byte portHi, byte portLo)
        {
            Span<byte> ipBytes = stackalloc byte[4];
            ip.TryWriteBytes(ipBytes, out _);
            return new byte[]
            {
                0x05,
                cmd,
                rsv,
                0x01,
                ipBytes[0],
                ipBytes[1],
                ipBytes[2],
                ipBytes[3],
                portHi,
                portLo
            };
        }

        private static byte[] BuildSocks5DomainRequest(byte cmd, byte rsv, string host, byte portHi, byte portLo)
        {
            byte[] hostBytes = Encoding.ASCII.GetBytes(host);
            int hostLen = Math.Min(hostBytes.Length, 255);
            byte[] request = new byte[4 + 1 + hostLen + 2];
            request[0] = 0x05;
            request[1] = cmd;
            request[2] = rsv;
            request[3] = 0x03;
            request[4] = (byte)hostLen;
            Buffer.BlockCopy(hostBytes, 0, request, 5, hostLen);
            request[5 + hostLen] = portHi;
            request[6 + hostLen] = portLo;
            return request;
        }

        private static byte[] BuildCustomTargetRequest(byte atyp, string? domain, byte[] addrAndPort, byte portHi, byte portLo)
        {
            if (atyp == 0x03 && domain is not null)
            {
                return BuildSocks5DomainRequest(0x01, 0x00, domain, portHi, portLo);
            }
            byte[] req = new byte[4 + addrAndPort.Length];
            req[0] = 0x05;
            req[1] = 0x01;
            req[2] = 0x00;
            req[3] = atyp;
            Buffer.BlockCopy(addrAndPort, 0, req, 4, addrAndPort.Length);
            return req;
        }

        private static async Task<TcpClient?> ConnectToCustomSocks5Async(
            string proxyHost,
            int proxyPort,
            string? username,
            string? password,
            byte[] targetRequest,
            CancellationToken token)
        {
            var upstream = new TcpClient { NoDelay = true };
            try
            {
                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                attemptCts.CancelAfter(BackendAttemptTimeoutMs);
                var ct = attemptCts.Token;

                await upstream.ConnectAsync(proxyHost, proxyPort, ct).ConfigureAwait(false);
                var stream = upstream.GetStream();

                bool hasCreds = !string.IsNullOrEmpty(username);
                byte[] greeting = hasCreds ? new byte[] { 0x05, 0x02, 0x00, 0x02 } : new byte[] { 0x05, 0x01, 0x00 };
                await stream.WriteAsync(greeting, ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);

                byte[] choice = new byte[2];
                await stream.ReadExactlyAsync(choice, ct).ConfigureAwait(false);
                if (choice[0] != 0x05)
                {
                    upstream.Dispose();
                    return null;
                }

                if (choice[1] == 0x02 && hasCreds)
                {
                    byte[] uBytes = Encoding.UTF8.GetBytes(username!);
                    byte[] pBytes = Encoding.UTF8.GetBytes(password ?? string.Empty);
                    if (uBytes.Length > 255 || pBytes.Length > 255)
                    {
                        upstream.Dispose();
                        return null;
                    }
                    byte[] auth = new byte[3 + uBytes.Length + pBytes.Length];
                    auth[0] = 0x01;
                    auth[1] = (byte)uBytes.Length;
                    Buffer.BlockCopy(uBytes, 0, auth, 2, uBytes.Length);
                    auth[2 + uBytes.Length] = (byte)pBytes.Length;
                    Buffer.BlockCopy(pBytes, 0, auth, 3 + uBytes.Length, pBytes.Length);
                    await stream.WriteAsync(auth, ct).ConfigureAwait(false);
                    await stream.FlushAsync(ct).ConfigureAwait(false);

                    byte[] authResp = new byte[2];
                    await stream.ReadExactlyAsync(authResp, ct).ConfigureAwait(false);
                    if (authResp[0] != 0x01 || authResp[1] != 0x00)
                    {
                        upstream.Dispose();
                        return null;
                    }
                }
                else if (choice[1] != 0x00)
                {
                    upstream.Dispose();
                    return null;
                }

                await stream.WriteAsync(targetRequest, ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);

                byte[]? reply = await ReadSocks5ConnectReplyBytesAsync(stream, ct).ConfigureAwait(false);
                if (reply is { Length: >= 4 } && reply[0] == 0x05 && reply[1] == 0x00)
                {
                    return upstream;
                }

                upstream.Dispose();
                return null;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                upstream.Dispose();
                throw;
            }
            catch
            {
                upstream.Dispose();
                return null;
            }
        }

        private static async Task<TcpClient?> ConnectToCustomHttpAsync(
            string proxyHost,
            int proxyPort,
            string? username,
            string? password,
            string targetHost,
            ushort targetPort,
            CancellationToken token)
        {
            var upstream = new TcpClient { NoDelay = true };
            try
            {
                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                attemptCts.CancelAfter(BackendAttemptTimeoutMs);
                var ct = attemptCts.Token;

                await upstream.ConnectAsync(proxyHost, proxyPort, ct).ConfigureAwait(false);
                var stream = upstream.GetStream();

                string authority = targetHost.Contains(':') && !targetHost.StartsWith('[')
                    ? $"[{targetHost}]:{targetPort}"
                    : $"{targetHost}:{targetPort}";
                var sb = new StringBuilder();
                sb.Append($"CONNECT {authority} HTTP/1.1\r\n");
                sb.Append($"Host: {authority}\r\n");
                if (!string.IsNullOrEmpty(username))
                {
                    string raw = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password ?? string.Empty}"));
                    sb.Append($"Proxy-Authorization: Basic {raw}\r\n");
                }
                sb.Append("\r\n");

                byte[] reqBytes = Encoding.ASCII.GetBytes(sb.ToString());
                await stream.WriteAsync(reqBytes, ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);

                byte[] buf = new byte[4096];
                int total = 0;
                while (total < buf.Length)
                {
                    int n = await stream.ReadAsync(buf.AsMemory(total, 1), ct).ConfigureAwait(false);
                    if (n == 0)
                    {
                        upstream.Dispose();
                        return null;
                    }
                    total++;
                    if (total >= 4 && buf[total - 4] == '\r' && buf[total - 3] == '\n' && buf[total - 2] == '\r' && buf[total - 1] == '\n')
                    {
                        break;
                    }
                }

                string statusLine = Encoding.ASCII.GetString(buf, 0, total).Split("\r\n", 2)[0];
                string[] parts = statusLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && int.TryParse(parts[1], out int code) && code is >= 200 and <= 299)
                {
                    return upstream;
                }

                upstream.Dispose();
                return null;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                upstream.Dispose();
                throw;
            }
            catch
            {
                upstream.Dispose();
                return null;
            }
        }

        private static async Task<TcpClient> ConnectToBackendSocksAsync(int backendPort, byte[] forwardedRequest, CancellationToken token)
        {
            var upstream = new TcpClient
            {
                NoDelay = true
            };
            try
            {
                await upstream.ConnectAsync(IPAddress.Loopback, backendPort, token).ConfigureAwait(false);
                var upstreamStream = upstream.GetStream();

                byte[] upstreamGreeting = new byte[] { 0x05, 0x01, 0x00 };
                await upstreamStream.WriteAsync(upstreamGreeting, token).ConfigureAwait(false);
                await upstreamStream.FlushAsync(token).ConfigureAwait(false);

                byte[] upstreamChoice = new byte[2];
                await upstreamStream.ReadExactlyAsync(upstreamChoice, token).ConfigureAwait(false);
                if (upstreamChoice[0] != 0x05 || upstreamChoice[1] != 0x00)
                {
                    throw new InvalidOperationException("Upstream SOCKS5 handshake rejected.");
                }

                await upstreamStream.WriteAsync(forwardedRequest, token).ConfigureAwait(false);
                await upstreamStream.FlushAsync(token).ConfigureAwait(false);
                return upstream;
            }
            catch
            {
                upstream.Dispose();
                throw;
            }
        }

        private static async Task<byte[]?> ReadSocks5ConnectReplyBytesAsync(NetworkStream upstreamStream, CancellationToken token)
        {
            byte[] replyHeader = new byte[4];
            await upstreamStream.ReadExactlyAsync(replyHeader, token).ConfigureAwait(false);
            byte atyp = replyHeader[3];

            if (atyp == 0x01)
            {
                byte[] full = new byte[4 + 6];
                Buffer.BlockCopy(replyHeader, 0, full, 0, 4);
                await upstreamStream.ReadExactlyAsync(full.AsMemory(4, 6), token).ConfigureAwait(false);
                return full;
            }

            if (atyp == 0x04)
            {
                byte[] full = new byte[4 + 18];
                Buffer.BlockCopy(replyHeader, 0, full, 0, 4);
                await upstreamStream.ReadExactlyAsync(full.AsMemory(4, 18), token).ConfigureAwait(false);
                return full;
            }

            if (atyp == 0x03)
            {
                byte[] lenBuf = new byte[1];
                await upstreamStream.ReadExactlyAsync(lenBuf, token).ConfigureAwait(false);
                int restLen = lenBuf[0] + 2;
                byte[] full = new byte[4 + 1 + restLen];
                Buffer.BlockCopy(replyHeader, 0, full, 0, 4);
                full[4] = lenBuf[0];
                await upstreamStream.ReadExactlyAsync(full.AsMemory(5, restLen), token).ConfigureAwait(false);
                return full;
            }

            return null;
        }

        private static bool TryParseHostPort(string authority, out string host, out ushort port, ushort defaultPort = 443)
        {
            host = string.Empty;
            port = 0;

            if (string.IsNullOrWhiteSpace(authority))
            {
                return false;
            }

            if (authority.StartsWith('['))
            {
                int closeIdx = authority.IndexOf(']');
                if (closeIdx <= 1)
                {
                    return false;
                }

                host = authority[1..closeIdx];
                if (closeIdx + 1 >= authority.Length)
                {
                    port = defaultPort;
                    return true;
                }

                if (authority[closeIdx + 1] != ':')
                {
                    return false;
                }

                return ushort.TryParse(authority[(closeIdx + 2)..], out port) && port > 0;
            }

            int colonIdx = authority.LastIndexOf(':');
            if (colonIdx <= 0 || colonIdx == authority.Length - 1)
            {
                return false;
            }

            host = authority[..colonIdx].Trim();
            if (string.IsNullOrEmpty(host))
            {
                return false;
            }

            return ushort.TryParse(authority[(colonIdx + 1)..], out port) && port > 0;
        }

        private static async Task WriteSocks5ErrorAsync(NetworkStream clientStream, byte replyCode, CancellationToken token)
        {
            try
            {
                if (clientStream.CanWrite)
                {
                    byte[] reply = new byte[] { 0x05, replyCode, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
                    await clientStream.WriteAsync(reply, token).ConfigureAwait(false);
                    await clientStream.FlushAsync(token).ConfigureAwait(false);
                }
            }
            catch (Exception)
            {
            }
        }

        private static async Task WriteHttpErrorAsync(NetworkStream clientStream, string statusLine, CancellationToken token)
        {
            byte[] bytes = Encoding.ASCII.GetBytes($"HTTP/1.1 {statusLine}\r\nConnection: close\r\n\r\n");
            await clientStream.WriteAsync(bytes, token).ConfigureAwait(false);
            await clientStream.FlushAsync(token).ConfigureAwait(false);
        }

        private static async Task PumpAsync(TcpClient src, TcpClient dst, CancellationTokenSource relayCts, CancellationToken token)
        {
            bool normalEof = false;
            try
            {
                await src.GetStream().CopyToAsync(dst.GetStream(), token).ConfigureAwait(false);
                normalEof = true;
            }
            catch (Exception)
            {
            }
            finally
            {
                try
                {
                    if (dst.Connected)
                    {
                        dst.Client.Shutdown(SocketShutdown.Send);
                    }
                }
                catch (Exception)
                {
                }

                if (!normalEof)
                {
                    try
                    {
                        relayCts.Cancel();
                    }
                    catch (Exception)
                    {
                    }
                }
            }
        }
    }
}
