namespace Beshkan.Services;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Beshkan.Models;

public sealed class KernelShieldService : IDisposable
{
    private const string TcpCaptureFilter =
        "outbound and !impostor and !loopback and (ip or ipv6) and tcp and tcp.PayloadLength > 16 and (tcp.DstPort == 443 or tcp.DstPort == 80 or tcp.DstPort == 2053 or tcp.DstPort == 2083 or tcp.DstPort == 2087 or tcp.DstPort == 2096 or tcp.DstPort == 8443 or tcp.DstPort == 5222 or tcp.DstPort == 5228 or tcp.DstPort == 8080)";

    private const string QuicCaptureFilter =
        "outbound and !impostor and !loopback and (ip or ipv6) and udp and udp.DstPort == 443";

    private const string DnsCaptureFilter =
        "outbound and !impostor and !loopback and (ip or ipv6) and udp and udp.DstPort == 53";

    private const int WinDivertLayerNetwork = 0;
    private const int WinDivertShutdownBoth = 3;
    private const int PacketBufferSize = 65536;
    private const int AddressBufferSize = 80;
    private const int MaxInflightDnsQueries = 48;
    private const long TelegramFlowCooldownMs = 30000;

    private static readonly (uint Network, uint Mask)[] TelegramCidrs =
    {
        (0x959AA000u, 0xFFFFF000u),
        (0x5B6C0400u, 0xFFFFFC00u),
        (0x5B6C0800u, 0xFFFFFC00u),
        (0x5B6C3800u, 0xFFFFFC00u),
        (0x5FA14000u, 0xFFFFF000u)
    };

    private static readonly uint[] PreseededQuicEdgeIps =
    {
        0x8EFB9904u, 0x8EFB9804u, 0x8EFB9704u, 0xACD9AB4Eu,
        0xA29F87E8u, 0xA29F88E8u, 0xA29F89E8u, 0xA29F8AE8u,
        0x3990F520u, 0x3990F822u, 0x3990F8C0u, 0x9DF009AEu,
        0xB93CDAB5u, 0x3990F920u
    };

    [UnmanagedFunctionPointer(CallingConvention.Winapi, SetLastError = true)]
    private delegate IntPtr WinDivertOpenDelegate(
        [MarshalAs(UnmanagedType.LPStr)] string filter,
        int layer,
        short priority,
        ulong flags);

    [UnmanagedFunctionPointer(CallingConvention.Winapi, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool WinDivertRecvDelegate(
        IntPtr handle,
        IntPtr pPacket,
        uint packetLen,
        out uint pRecvLen,
        IntPtr pAddr);

    [UnmanagedFunctionPointer(CallingConvention.Winapi, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool WinDivertSendDelegate(
        IntPtr handle,
        IntPtr pPacket,
        uint packetLen,
        out uint pSendLen,
        IntPtr pAddr);

    [UnmanagedFunctionPointer(CallingConvention.Winapi, SetLastError = true)]
    private delegate uint WinDivertHelperCalcChecksumsDelegate(
        IntPtr pPacket,
        uint packetLen,
        IntPtr pAddr,
        ulong flags);

    [UnmanagedFunctionPointer(CallingConvention.Winapi, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool WinDivertShutdownDelegate(IntPtr handle, int how);

    [UnmanagedFunctionPointer(CallingConvention.Winapi, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool WinDivertCloseDelegate(IntPtr handle);

    private readonly object _syncRoot = new();
    private readonly object _dnsSendLock = new();
    private readonly ConcurrentDictionary<string, byte[]> _fakeClientHelloCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<uint, byte> _activeTargetIps = new();
    private readonly ConcurrentDictionary<TelegramFlowKey, long> _telegramFlowTimestamps = new();

    private IntPtr _moduleHandle;
    private WinDivertOpenDelegate? _winDivertOpen;
    private WinDivertRecvDelegate? _winDivertRecv;
    private WinDivertSendDelegate? _winDivertSend;
    private WinDivertHelperCalcChecksumsDelegate? _winDivertCalcChecksums;
    private WinDivertShutdownDelegate? _winDivertShutdown;
    private WinDivertCloseDelegate? _winDivertClose;

    private IntPtr _tcpHandle = new(-1);
    private IntPtr _quicHandle = new(-1);
    private IntPtr _dnsHandle = new(-1);
    private CancellationTokenSource? _cts;
    private Thread? _tcpThread;
    private Thread? _quicThread;
    private Thread? _dnsThread;

    private HashSet<string> _activeDomains = new(StringComparer.OrdinalIgnoreCase);
    private CleanDnsService? _dnsService;
    private Func<int>? _backendPortProvider;
    private KernelDesyncProfile _profile = new(KernelDesyncMode.MultiSplit);
    private bool _enableTelegramIpDesync;
    private bool _hasEdgeQuicTargets;
    private int _inflightDnsCount;

    private long _desyncedTcpFlows;
    private long _droppedQuicPackets;
    private long _answeredDnsQueries;
    private int _lastErrorCode;
    private bool _isTcpDesyncActive;
    private bool _isQuicDropActive;
    private bool _isSplitDnsActive;
    private bool _disposed;

    public bool IsTcpDesyncActive => Volatile.Read(ref _isTcpDesyncActive);
    public bool IsQuicDropActive => Volatile.Read(ref _isQuicDropActive);
    public bool IsSplitDnsActive => Volatile.Read(ref _isSplitDnsActive);
    public long DesyncedTcpFlows => Interlocked.Read(ref _desyncedTcpFlows);
    public long DroppedQuicPackets => Interlocked.Read(ref _droppedQuicPackets);
    public long AnsweredDnsQueries => Interlocked.Read(ref _answeredDnsQueries);
    public int LastErrorCode => Volatile.Read(ref _lastErrorCode);

    public bool Start(
        string coreDir,
        IReadOnlyList<string> activeDomains,
        CleanDnsService dnsService,
        Func<int> backendPortProvider,
        KernelDesyncProfile profile,
        bool enableTelegramIpDesync)
    {
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            StopCore();
            Volatile.Write(ref _lastErrorCode, 0);

            if (!EnsureNativeLoaded(coreDir))
            {
                return false;
            }

            _activeDomains = BuildNormalizedDomainSet(activeDomains);
            _dnsService = dnsService;
            _backendPortProvider = backendPortProvider;
            Volatile.Write(ref _profile, profile ?? new KernelDesyncProfile(KernelDesyncMode.MultiSplit));
            _enableTelegramIpDesync = enableTelegramIpDesync;
            _activeTargetIps.Clear();
            _telegramFlowTimestamps.Clear();
            _hasEdgeQuicTargets = DetectEdgeQuicTargets(_activeDomains);
            Interlocked.Exchange(ref _desyncedTcpFlows, 0);
            Interlocked.Exchange(ref _droppedQuicPackets, 0);
            Interlocked.Exchange(ref _answeredDnsQueries, 0);
            Interlocked.Exchange(ref _inflightDnsCount, 0);

            if (_hasEdgeQuicTargets)
            {
                for (int i = 0; i < PreseededQuicEdgeIps.Length; i++)
                {
                    _activeTargetIps[PreseededQuicEdgeIps[i]] = 1;
                }
            }

            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            IntPtr tcpOpened = OpenHandle(TcpCaptureFilter, 500, 509, out int tcpErr);
            if (!IsValidHandle(tcpOpened))
            {
                Volatile.Write(ref _lastErrorCode, tcpErr);
                _cts.Dispose();
                _cts = null;
                return false;
            }

            _tcpHandle = tcpOpened;
            Volatile.Write(ref _isTcpDesyncActive, true);
            _tcpThread = new Thread(() => TcpDesyncLoop(tcpOpened, token))
            {
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal,
                Name = "Beshkan-TcpDesync"
            };
            _tcpThread.Start();

            IntPtr quicOpened = OpenHandle(QuicCaptureFilter, 528, 539, out _);
            if (IsValidHandle(quicOpened))
            {
                _quicHandle = quicOpened;
                Volatile.Write(ref _isQuicDropActive, true);
                _quicThread = new Thread(() => QuicDropLoop(quicOpened, token))
                {
                    IsBackground = true,
                    Priority = ThreadPriority.AboveNormal,
                    Name = "Beshkan-QuicDrop"
                };
                _quicThread.Start();
            }

            IntPtr dnsOpened = OpenHandle(DnsCaptureFilter, 540, 555, out _);
            if (IsValidHandle(dnsOpened))
            {
                lock (_dnsSendLock)
                {
                    _dnsHandle = dnsOpened;
                }

                Volatile.Write(ref _isSplitDnsActive, true);
                _dnsThread = new Thread(() => SplitDnsLoop(dnsOpened, token))
                {
                    IsBackground = true,
                    Priority = ThreadPriority.AboveNormal,
                    Name = "Beshkan-SplitDns"
                };
                _dnsThread.Start();
            }

            return true;
        }
    }

    public void UpdateProfile(KernelDesyncProfile profile)
    {
        if (profile != null)
        {
            Volatile.Write(ref _profile, profile);
        }
    }

    public void Stop()
    {
        lock (_syncRoot)
        {
            StopCore();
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
            StopCore();
        }
    }

    private void StopCore()
    {
        Volatile.Write(ref _isTcpDesyncActive, false);
        Volatile.Write(ref _isQuicDropActive, false);
        Volatile.Write(ref _isSplitDnsActive, false);

        var cts = _cts;
        _cts = null;
        if (cts != null)
        {
            try { cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        CloseHandle(ref _tcpHandle);
        CloseHandle(ref _quicHandle);
        lock (_dnsSendLock)
        {
            CloseHandle(ref _dnsHandle);
        }

        JoinThread(ref _tcpThread);
        JoinThread(ref _quicThread);
        JoinThread(ref _dnsThread);

        _activeTargetIps.Clear();
        _telegramFlowTimestamps.Clear();
        cts?.Dispose();
    }

    private void CloseHandle(ref IntPtr slot)
    {
        IntPtr handle = slot;
        slot = new IntPtr(-1);
        if (!IsValidHandle(handle))
        {
            return;
        }

        try { _winDivertShutdown?.Invoke(handle, WinDivertShutdownBoth); }
        catch { }

        try { _winDivertClose?.Invoke(handle); }
        catch { }
    }

    private static void JoinThread(ref Thread? slot)
    {
        var thread = slot;
        slot = null;
        if (thread != null && thread != Thread.CurrentThread && thread.IsAlive)
        {
            thread.Join(1500);
        }
    }

    private IntPtr OpenHandle(string filter, short startPriority, short endPriority, out int lastError)
    {
        lastError = 0;
        if (_winDivertOpen == null)
        {
            return new IntPtr(-1);
        }

        for (short priority = startPriority; priority <= endPriority; priority++)
        {
            IntPtr handle = _winDivertOpen(filter, WinDivertLayerNetwork, priority, 0);
            if (IsValidHandle(handle))
            {
                lastError = 0;
                return handle;
            }

            int err = Marshal.GetLastWin32Error();
            if (err != 0)
            {
                lastError = err;
            }
        }

        return new IntPtr(-1);
    }

    private bool EnsureNativeLoaded(string coreDir)
    {
        if (_moduleHandle != IntPtr.Zero && _winDivertOpen != null)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(coreDir))
        {
            return false;
        }

        string dllPath = Path.Combine(coreDir, "WinDivert.dll");
        if (!File.Exists(dllPath))
        {
            return false;
        }

        if (!NativeLibrary.TryLoad(dllPath, out IntPtr handle))
        {
            return false;
        }

        if (!TryBindExport(handle, "WinDivertOpen", out _winDivertOpen)
            || !TryBindExport(handle, "WinDivertRecv", out _winDivertRecv)
            || !TryBindExport(handle, "WinDivertSend", out _winDivertSend)
            || !TryBindExport(handle, "WinDivertHelperCalcChecksums", out _winDivertCalcChecksums)
            || !TryBindExport(handle, "WinDivertShutdown", out _winDivertShutdown)
            || !TryBindExport(handle, "WinDivertClose", out _winDivertClose))
        {
            return false;
        }

        _moduleHandle = handle;
        return true;
    }

    private static bool TryBindExport<TDelegate>(IntPtr moduleHandle, string exportName, out TDelegate? del)
        where TDelegate : Delegate
    {
        del = null;
        if (!NativeLibrary.TryGetExport(moduleHandle, exportName, out IntPtr proc))
        {
            return false;
        }

        del = Marshal.GetDelegateForFunctionPointer<TDelegate>(proc);
        return true;
    }

    private static bool IsValidHandle(IntPtr handle) => handle != IntPtr.Zero && handle != new IntPtr(-1);

    private static HashSet<string> BuildNormalizedDomainSet(IReadOnlyList<string>? domains)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (domains == null)
        {
            return set;
        }

        for (int i = 0; i < domains.Count; i++)
        {
            string? norm = DomainListBuilder.NormalizeDomain(domains[i]);
            if (!string.IsNullOrEmpty(norm))
            {
                set.Add(norm);
            }
        }

        return set;
    }

    private static bool DetectEdgeQuicTargets(HashSet<string> domains) =>
        domains.Contains("youtube.com")
        || domains.Contains("googlevideo.com")
        || domains.Contains("discord.com")
        || domains.Contains("instagram.com")
        || domains.Contains("whatsapp.com")
        || domains.Contains("whatsapp.net")
        || domains.Contains("facebook.com");

    private bool IsDomainActive(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        string current = host.Trim().TrimEnd('.').ToLowerInvariant();
        if (_activeDomains.Contains(current))
        {
            return true;
        }

        int dot = current.IndexOf('.');
        while (dot >= 0 && dot + 1 < current.Length)
        {
            current = current[(dot + 1)..];
            if (_activeDomains.Contains(current))
            {
                return true;
            }

            dot = current.IndexOf('.');
        }

        return false;
    }

    private void SplitDnsLoop(IntPtr handle, CancellationToken token)
    {
        var recv = _winDivertRecv;
        var send = _winDivertSend;
        var calcChecksums = _winDivertCalcChecksums;
        if (recv == null || send == null || calcChecksums == null)
        {
            Volatile.Write(ref _isSplitDnsActive, false);
            return;
        }

        IntPtr packetBuf = IntPtr.Zero;
        IntPtr addrBuf = IntPtr.Zero;
        byte[] packetBytes = new byte[2048];
        byte[] addrBytes = new byte[AddressBufferSize];

        try
        {
            packetBuf = Marshal.AllocHGlobal(PacketBufferSize);
            addrBuf = Marshal.AllocHGlobal(AddressBufferSize);

            while (!token.IsCancellationRequested)
            {
                if (!recv(handle, packetBuf, PacketBufferSize, out uint recvLen, addrBuf))
                {
                    break;
                }

                if (recvLen == 0)
                {
                    continue;
                }

                bool handled = false;
                if (recvLen <= 1800 && recvLen >= 40)
                {
                    Marshal.Copy(packetBuf, packetBytes, 0, (int)recvLen);
                    Marshal.Copy(addrBuf, addrBytes, 0, AddressBufferSize);

                    int ipVersion = (packetBytes[0] >> 4) & 0x0F;
                    int ipHdrLen = ipVersion == 4 ? (packetBytes[0] & 0x0F) * 4 : (ipVersion == 6 ? 40 : 0);
                    int proto = ipVersion == 4 ? packetBytes[9] : (ipVersion == 6 ? packetBytes[6] : 0);
                    int payloadOffset = ipHdrLen + 8;

                    if (ipHdrLen >= 20 && proto == 17 && payloadOffset + 12 <= recvLen)
                    {
                        var dnsPayload = packetBytes.AsSpan(payloadOffset, (int)recvLen - payloadOffset);
                        if (TryParseDnsQuery(dnsPayload, out _, out string qname, out ushort qtype, out ushort qclass, out int questionEnd)
                            && qclass == 1
                            && IsDomainActive(qname))
                        {
                            if (qtype is 28 or 64 or 65)
                            {
                                byte[] emptyReply = BuildDnsEmptyNoErrorReply(dnsPayload, questionEnd);
                                if (InjectDnsReply(packetBytes, (int)recvLen, addrBytes, ipVersion, ipHdrLen, emptyReply))
                                {
                                    Interlocked.Increment(ref _answeredDnsQueries);
                                    handled = true;
                                }
                            }
                            else if (qtype == 1 && _dnsService != null)
                            {
                                if (_dnsService.TryGetCachedIPv4(qname, out var cachedIps, out _))
                                {
                                    RecordResolvedIps(cachedIps);
                                    byte[] reply = BuildDnsARecordReply(dnsPayload, questionEnd, cachedIps, 60);
                                    if (InjectDnsReply(packetBytes, (int)recvLen, addrBytes, ipVersion, ipHdrLen, reply))
                                    {
                                        Interlocked.Increment(ref _answeredDnsQueries);
                                        handled = true;
                                    }
                                }
                                else if (Interlocked.Increment(ref _inflightDnsCount) <= MaxInflightDnsQueries)
                                {
                                    byte[] packetCopy = new byte[recvLen];
                                    Buffer.BlockCopy(packetBytes, 0, packetCopy, 0, (int)recvLen);
                                    byte[] addrCopy = new byte[AddressBufferSize];
                                    Buffer.BlockCopy(addrBytes, 0, addrCopy, 0, AddressBufferSize);
                                    byte[] queryCopy = dnsPayload.ToArray();
                                    string targetHost = qname;
                                    int capturedIpVer = ipVersion;
                                    int capturedIpHdrLen = ipHdrLen;
                                    int capturedQEnd = questionEnd;
                                    var dnsService = _dnsService;

                                    _ = Task.Run(async () =>
                                    {
                                        try
                                        {
                                            int backendPort = _backendPortProvider?.Invoke() ?? 0;
                                            using var resolveCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                                            resolveCts.CancelAfter(TimeSpan.FromMilliseconds(2600));
                                            IPAddress[] ips = await dnsService.ResolveIPv4CandidatesAsync(targetHost, backendPort, resolveCts.Token).ConfigureAwait(false);
                                            if (ips.Length > 0 && !token.IsCancellationRequested)
                                            {
                                                RecordResolvedIps(ips);
                                                byte[] reply = BuildDnsARecordReply(queryCopy, capturedQEnd, ips, 60);
                                                if (InjectDnsReply(packetCopy, packetCopy.Length, addrCopy, capturedIpVer, capturedIpHdrLen, reply))
                                                {
                                                    Interlocked.Increment(ref _answeredDnsQueries);
                                                    return;
                                                }
                                            }
                                        }
                                        catch
                                        {
                                        }
                                        finally
                                        {
                                            Interlocked.Decrement(ref _inflightDnsCount);
                                        }

                                        ReinjectOriginalDnsPacket(packetCopy, addrCopy);
                                    });

                                    handled = true;
                                }
                                else
                                {
                                    Interlocked.Decrement(ref _inflightDnsCount);
                                }
                            }
                        }
                    }
                }

                if (!handled)
                {
                    lock (_dnsSendLock)
                    {
                        if (IsValidHandle(_dnsHandle))
                        {
                            send(_dnsHandle, packetBuf, recvLen, out _, addrBuf);
                        }
                    }
                }
            }
        }
        catch { }
        finally
        {
            Volatile.Write(ref _isSplitDnsActive, false);
            if (packetBuf != IntPtr.Zero) Marshal.FreeHGlobal(packetBuf);
            if (addrBuf != IntPtr.Zero) Marshal.FreeHGlobal(addrBuf);
        }
    }

    private void RecordResolvedIps(IPAddress[] ips)
    {
        for (int i = 0; i < ips.Length; i++)
        {
            if (ips[i].AddressFamily == AddressFamily.InterNetwork)
            {
                _activeTargetIps[CleanDnsService.IPv4ToBigEndianUInt32(ips[i])] = 1;
            }
        }

        if (_activeTargetIps.Count > 4096)
        {
            _activeTargetIps.Clear();
            if (_hasEdgeQuicTargets)
            {
                for (int i = 0; i < PreseededQuicEdgeIps.Length; i++)
                {
                    _activeTargetIps[PreseededQuicEdgeIps[i]] = 1;
                }
            }
        }
    }

    private bool InjectDnsReply(byte[] origPacket, int origLen, byte[] origAddr, int ipVersion, int ipHdrLen, byte[] dnsReplyPayload)
    {
        var send = _winDivertSend;
        var calcChecksums = _winDivertCalcChecksums;
        if (send == null || calcChecksums == null)
        {
            return false;
        }

        int totalLen = ipHdrLen + 8 + dnsReplyPayload.Length;
        if (totalLen > PacketBufferSize || origLen < ipHdrLen + 8)
        {
            return false;
        }

        byte[] replyPacket = new byte[totalLen];
        Buffer.BlockCopy(origPacket, 0, replyPacket, 0, ipHdrLen);
        ushort udpLen = (ushort)(8 + dnsReplyPayload.Length);

        if (ipVersion == 4)
        {
            replyPacket[0] = (byte)((4 << 4) | (ipHdrLen / 4));
            WriteUInt16Be(replyPacket, 2, (ushort)totalLen);
            replyPacket[8] = 64;
            replyPacket[9] = 17;
            replyPacket[10] = 0;
            replyPacket[11] = 0;
            Buffer.BlockCopy(origPacket, 16, replyPacket, 12, 4);
            Buffer.BlockCopy(origPacket, 12, replyPacket, 16, 4);
        }
        else if (ipVersion == 6)
        {
            WriteUInt16Be(replyPacket, 4, udpLen);
            replyPacket[6] = 17;
            replyPacket[7] = 64;
            Buffer.BlockCopy(origPacket, 24, replyPacket, 8, 16);
            Buffer.BlockCopy(origPacket, 8, replyPacket, 24, 16);
        }
        else
        {
            return false;
        }

        replyPacket[ipHdrLen] = origPacket[ipHdrLen + 2];
        replyPacket[ipHdrLen + 1] = origPacket[ipHdrLen + 3];
        replyPacket[ipHdrLen + 2] = origPacket[ipHdrLen];
        replyPacket[ipHdrLen + 3] = origPacket[ipHdrLen + 1];
        WriteUInt16Be(replyPacket, ipHdrLen + 4, udpLen);
        replyPacket[ipHdrLen + 6] = 0;
        replyPacket[ipHdrLen + 7] = 0;
        Buffer.BlockCopy(dnsReplyPayload, 0, replyPacket, ipHdrLen + 8, dnsReplyPayload.Length);

        byte[] replyAddr = new byte[AddressBufferSize];
        Buffer.BlockCopy(origAddr, 0, replyAddr, 0, AddressBufferSize);
        replyAddr[10] = (byte)(replyAddr[10] & 0x10);

        IntPtr pktPtr = Marshal.AllocHGlobal(totalLen);
        IntPtr addrPtr = Marshal.AllocHGlobal(AddressBufferSize);
        try
        {
            Marshal.Copy(replyPacket, 0, pktPtr, totalLen);
            Marshal.Copy(replyAddr, 0, addrPtr, AddressBufferSize);
            calcChecksums(pktPtr, (uint)totalLen, addrPtr, 0);

            lock (_dnsSendLock)
            {
                if (!IsValidHandle(_dnsHandle))
                {
                    return false;
                }

                return send(_dnsHandle, pktPtr, (uint)totalLen, out _, addrPtr);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(pktPtr);
            Marshal.FreeHGlobal(addrPtr);
        }
    }

    private void ReinjectOriginalDnsPacket(byte[] origPacket, byte[] origAddr)
    {
        var send = _winDivertSend;
        if (send == null)
        {
            return;
        }

        IntPtr pktPtr = Marshal.AllocHGlobal(origPacket.Length);
        IntPtr addrPtr = Marshal.AllocHGlobal(AddressBufferSize);
        try
        {
            Marshal.Copy(origPacket, 0, pktPtr, origPacket.Length);
            Marshal.Copy(origAddr, 0, addrPtr, AddressBufferSize);
            lock (_dnsSendLock)
            {
                if (IsValidHandle(_dnsHandle))
                {
                    send(_dnsHandle, pktPtr, (uint)origPacket.Length, out _, addrPtr);
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(pktPtr);
            Marshal.FreeHGlobal(addrPtr);
        }
    }

    private void QuicDropLoop(IntPtr handle, CancellationToken token)
    {
        var recv = _winDivertRecv;
        var send = _winDivertSend;
        if (recv == null || send == null)
        {
            Volatile.Write(ref _isQuicDropActive, false);
            return;
        }

        IntPtr packetBuf = IntPtr.Zero;
        IntPtr addrBuf = IntPtr.Zero;
        byte[] peek = new byte[64];

        try
        {
            packetBuf = Marshal.AllocHGlobal(PacketBufferSize);
            addrBuf = Marshal.AllocHGlobal(AddressBufferSize);

            while (!token.IsCancellationRequested)
            {
                if (!recv(handle, packetBuf, PacketBufferSize, out uint recvLen, addrBuf))
                {
                    break;
                }

                if (recvLen == 0)
                {
                    continue;
                }

                bool drop = false;
                var currentProfile = Volatile.Read(ref _profile);
                if (currentProfile.DropQuic && recvLen >= 48)
                {
                    int peekLen = Math.Min((int)recvLen, peek.Length);
                    Marshal.Copy(packetBuf, peek, 0, peekLen);
                    int ipVersion = (peek[0] >> 4) & 0x0F;

                    if (ipVersion == 4 && peek[9] == 17)
                    {
                        int ihl = (peek[0] & 0x0F) * 4;
                        int payloadOffset = ihl + 8;
                        if (ihl >= 20 && payloadOffset < peekLen)
                        {
                            uint dstIp = ReadUInt32Be(peek, 16);
                            int udpPayloadLen = (int)recvLen - payloadOffset;
                            bool isQuicInitial = (peek[payloadOffset] & 0xC0) == 0xC0 && udpPayloadLen >= 1100;
                            if (_activeTargetIps.ContainsKey(dstIp) || (_hasEdgeQuicTargets && isQuicInitial))
                            {
                                drop = true;
                            }
                        }
                    }
                    else if (ipVersion == 6 && peek[6] == 17 && peekLen >= 49)
                    {
                        int udpPayloadLen = (int)recvLen - 48;
                        bool isQuicInitial = (peek[48] & 0xC0) == 0xC0 && udpPayloadLen >= 1100;
                        if (_hasEdgeQuicTargets && isQuicInitial)
                        {
                            drop = true;
                        }
                    }
                }

                if (drop)
                {
                    Interlocked.Increment(ref _droppedQuicPackets);
                    continue;
                }

                send(handle, packetBuf, recvLen, out _, addrBuf);
            }
        }
        catch { }
        finally
        {
            Volatile.Write(ref _isQuicDropActive, false);
            if (packetBuf != IntPtr.Zero) Marshal.FreeHGlobal(packetBuf);
            if (addrBuf != IntPtr.Zero) Marshal.FreeHGlobal(addrBuf);
        }
    }

    private void TcpDesyncLoop(IntPtr handle, CancellationToken token)
    {
        var recv = _winDivertRecv;
        var send = _winDivertSend;
        var calcChecksums = _winDivertCalcChecksums;
        if (recv == null || send == null || calcChecksums == null)
        {
            Volatile.Write(ref _isTcpDesyncActive, false);
            return;
        }

        IntPtr packetBuf = IntPtr.Zero;
        IntPtr segBuf = IntPtr.Zero;
        IntPtr addrBuf = IntPtr.Zero;
        IntPtr segAddrBuf = IntPtr.Zero;
        byte[] packetBytes = new byte[4096];
        byte[] segBytes = new byte[4096];
        byte[] addrBytes = new byte[AddressBufferSize];

        try
        {
            packetBuf = Marshal.AllocHGlobal(PacketBufferSize);
            segBuf = Marshal.AllocHGlobal(PacketBufferSize);
            addrBuf = Marshal.AllocHGlobal(AddressBufferSize);
            segAddrBuf = Marshal.AllocHGlobal(AddressBufferSize);

            while (!token.IsCancellationRequested)
            {
                if (!recv(handle, packetBuf, PacketBufferSize, out uint recvLen, addrBuf))
                {
                    break;
                }

                if (recvLen == 0)
                {
                    continue;
                }

                bool desynced = false;
                var profile = Volatile.Read(ref _profile);
                if (profile.Mode != KernelDesyncMode.Disabled && recvLen >= 56 && recvLen <= packetBytes.Length)
                {
                    Marshal.Copy(packetBuf, packetBytes, 0, (int)recvLen);
                    int ipVersion = (packetBytes[0] >> 4) & 0x0F;
                    int ipHdrLen = ipVersion == 4 ? (packetBytes[0] & 0x0F) * 4 : (ipVersion == 6 ? 40 : 0);
                    int proto = ipVersion == 4 ? packetBytes[9] : (ipVersion == 6 ? packetBytes[6] : 0);

                    if (ipHdrLen >= 20 && proto == 6 && ipHdrLen + 20 <= recvLen)
                    {
                        byte tcpFlags = packetBytes[ipHdrLen + 13];
                        bool isControl = (tcpFlags & 0x07) != 0;
                        int tcpHdrLen = ((packetBytes[ipHdrLen + 12] >> 4) & 0x0F) * 4;
                        int payloadOffset = ipHdrLen + tcpHdrLen;
                        int payloadLen = (int)recvLen - payloadOffset;

                        if (!isControl && tcpHdrLen >= 20 && payloadLen > 16)
                        {
                            bool skipAntiSanction = false;
                            uint dstIpV4 = 0;
                            if (ipVersion == 4)
                            {
                                dstIpV4 = ReadUInt32Be(packetBytes, 16);
                                if (_dnsService != null && _dnsService.IsKnownAntiSanctionProxyIp(dstIpV4))
                                {
                                    skipAntiSanction = true;
                                }
                            }

                            if (!skipAntiSanction)
                            {
                                var payload = packetBytes.AsSpan(payloadOffset, payloadLen);
                                Marshal.Copy(addrBuf, addrBytes, 0, AddressBufferSize);

                                if (TryExtractTlsSni(payload, out string sni, out int sniOffset, out int sniLength))
                                {
                                    if (IsDomainActive(sni))
                                    {
                                        desynced = SendDesyncedTls(
                                            handle, send, calcChecksums,
                                            packetBytes, ipVersion, ipHdrLen, tcpHdrLen, payloadOffset, payloadLen,
                                            addrBytes, segBuf, segAddrBuf, segBytes,
                                            sniOffset, sniLength, profile);
                                    }
                                    else if (_enableTelegramIpDesync && ipVersion == 4 && ReadUInt16Be(packetBytes, ipHdrLen + 2) == 443 && IsTelegramIp(dstIpV4))
                                    {
                                        ushort srcPort = ReadUInt16Be(packetBytes, ipHdrLen);
                                        if (ShouldDesyncTelegramFlow(dstIpV4, srcPort))
                                        {
                                            desynced = SendDesyncedTls(
                                                handle, send, calcChecksums,
                                                packetBytes, ipVersion, ipHdrLen, tcpHdrLen, payloadOffset, payloadLen,
                                                addrBytes, segBuf, segAddrBuf, segBytes,
                                                sniOffset, sniLength, profile);
                                        }
                                    }
                                }
                                else if (TryExtractHttpHost(payload, out string httpHost, out int hostHeaderOffset, out int hostValueOffset, out _)
                                    && IsDomainActive(httpHost))
                                {
                                    desynced = SendDesyncedHttp(
                                        handle, send, calcChecksums,
                                        packetBytes, ipVersion, ipHdrLen, tcpHdrLen, payloadOffset, payloadLen,
                                        addrBytes, segBuf, segAddrBuf, segBytes,
                                        hostHeaderOffset, hostValueOffset);
                                }
                                else if (_enableTelegramIpDesync && ipVersion == 4 && ReadUInt16Be(packetBytes, ipHdrLen + 2) == 443 && IsTelegramIp(dstIpV4))
                                {
                                    ushort srcPort = ReadUInt16Be(packetBytes, ipHdrLen);
                                    if (ShouldDesyncTelegramFlow(dstIpV4, srcPort))
                                    {
                                        int fallbackCut = Math.Min(3, payloadLen - 1);
                                        desynced = SendTwoRawSegments(
                                            handle, send, calcChecksums,
                                            packetBytes, ipVersion, ipHdrLen, tcpHdrLen, payloadOffset, payloadLen,
                                            addrBytes, segBuf, segAddrBuf, segBytes, fallbackCut);
                                    }
                                }
                            }
                        }
                    }
                }

                if (desynced)
                {
                    Interlocked.Increment(ref _desyncedTcpFlows);
                    continue;
                }

                send(handle, packetBuf, recvLen, out _, addrBuf);
            }
        }
        catch { }
        finally
        {
            Volatile.Write(ref _isTcpDesyncActive, false);
            if (packetBuf != IntPtr.Zero) Marshal.FreeHGlobal(packetBuf);
            if (segBuf != IntPtr.Zero) Marshal.FreeHGlobal(segBuf);
            if (addrBuf != IntPtr.Zero) Marshal.FreeHGlobal(addrBuf);
            if (segAddrBuf != IntPtr.Zero) Marshal.FreeHGlobal(segAddrBuf);
        }
    }

    private bool ShouldDesyncTelegramFlow(uint dstIp, ushort srcPort)
    {
        long now = Environment.TickCount64;
        var key = new TelegramFlowKey(dstIp, srcPort);
        if (_telegramFlowTimestamps.TryGetValue(key, out long last) && now - last < TelegramFlowCooldownMs)
        {
            return false;
        }

        if (_telegramFlowTimestamps.Count > 512)
        {
            _telegramFlowTimestamps.Clear();
        }

        _telegramFlowTimestamps[key] = now;
        return true;
    }

    private static bool IsTelegramIp(uint ipv4Be)
    {
        for (int i = 0; i < TelegramCidrs.Length; i++)
        {
            if ((ipv4Be & TelegramCidrs[i].Mask) == TelegramCidrs[i].Network)
            {
                return true;
            }
        }

        return false;
    }

    private bool SendDesyncedTls(
        IntPtr handle,
        WinDivertSendDelegate send,
        WinDivertHelperCalcChecksumsDelegate calcChecksums,
        byte[] packet,
        int ipVersion,
        int ipHdrLen,
        int tcpHdrLen,
        int payloadOffset,
        int payloadLen,
        byte[] addrBytes,
        IntPtr segBuf,
        IntPtr segAddrBuf,
        byte[] segBytes,
        int sniOffset,
        int sniLength,
        KernelDesyncProfile profile)
    {
        uint baseSeq = ReadUInt32Be(packet, ipHdrLen + 4);
        ushort baseIpId = ipVersion == 4 ? ReadUInt16Be(packet, 4) : (ushort)0;
        ushort idCounter = 1;

        byte[] fakePayload = GetOrBuildFakeClientHello(profile.FakeSni);
        switch (profile.Mode)
        {
            case KernelDesyncMode.FakeDomesticTtlSplit:
            case KernelDesyncMode.FakeDomesticTtlDisorder:
                SendTcpFrame(handle, send, calcChecksums, packet, ipVersion, ipHdrLen, tcpHdrLen,
                    fakePayload, 0, fakePayload.Length, baseSeq, baseIpId, idCounter++,
                    ttlOverride: profile.FakeTtl, corruptTcpChecksum: false, isFinal: false,
                    addrBytes, segBuf, segAddrBuf, segBytes);
                break;

            case KernelDesyncMode.FakeBadSumDisorder:
                SendTcpFrame(handle, send, calcChecksums, packet, ipVersion, ipHdrLen, tcpHdrLen,
                    fakePayload, 0, fakePayload.Length, baseSeq, baseIpId, idCounter++,
                    ttlOverride: 0, corruptTcpChecksum: true, isFinal: false,
                    addrBytes, segBuf, segAddrBuf, segBytes);
                break;

            case KernelDesyncMode.FakeBadSumWrongSeqSplit:
            case KernelDesyncMode.FakeBadSumWrongSeqDisorder:
                SendTcpFrame(handle, send, calcChecksums, packet, ipVersion, ipHdrLen, tcpHdrLen,
                    fakePayload, 0, fakePayload.Length, baseSeq, baseIpId, idCounter++,
                    ttlOverride: 0, corruptTcpChecksum: true, isFinal: false,
                    addrBytes, segBuf, segAddrBuf, segBytes);
                SendTcpFrame(handle, send, calcChecksums, packet, ipVersion, ipHdrLen, tcpHdrLen,
                    fakePayload, 0, fakePayload.Length, unchecked(baseSeq - 65536u), baseIpId, idCounter++,
                    ttlOverride: 0, corruptTcpChecksum: false, isFinal: false,
                    addrBytes, segBuf, segAddrBuf, segBytes);
                break;
        }

        var segments = ComputeSplitSegments(payloadLen, sniOffset, sniLength, profile.Mode);
        bool paced = profile.Mode == KernelDesyncMode.TimedMicroSplit;
        bool anySent = false;
        for (int i = 0; i < segments.Count; i++)
        {
            if (paced && i > 0)
            {
                Thread.Sleep(4);
            }
            var seg = segments[i];
            bool isFinal = seg.Offset + seg.Length == payloadLen;
            bool ok = SendTcpFrame(handle, send, calcChecksums, packet, ipVersion, ipHdrLen, tcpHdrLen,
                packet, payloadOffset + seg.Offset, seg.Length,
                unchecked(baseSeq + (uint)seg.Offset), baseIpId, idCounter++,
                ttlOverride: 0, corruptTcpChecksum: false, isFinal: isFinal,
                addrBytes, segBuf, segAddrBuf, segBytes);
            anySent |= ok;
        }

        return anySent;
    }

    private bool SendDesyncedHttp(
        IntPtr handle,
        WinDivertSendDelegate send,
        WinDivertHelperCalcChecksumsDelegate calcChecksums,
        byte[] packet,
        int ipVersion,
        int ipHdrLen,
        int tcpHdrLen,
        int payloadOffset,
        int payloadLen,
        byte[] addrBytes,
        IntPtr segBuf,
        IntPtr segAddrBuf,
        byte[] segBytes,
        int hostHeaderOffset,
        int hostValueOffset)
    {
        if (hostHeaderOffset + 4 <= payloadLen)
        {
            packet[payloadOffset + hostHeaderOffset] = (byte)'h';
            packet[payloadOffset + hostHeaderOffset + 1] = (byte)'o';
            packet[payloadOffset + hostHeaderOffset + 2] = (byte)'S';
            packet[payloadOffset + hostHeaderOffset + 3] = (byte)'t';
        }

        int cut = Math.Clamp(hostValueOffset + 2, 1, payloadLen - 1);
        return SendTwoRawSegments(handle, send, calcChecksums, packet, ipVersion, ipHdrLen, tcpHdrLen,
            payloadOffset, payloadLen, addrBytes, segBuf, segAddrBuf, segBytes, cut);
    }

    private bool SendTwoRawSegments(
        IntPtr handle,
        WinDivertSendDelegate send,
        WinDivertHelperCalcChecksumsDelegate calcChecksums,
        byte[] packet,
        int ipVersion,
        int ipHdrLen,
        int tcpHdrLen,
        int payloadOffset,
        int payloadLen,
        byte[] addrBytes,
        IntPtr segBuf,
        IntPtr segAddrBuf,
        byte[] segBytes,
        int cut)
    {
        uint baseSeq = ReadUInt32Be(packet, ipHdrLen + 4);
        ushort baseIpId = ipVersion == 4 ? ReadUInt16Be(packet, 4) : (ushort)0;

        bool ok1 = SendTcpFrame(handle, send, calcChecksums, packet, ipVersion, ipHdrLen, tcpHdrLen,
            packet, payloadOffset, cut, baseSeq, baseIpId, 1,
            0, false, false, addrBytes, segBuf, segAddrBuf, segBytes);
        bool ok2 = SendTcpFrame(handle, send, calcChecksums, packet, ipVersion, ipHdrLen, tcpHdrLen,
            packet, payloadOffset + cut, payloadLen - cut, unchecked(baseSeq + (uint)cut), baseIpId, 2,
            0, false, true, addrBytes, segBuf, segAddrBuf, segBytes);
        return ok1 || ok2;
    }

    private static bool SendTcpFrame(
        IntPtr handle,
        WinDivertSendDelegate send,
        WinDivertHelperCalcChecksumsDelegate calcChecksums,
        byte[] origPacket,
        int ipVersion,
        int ipHdrLen,
        int tcpHdrLen,
        byte[] payloadSrc,
        int payloadSrcOffset,
        int payloadLen,
        uint seqNum,
        ushort baseIpId,
        ushort idDelta,
        byte ttlOverride,
        bool corruptTcpChecksum,
        bool isFinal,
        byte[] addrBytes,
        IntPtr segBuf,
        IntPtr segAddrBuf,
        byte[] segBytes)
    {
        int hdrLen = ipHdrLen + tcpHdrLen;
        int totalLen = hdrLen + payloadLen;
        if (totalLen > segBytes.Length || totalLen > PacketBufferSize)
        {
            return false;
        }

        Buffer.BlockCopy(origPacket, 0, segBytes, 0, hdrLen);
        Buffer.BlockCopy(payloadSrc, payloadSrcOffset, segBytes, hdrLen, payloadLen);

        if (ipVersion == 4)
        {
            WriteUInt16Be(segBytes, 2, (ushort)totalLen);
            WriteUInt16Be(segBytes, 4, unchecked((ushort)(baseIpId + idDelta)));
            if (ttlOverride > 0)
            {
                segBytes[8] = ttlOverride;
            }
            segBytes[10] = 0;
            segBytes[11] = 0;
        }
        else
        {
            WriteUInt16Be(segBytes, 4, (ushort)(tcpHdrLen + payloadLen));
            if (ttlOverride > 0)
            {
                segBytes[7] = ttlOverride;
            }
        }

        WriteUInt32Be(segBytes, ipHdrLen + 4, seqNum);
        if (!isFinal)
        {
            segBytes[ipHdrLen + 13] = (byte)(segBytes[ipHdrLen + 13] & ~0x08);
        }

        segBytes[ipHdrLen + 16] = 0;
        segBytes[ipHdrLen + 17] = 0;

        byte origFlags = addrBytes[10];
        addrBytes[10] = (byte)(origFlags & 0x1F);
        Marshal.Copy(addrBytes, 0, segAddrBuf, AddressBufferSize);
        addrBytes[10] = origFlags;

        Marshal.Copy(segBytes, 0, segBuf, totalLen);
        calcChecksums(segBuf, (uint)totalLen, segAddrBuf, 0);

        if (corruptTcpChecksum)
        {
            byte hi = Marshal.ReadByte(segBuf, ipHdrLen + 16);
            byte lo = Marshal.ReadByte(segBuf, ipHdrLen + 17);
            Marshal.WriteByte(segBuf, ipHdrLen + 16, (byte)(hi ^ 0xFF));
            Marshal.WriteByte(segBuf, ipHdrLen + 17, (byte)(lo ^ 0xFF));
        }

        return send(handle, segBuf, (uint)totalLen, out _, segAddrBuf);
    }

    private byte[] GetOrBuildFakeClientHello(string fakeSni)
    {
        string key = string.IsNullOrWhiteSpace(fakeSni) ? "www.arvancloud.ir" : fakeSni.Trim();
        return _fakeClientHelloCache.GetOrAdd(key, BuildFakeTlsClientHello);
    }

    internal static List<(int Offset, int Length)> ComputeSplitSegments(
        int payloadLength,
        int sniOffset,
        int sniLength,
        KernelDesyncMode mode)
    {
        var list = new List<(int Offset, int Length)>(3);
        if (payloadLength <= 2)
        {
            list.Add((0, payloadLength));
            return list;
        }

        if (mode == KernelDesyncMode.SimpleSplit)
        {
            int cut = Math.Clamp(sniOffset + 1, 1, payloadLength - 1);
            list.Add((0, cut));
            list.Add((cut, payloadLength - cut));
            return list;
        }

        if (mode == KernelDesyncMode.TimedMicroSplit && payloadLength >= 8)
        {
            int c1 = Math.Clamp(sniOffset + 1, 1, payloadLength - 4);
            int c2 = Math.Clamp(c1 + 2, c1 + 1, payloadLength - 3);
            int c3 = Math.Clamp(sniOffset + Math.Max(4, sniLength / 2), c2 + 1, payloadLength - 1);
            list.Add((0, c1));
            list.Add((c1, c2 - c1));
            list.Add((c2, c3 - c2));
            list.Add((c3, payloadLength - c3));
            return list;
        }

        int cut1 = Math.Clamp(sniOffset + 1, 1, payloadLength - 2);
        int cut2 = Math.Clamp(sniOffset + Math.Max(3, sniLength / 2), cut1 + 1, payloadLength - 1);
        var seg0 = (0, cut1);
        var seg1 = (cut1, cut2 - cut1);
        var seg2 = (cut2, payloadLength - cut2);

        bool disorder = mode is KernelDesyncMode.FakeDomesticTtlDisorder
            or KernelDesyncMode.FakeBadSumDisorder
            or KernelDesyncMode.FakeBadSumWrongSeqDisorder;

        if (disorder)
        {
            list.Add(seg1);
            list.Add(seg2);
            list.Add(seg0);
        }
        else
        {
            list.Add(seg0);
            list.Add(seg1);
            list.Add(seg2);
        }

        return list;
    }

    internal static byte[] BuildFakeTlsClientHello(string fakeSni)
    {
        byte[] sniBytes = Encoding.ASCII.GetBytes(string.IsNullOrWhiteSpace(fakeSni) ? "www.arvancloud.ir" : fakeSni.Trim());
        int sniEntryLen = 3 + sniBytes.Length;
        int sniExtLen = 2 + sniEntryLen;
        int totalExtLen = 4 + sniExtLen;
        int bodyLen = 2 + 32 + 1 + 2 + 4 + 1 + 1 + 2 + totalExtLen;
        int recordPayloadLen = 4 + bodyLen;
        byte[] buf = new byte[5 + recordPayloadLen];

        int p = 0;
        buf[p++] = 0x16;
        buf[p++] = 0x03;
        buf[p++] = 0x01;
        buf[p++] = (byte)(recordPayloadLen >> 8);
        buf[p++] = (byte)(recordPayloadLen & 0xFF);

        buf[p++] = 0x01;
        buf[p++] = (byte)((bodyLen >> 16) & 0xFF);
        buf[p++] = (byte)((bodyLen >> 8) & 0xFF);
        buf[p++] = (byte)(bodyLen & 0xFF);

        buf[p++] = 0x03;
        buf[p++] = 0x03;
        for (int i = 0; i < 32; i++)
        {
            buf[p++] = (byte)((i * 37 + 0x5A) & 0xFF);
        }

        buf[p++] = 0x00;
        buf[p++] = 0x00;
        buf[p++] = 0x04;
        buf[p++] = 0xC0;
        buf[p++] = 0x2F;
        buf[p++] = 0x13;
        buf[p++] = 0x01;
        buf[p++] = 0x01;
        buf[p++] = 0x00;

        buf[p++] = (byte)(totalExtLen >> 8);
        buf[p++] = (byte)(totalExtLen & 0xFF);

        buf[p++] = 0x00;
        buf[p++] = 0x00;
        buf[p++] = (byte)(sniExtLen >> 8);
        buf[p++] = (byte)(sniExtLen & 0xFF);
        buf[p++] = (byte)(sniEntryLen >> 8);
        buf[p++] = (byte)(sniEntryLen & 0xFF);
        buf[p++] = 0x00;
        buf[p++] = (byte)(sniBytes.Length >> 8);
        buf[p++] = (byte)(sniBytes.Length & 0xFF);
        Buffer.BlockCopy(sniBytes, 0, buf, p, sniBytes.Length);
        return buf;
    }

    internal static bool TryExtractTlsSni(ReadOnlySpan<byte> payload, out string sni, out int sniOffset, out int sniLength)
    {
        sni = string.Empty;
        sniOffset = 0;
        sniLength = 0;

        if (payload.Length < 43 || payload[0] != 0x16 || payload[1] != 0x03 || payload[5] != 0x01)
        {
            return false;
        }

        int pos = 9 + 2 + 32;
        if (pos + 1 > payload.Length)
        {
            return false;
        }

        int sessionIdLen = payload[pos++];
        pos += sessionIdLen;
        if (pos + 2 > payload.Length)
        {
            return false;
        }

        int cipherSuitesLen = (payload[pos] << 8) | payload[pos + 1];
        pos += 2 + cipherSuitesLen;
        if (pos + 1 > payload.Length)
        {
            return false;
        }

        int compLen = payload[pos++];
        pos += compLen;
        if (pos + 2 > payload.Length)
        {
            return false;
        }

        int extTotalLen = (payload[pos] << 8) | payload[pos + 1];
        pos += 2;
        int extEnd = Math.Min(payload.Length, pos + extTotalLen);

        while (pos + 4 <= extEnd)
        {
            int extType = (payload[pos] << 8) | payload[pos + 1];
            int extLen = (payload[pos + 2] << 8) | payload[pos + 3];
            pos += 4;
            if (pos + extLen > extEnd)
            {
                return false;
            }

            if (extType == 0 && extLen >= 5)
            {
                int listLen = (payload[pos] << 8) | payload[pos + 1];
                int namePos = pos + 2;
                int nameEnd = Math.Min(pos + extLen, namePos + listLen);
                while (namePos + 3 <= nameEnd)
                {
                    byte nameType = payload[namePos];
                    int nameLen = (payload[namePos + 1] << 8) | payload[namePos + 2];
                    namePos += 3;
                    if (namePos + nameLen > nameEnd)
                    {
                        return false;
                    }

                    if (nameType == 0 && nameLen > 0)
                    {
                        sniOffset = namePos;
                        sniLength = nameLen;
                        sni = Encoding.ASCII.GetString(payload.Slice(namePos, nameLen));
                        return true;
                    }

                    namePos += nameLen;
                }
            }

            pos += extLen;
        }

        return false;
    }

    internal static bool TryExtractHttpHost(
        ReadOnlySpan<byte> payload,
        out string host,
        out int hostHeaderOffset,
        out int hostValueOffset,
        out int hostValueLength)
    {
        host = string.Empty;
        hostHeaderOffset = 0;
        hostValueOffset = 0;
        hostValueLength = 0;

        if (payload.Length < 16)
        {
            return false;
        }

        byte b0 = payload[0];
        if (b0 is not (byte)'G' and not (byte)'P' and not (byte)'H' and not (byte)'O' and not (byte)'C' and not (byte)'D')
        {
            return false;
        }

        string text = Encoding.ASCII.GetString(payload);
        int idx = text.IndexOf("\r\nHost:", StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
        {
            return false;
        }

        hostHeaderOffset = idx + 2;
        int valStart = hostHeaderOffset + 5;
        while (valStart < text.Length && text[valStart] is ' ' or '\t')
        {
            valStart++;
        }

        int lineEnd = text.IndexOf("\r\n", valStart, StringComparison.Ordinal);
        if (lineEnd < 0)
        {
            lineEnd = text.Length;
        }

        if (lineEnd <= valStart)
        {
            return false;
        }

        string rawHost = text[valStart..lineEnd].Trim();
        int colonIdx = rawHost.IndexOf(':');
        if (colonIdx > 0)
        {
            rawHost = rawHost[..colonIdx];
        }

        if (string.IsNullOrWhiteSpace(rawHost))
        {
            return false;
        }

        host = rawHost;
        hostValueOffset = valStart;
        hostValueLength = rawHost.Length;
        return true;
    }

    internal static bool TryParseDnsQuery(
        ReadOnlySpan<byte> payload,
        out ushort txId,
        out string qname,
        out ushort qtype,
        out ushort qclass,
        out int questionEndOffset)
    {
        txId = 0;
        qname = string.Empty;
        qtype = 0;
        qclass = 0;
        questionEndOffset = 0;

        if (payload.Length < 17)
        {
            return false;
        }

        ushort flags = (ushort)((payload[2] << 8) | payload[3]);
        if ((flags & 0x8000) != 0)
        {
            return false;
        }

        int qdCount = (payload[4] << 8) | payload[5];
        if (qdCount != 1)
        {
            return false;
        }

        txId = (ushort)((payload[0] << 8) | payload[1]);
        int offset = 12;
        var sb = new StringBuilder(64);

        while (offset < payload.Length)
        {
            byte len = payload[offset++];
            if (len == 0)
            {
                break;
            }

            if ((len & 0xC0) != 0 || offset + len > payload.Length || sb.Length + len + 1 > 253)
            {
                return false;
            }

            if (sb.Length > 0)
            {
                sb.Append('.');
            }

            sb.Append(Encoding.ASCII.GetString(payload.Slice(offset, len)));
            offset += len;
        }

        if (sb.Length == 0 || offset + 4 > payload.Length)
        {
            return false;
        }

        qtype = (ushort)((payload[offset] << 8) | payload[offset + 1]);
        qclass = (ushort)((payload[offset + 2] << 8) | payload[offset + 3]);
        questionEndOffset = offset + 4;
        qname = sb.ToString().ToLowerInvariant();
        return true;
    }

    internal static byte[] BuildDnsEmptyNoErrorReply(ReadOnlySpan<byte> queryPayload, int questionEndOffset)
    {
        byte[] reply = new byte[questionEndOffset];
        queryPayload[..questionEndOffset].CopyTo(reply);
        reply[2] = 0x81;
        reply[3] = 0x80;
        reply[4] = 0x00;
        reply[5] = 0x01;
        reply[6] = 0x00;
        reply[7] = 0x00;
        reply[8] = 0x00;
        reply[9] = 0x00;
        reply[10] = 0x00;
        reply[11] = 0x00;
        return reply;
    }

    internal static byte[] BuildDnsARecordReply(
        ReadOnlySpan<byte> queryPayload,
        int questionEndOffset,
        IReadOnlyList<IPAddress> ipv4Addresses,
        uint ttlSeconds = 60)
    {
        var v4List = new List<IPAddress>(4);
        for (int i = 0; i < ipv4Addresses.Count && v4List.Count < 4; i++)
        {
            if (ipv4Addresses[i].AddressFamily == AddressFamily.InterNetwork)
            {
                v4List.Add(ipv4Addresses[i]);
            }
        }

        int totalLen = questionEndOffset + v4List.Count * 16;
        byte[] reply = new byte[totalLen];
        queryPayload[..questionEndOffset].CopyTo(reply);
        reply[2] = 0x81;
        reply[3] = 0x80;
        reply[4] = 0x00;
        reply[5] = 0x01;
        reply[6] = (byte)(v4List.Count >> 8);
        reply[7] = (byte)(v4List.Count & 0xFF);
        reply[8] = 0x00;
        reply[9] = 0x00;
        reply[10] = 0x00;
        reply[11] = 0x00;

        int p = questionEndOffset;
        for (int i = 0; i < v4List.Count; i++)
        {
            reply[p++] = 0xC0;
            reply[p++] = 0x0C;
            reply[p++] = 0x00;
            reply[p++] = 0x01;
            reply[p++] = 0x00;
            reply[p++] = 0x01;
            reply[p++] = (byte)((ttlSeconds >> 24) & 0xFF);
            reply[p++] = (byte)((ttlSeconds >> 16) & 0xFF);
            reply[p++] = (byte)((ttlSeconds >> 8) & 0xFF);
            reply[p++] = (byte)(ttlSeconds & 0xFF);
            reply[p++] = 0x00;
            reply[p++] = 0x04;
            v4List[i].TryWriteBytes(reply.AsSpan(p, 4), out _);
            p += 4;
        }

        return reply;
    }

    private static uint ReadUInt32Be(byte[] buffer, int offset) =>
        ((uint)buffer[offset] << 24)
        | ((uint)buffer[offset + 1] << 16)
        | ((uint)buffer[offset + 2] << 8)
        | buffer[offset + 3];

    private static ushort ReadUInt16Be(byte[] buffer, int offset) =>
        (ushort)((buffer[offset] << 8) | buffer[offset + 1]);

    private static void WriteUInt32Be(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static void WriteUInt16Be(byte[] buffer, int offset, ushort value)
    {
        buffer[offset] = (byte)(value >> 8);
        buffer[offset + 1] = (byte)value;
    }

    private readonly record struct TelegramFlowKey(uint DstIp, ushort SrcPort);
}
