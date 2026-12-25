namespace Beshkan.Services;

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

public enum DisguiseKind
{
    Quic,
    Stun,
    Dns,
    Sip,
    Heavy
}

public static class WarpCrypto
{
    public const int InitiationSize = 148;
    public const int ResponseSize = 92;
    public const int CookieReplySize = 64;

    private const int BlockSize = 64;

    private static readonly uint[] Blake2sIv =
    [
        0x6A09E667u, 0xBB67AE85u, 0x3C6EF372u, 0xA54FF53Au,
        0x510E527Fu, 0x9B05688Cu, 0x1F83D9ABu, 0x5BE0CD19u
    ];

    private static readonly int[][] Blake2sSigma =
    [
        [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15],
        [14, 10, 4, 8, 9, 15, 13, 6, 1, 12, 0, 2, 11, 7, 5, 3],
        [11, 8, 12, 0, 5, 2, 15, 13, 10, 14, 3, 6, 7, 1, 9, 4],
        [7, 9, 3, 1, 13, 12, 11, 14, 2, 6, 5, 10, 4, 0, 15, 8],
        [9, 0, 5, 7, 2, 4, 10, 15, 14, 1, 11, 12, 6, 8, 3, 13],
        [2, 12, 6, 10, 0, 11, 8, 3, 4, 13, 7, 5, 15, 14, 1, 9],
        [12, 5, 1, 15, 14, 13, 4, 10, 0, 7, 6, 3, 9, 2, 8, 11],
        [13, 11, 7, 14, 12, 1, 3, 9, 5, 0, 15, 4, 8, 6, 2, 10],
        [6, 15, 14, 9, 11, 3, 0, 8, 12, 2, 13, 7, 1, 4, 10, 5],
        [10, 2, 8, 4, 7, 6, 1, 5, 15, 11, 9, 14, 3, 12, 13, 0]
    ];

    private static readonly BigInteger PolyP = (BigInteger.One << 130) - 5;
    private static readonly BigInteger PolyMask128 = (BigInteger.One << 128) - 1;
    private static readonly BigInteger CurveP = (BigInteger.One << 255) - 19;
    private static readonly BigInteger CurveA24 = new(121665);

    private static readonly byte[] Construction = Encoding.ASCII.GetBytes("Noise_IKpsk2_25519_ChaChaPoly_BLAKE2s");
    private static readonly byte[] Identifier = Encoding.ASCII.GetBytes("WireGuard v1 zx2c4 Jason@zx2c4.com");
    private static readonly byte[] LabelMac1 = Encoding.ASCII.GetBytes("mac1----");

    private static long _lastTimestamp;

    public static byte[] Blake2sHash(ReadOnlySpan<byte> data, int outLen = 32, ReadOnlySpan<byte> key = default)
    {
        if (outLen is < 1 or > 32)
        {
            throw new ArgumentOutOfRangeException(nameof(outLen));
        }
        if (key.Length > 32)
        {
            throw new ArgumentOutOfRangeException(nameof(key));
        }

        Span<uint> h = stackalloc uint[8];
        Blake2sIv.CopyTo(h);
        h[0] ^= 0x01010000u | ((uint)key.Length << 8) | (uint)outLen;

        byte[] input;
        if (key.Length == 0)
        {
            input = data.ToArray();
        }
        else
        {
            input = new byte[BlockSize + data.Length];
            key.CopyTo(input);
            data.CopyTo(input.AsSpan(BlockSize));
        }

        Span<uint> v = stackalloc uint[16];
        Span<uint> m = stackalloc uint[16];
        ulong counter = 0;
        int offset = 0;

        while (input.Length - offset > BlockSize)
        {
            counter += BlockSize;
            Blake2sCompress(h, input.AsSpan(offset, BlockSize), counter, false, v, m);
            offset += BlockSize;
        }

        Span<byte> last = stackalloc byte[BlockSize];
        int remaining = input.Length - offset;
        input.AsSpan(offset, remaining).CopyTo(last);
        counter += (ulong)remaining;
        Blake2sCompress(h, last, counter, true, v, m);

        byte[] full = new byte[32];
        for (int i = 0; i < 8; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(full.AsSpan(i * 4, 4), h[i]);
        }

        if (outLen == 32)
        {
            return full;
        }
        byte[] outBytes = new byte[outLen];
        Buffer.BlockCopy(full, 0, outBytes, 0, outLen);
        return outBytes;
    }

    public static byte[] Blake2sHmac(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data)
    {
        Span<byte> k = stackalloc byte[BlockSize];
        if (key.Length > BlockSize)
        {
            byte[] hashed = Blake2sHash(key);
            hashed.CopyTo(k);
        }
        else
        {
            key.CopyTo(k);
        }

        byte[] inner = new byte[BlockSize + data.Length];
        Span<byte> outerPrefix = stackalloc byte[BlockSize];
        for (int i = 0; i < BlockSize; i++)
        {
            inner[i] = (byte)(k[i] ^ 0x36);
            outerPrefix[i] = (byte)(k[i] ^ 0x5C);
        }
        data.CopyTo(inner.AsSpan(BlockSize));
        byte[] innerHash = Blake2sHash(inner);

        byte[] outer = new byte[BlockSize + innerHash.Length];
        outerPrefix.CopyTo(outer);
        innerHash.CopyTo(outer.AsSpan(BlockSize));
        return Blake2sHash(outer);
    }

    public static byte[][] Blake2sKdf(ReadOnlySpan<byte> chainingKey, ReadOnlySpan<byte> input, int n)
    {
        byte[] prk = Blake2sHmac(chainingKey, input);
        byte[][] outputs = new byte[n][];
        byte[] previous = [];
        for (int i = 1; i <= n; i++)
        {
            byte[] msg = new byte[previous.Length + 1];
            Buffer.BlockCopy(previous, 0, msg, 0, previous.Length);
            msg[^1] = (byte)i;
            previous = Blake2sHmac(prk, msg);
            outputs[i - 1] = previous;
        }
        return outputs;
    }

    public static byte[] ChaCha20Block(ReadOnlySpan<byte> key, uint counter, ReadOnlySpan<byte> nonce)
    {
        Span<uint> state = stackalloc uint[16];
        state[0] = 0x61707865u;
        state[1] = 0x3320646Eu;
        state[2] = 0x79622D32u;
        state[3] = 0x6B206574u;
        for (int i = 0; i < 8; i++)
        {
            state[4 + i] = BinaryPrimitives.ReadUInt32LittleEndian(key.Slice(i * 4, 4));
        }
        state[12] = counter;
        for (int i = 0; i < 3; i++)
        {
            state[13 + i] = BinaryPrimitives.ReadUInt32LittleEndian(nonce.Slice(i * 4, 4));
        }

        Span<uint> x = stackalloc uint[16];
        state.CopyTo(x);
        for (int i = 0; i < 10; i++)
        {
            QuarterRound(x, 0, 4, 8, 12);
            QuarterRound(x, 1, 5, 9, 13);
            QuarterRound(x, 2, 6, 10, 14);
            QuarterRound(x, 3, 7, 11, 15);
            QuarterRound(x, 0, 5, 10, 15);
            QuarterRound(x, 1, 6, 11, 12);
            QuarterRound(x, 2, 7, 8, 13);
            QuarterRound(x, 3, 4, 9, 14);
        }

        byte[] output = new byte[64];
        for (int i = 0; i < 16; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(i * 4, 4), unchecked(x[i] + state[i]));
        }
        return output;
    }

    public static byte[] Poly1305Mac(ReadOnlySpan<byte> key, ReadOnlySpan<byte> message)
    {
        Span<byte> rBytes = stackalloc byte[16];
        key[..16].CopyTo(rBytes);
        rBytes[3] &= 0x0F;
        rBytes[7] &= 0x0F;
        rBytes[11] &= 0x0F;
        rBytes[15] &= 0x0F;
        rBytes[4] &= 0xFC;
        rBytes[8] &= 0xFC;
        rBytes[12] &= 0xFC;

        BigInteger r = new(rBytes, isUnsigned: true, isBigEndian: false);
        BigInteger s = new(key.Slice(16, 16), isUnsigned: true, isBigEndian: false);
        BigInteger acc = BigInteger.Zero;
        Span<byte> chunk = stackalloc byte[17];

        int i = 0;
        while (i < message.Length)
        {
            int count = Math.Min(16, message.Length - i);
            message.Slice(i, count).CopyTo(chunk);
            chunk[count] = 1;
            BigInteger n = new(chunk[..(count + 1)], isUnsigned: true, isBigEndian: false);
            acc = (acc + n) * r % PolyP;
            i += count;
        }

        acc = (acc + s) & PolyMask128;
        byte[] raw = acc.ToByteArray(isUnsigned: true, isBigEndian: false);
        byte[] tag = new byte[16];
        Buffer.BlockCopy(raw, 0, tag, 0, Math.Min(16, raw.Length));
        return tag;
    }

    public static byte[] ChaChaPolySeal(ReadOnlySpan<byte> key, ulong counter, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> aad)
    {
        Span<byte> nonce = stackalloc byte[12];
        nonce.Clear();
        BinaryPrimitives.WriteUInt64LittleEndian(nonce.Slice(4, 8), counter);
        return ChaChaPolySeal(key, nonce, plaintext, aad);
    }

    public static byte[] ChaChaPolySeal(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> aad)
    {
        if (key.Length != 32 || nonce.Length != 12)
        {
            throw new ArgumentException("Invalid ChaCha20-Poly1305 key or nonce length.");
        }

        byte[] polyKeyBlock = ChaCha20Block(key, 0, nonce);
        byte[] ciphertext = new byte[plaintext.Length];
        uint blockCounter = 1;
        int offset = 0;
        while (offset < plaintext.Length)
        {
            byte[] ks = ChaCha20Block(key, blockCounter++, nonce);
            int n = Math.Min(64, plaintext.Length - offset);
            for (int j = 0; j < n; j++)
            {
                ciphertext[offset + j] = (byte)(plaintext[offset + j] ^ ks[j]);
            }
            offset += n;
        }

        int aadPad = (16 - (aad.Length % 16)) % 16;
        int ctPad = (16 - (ciphertext.Length % 16)) % 16;
        byte[] macInput = new byte[aad.Length + aadPad + ciphertext.Length + ctPad + 16];
        aad.CopyTo(macInput);
        int pos = aad.Length + aadPad;
        ciphertext.CopyTo(macInput.AsSpan(pos));
        pos += ciphertext.Length + ctPad;
        BinaryPrimitives.WriteUInt64LittleEndian(macInput.AsSpan(pos, 8), (ulong)aad.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(macInput.AsSpan(pos + 8, 8), (ulong)ciphertext.Length);

        byte[] tag = Poly1305Mac(polyKeyBlock.AsSpan(0, 32), macInput);
        byte[] output = new byte[ciphertext.Length + 16];
        Buffer.BlockCopy(ciphertext, 0, output, 0, ciphertext.Length);
        Buffer.BlockCopy(tag, 0, output, ciphertext.Length, 16);
        return output;
    }

    public static byte[] GeneratePrivateKey()
    {
        byte[] key = new byte[32];
        RandomNumberGenerator.Fill(key);
        ClampScalar(key);
        return key;
    }

    public static byte[] X25519Dh(ReadOnlySpan<byte> privateKey, ReadOnlySpan<byte> publicKey = default)
    {
        Span<byte> k = stackalloc byte[32];
        privateKey[..32].CopyTo(k);
        ClampScalar(k);

        BigInteger u;
        if (publicKey.IsEmpty)
        {
            u = new BigInteger(9);
        }
        else
        {
            Span<byte> uBytes = stackalloc byte[32];
            publicKey[..32].CopyTo(uBytes);
            uBytes[31] &= 0x7F;
            u = new BigInteger(uBytes, isUnsigned: true, isBigEndian: false) % CurveP;
        }

        BigInteger x1 = u;
        BigInteger x2 = BigInteger.One;
        BigInteger z2 = BigInteger.Zero;
        BigInteger x3 = u;
        BigInteger z3 = BigInteger.One;
        int swap = 0;

        for (int t = 254; t >= 0; t--)
        {
            int kt = (k[t >> 3] >> (t & 7)) & 1;
            swap ^= kt;
            if (swap != 0)
            {
                (x2, x3) = (x3, x2);
                (z2, z3) = (z3, z2);
            }
            swap = kt;

            BigInteger a = ModP(x2 + z2);
            BigInteger aa = ModP(a * a);
            BigInteger b = ModP(x2 - z2);
            BigInteger bb = ModP(b * b);
            BigInteger e = ModP(aa - bb);
            BigInteger c = ModP(x3 + z3);
            BigInteger d = ModP(x3 - z3);
            BigInteger da = ModP(d * a);
            BigInteger cb = ModP(c * b);
            BigInteger sum = ModP(da + cb);
            BigInteger diff = ModP(da - cb);
            x3 = ModP(sum * sum);
            z3 = ModP(x1 * ModP(diff * diff));
            x2 = ModP(aa * bb);
            z2 = ModP(e * ModP(aa + ModP(CurveA24 * e)));
        }

        if (swap != 0)
        {
            (x2, x3) = (x3, x2);
            (z2, z3) = (z3, z2);
        }

        BigInteger result = ModP(x2 * BigInteger.ModPow(z2, CurveP - 2, CurveP));
        byte[] encoded = result.ToByteArray(isUnsigned: true, isBigEndian: false);
        byte[] output = new byte[32];
        Buffer.BlockCopy(encoded, 0, output, 0, Math.Min(32, encoded.Length));
        return output;
    }

    public static byte[] Tai64n()
    {
        long nowNanos = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1_000_000L;
        while (true)
        {
            long prev = Volatile.Read(ref _lastTimestamp);
            long next = Math.Max(prev + 1, nowNanos);
            if (Interlocked.CompareExchange(ref _lastTimestamp, next, prev) == prev)
            {
                byte[] stamp = new byte[12];
                BinaryPrimitives.WriteInt64BigEndian(stamp.AsSpan(0, 8), 0x400000000000000AL + next / 1_000_000_000L);
                BinaryPrimitives.WriteInt32BigEndian(stamp.AsSpan(8, 4), (int)(next % 1_000_000_000L));
                return stamp;
            }
        }
    }

    public static byte[] BuildWgInitiation(
        byte[] staticPrivate,
        byte[] staticPublic,
        byte[] peerPublic,
        uint senderIndex,
        byte[]? ephemeralPrivate = null,
        byte[]? timestamp = null)
    {
        byte[] chainingKey = Blake2sHash(Construction);
        byte[] hash = Blake2sHash(Concat(chainingKey, Identifier));
        hash = Blake2sHash(Concat(hash, peerPublic));

        byte[] ephPriv = ephemeralPrivate ?? GeneratePrivateKey();
        byte[] ephPub = X25519Dh(ephPriv);
        chainingKey = Blake2sKdf(chainingKey, ephPub, 1)[0];
        hash = Blake2sHash(Concat(hash, ephPub));

        byte[][] kdf1 = Blake2sKdf(chainingKey, X25519Dh(ephPriv, peerPublic), 2);
        byte[] encryptedStatic = ChaChaPolySeal(kdf1[1], 0UL, staticPublic, hash);
        hash = Blake2sHash(Concat(hash, encryptedStatic));

        byte[][] kdf2 = Blake2sKdf(kdf1[0], X25519Dh(staticPrivate, peerPublic), 2);
        byte[] ts = timestamp ?? Tai64n();
        byte[] encryptedTs = ChaChaPolySeal(kdf2[1], 0UL, ts, hash);

        byte[] msg = new byte[InitiationSize];
        BinaryPrimitives.WriteUInt32LittleEndian(msg.AsSpan(0, 4), 1u);
        BinaryPrimitives.WriteUInt32LittleEndian(msg.AsSpan(4, 4), senderIndex);
        Buffer.BlockCopy(ephPub, 0, msg, 8, 32);
        Buffer.BlockCopy(encryptedStatic, 0, msg, 40, 48);
        Buffer.BlockCopy(encryptedTs, 0, msg, 88, 28);

        byte[] mac1Key = Blake2sHash(Concat(LabelMac1, peerPublic));
        byte[] mac1 = Blake2sHash(msg.AsSpan(0, 116), 16, mac1Key);
        Buffer.BlockCopy(mac1, 0, msg, 116, 16);
        return msg;
    }

    public static bool IsWgReplyTo(byte[] packet, int length, uint senderIndex)
    {
        if (length == ResponseSize && packet[0] == 2)
        {
            return BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8, 4)) == senderIndex;
        }
        if (length == CookieReplySize && packet[0] == 3)
        {
            return BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4, 4)) == senderIndex;
        }
        return false;
    }

    private static BigInteger ModP(BigInteger x)
    {
        BigInteger r = x % CurveP;
        return r.Sign < 0 ? r + CurveP : r;
    }

    private static void ClampScalar(Span<byte> key)
    {
        key[0] &= 248;
        key[31] = (byte)((key[31] & 127) | 64);
    }

    private static void Blake2sCompress(Span<uint> h, ReadOnlySpan<byte> block, ulong counter, bool last, Span<uint> v, Span<uint> m)
    {
        for (int i = 0; i < 16; i++)
        {
            m[i] = BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(i * 4, 4));
        }
        for (int i = 0; i < 8; i++)
        {
            v[i] = h[i];
            v[i + 8] = Blake2sIv[i];
        }
        v[12] ^= (uint)counter;
        v[13] ^= (uint)(counter >> 32);
        if (last)
        {
            v[14] = ~v[14];
        }

        for (int round = 0; round < 10; round++)
        {
            int[] s = Blake2sSigma[round];
            Mix(v, 0, 4, 8, 12, m[s[0]], m[s[1]]);
            Mix(v, 1, 5, 9, 13, m[s[2]], m[s[3]]);
            Mix(v, 2, 6, 10, 14, m[s[4]], m[s[5]]);
            Mix(v, 3, 7, 11, 15, m[s[6]], m[s[7]]);
            Mix(v, 0, 5, 10, 15, m[s[8]], m[s[9]]);
            Mix(v, 1, 6, 11, 12, m[s[10]], m[s[11]]);
            Mix(v, 2, 7, 8, 13, m[s[12]], m[s[13]]);
            Mix(v, 3, 4, 9, 14, m[s[14]], m[s[15]]);
        }

        for (int i = 0; i < 8; i++)
        {
            h[i] ^= v[i] ^ v[i + 8];
        }
    }

    private static void Mix(Span<uint> v, int a, int b, int c, int d, uint x, uint y)
    {
        v[a] = unchecked(v[a] + v[b] + x);
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 16);
        v[c] = unchecked(v[c] + v[d]);
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 12);
        v[a] = unchecked(v[a] + v[b] + y);
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 8);
        v[c] = unchecked(v[c] + v[d]);
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 7);
    }

    private static void QuarterRound(Span<uint> x, int a, int b, int c, int d)
    {
        x[a] = unchecked(x[a] + x[b]);
        x[d] = BitOperations.RotateLeft(x[d] ^ x[a], 16);
        x[c] = unchecked(x[c] + x[d]);
        x[b] = BitOperations.RotateLeft(x[b] ^ x[c], 12);
        x[a] = unchecked(x[a] + x[b]);
        x[d] = BitOperations.RotateLeft(x[d] ^ x[a], 8);
        x[c] = unchecked(x[c] + x[d]);
        x[b] = BitOperations.RotateLeft(x[b] ^ x[c], 7);
    }

    private static byte[] Concat(byte[] a, byte[] b)
    {
        byte[] result = new byte[a.Length + b.Length];
        Buffer.BlockCopy(a, 0, result, 0, a.Length);
        Buffer.BlockCopy(b, 0, result, a.Length, b.Length);
        return result;
    }
}

public static class PacketDisguise
{
    private const int MinQuicDatagram = 1200;
    private const int QuicPnLength = 4;
    private const int QuicTagLength = 16;

    private static readonly byte[] QuicInitialSaltV1 = Convert.FromHexString("38762cf7f55934b34d179ae6a4c80cadccbb7f0a");

    public static readonly string[] DomesticSnis =
    [
        "digikala.com",
        "aparat.com",
        "divar.ir",
        "snapp.ir",
        "torob.com",
        "arvancloud.ir",
        "shaparak.ir",
        "telewebion.com",
        "rubika.ir",
        "eitaa.com"
    ];

    private static readonly string[] SipHosts =
    [
        "sip.irancell.ir",
        "sip.tci.ir",
        "sip.shatel.ir",
        "voip.ms"
    ];

    private static readonly uint[] Crc32Table = BuildCrc32Table();

    public static (byte[] Key, byte[] Iv, byte[] Hp) DeriveQuicInitialKeys(byte[] dcid)
    {
        byte[] initialSecret = HMACSHA256.HashData(QuicInitialSaltV1, dcid);
        byte[] clientSecret = HkdfExpandLabel(initialSecret, "client in", 32);
        return (
            HkdfExpandLabel(clientSecret, "quic key", 16),
            HkdfExpandLabel(clientSecret, "quic iv", 12),
            HkdfExpandLabel(clientSecret, "quic hp", 16)
        );
    }

    public static byte[] BuildQuicInitial(string? sni = null)
    {
        string targetSni = string.IsNullOrWhiteSpace(sni)
            ? DomesticSnis[Random.Shared.Next(DomesticSnis.Length)]
            : sni.Trim();

        byte[] dcid = new byte[8];
        RandomNumberGenerator.Fill(dcid);
        var (key, iv, hp) = DeriveQuicInitialKeys(dcid);

        byte[] cryptoFrame = BuildQuicCryptoFrame(BuildQuicClientHello(targetSni));
        using var hdrMs = new MemoryStream();
        hdrMs.WriteByte(0xC0 | (QuicPnLength - 1));
        hdrMs.Write([0x00, 0x00, 0x00, 0x01]);
        hdrMs.WriteByte((byte)dcid.Length);
        hdrMs.Write(dcid);
        hdrMs.WriteByte(0);
        hdrMs.WriteByte(0);
        byte[] headerPrefix = hdrMs.ToArray();

        int payloadLen = MinQuicDatagram - headerPrefix.Length - 2 - QuicPnLength - QuicTagLength;
        byte[] payload = new byte[payloadLen];
        Buffer.BlockCopy(cryptoFrame, 0, payload, 0, Math.Min(cryptoFrame.Length, payloadLen));

        byte[] lengthVarint = EncodeQuicVarInt(QuicPnLength + payload.Length + QuicTagLength, 2);
        byte[] header = new byte[headerPrefix.Length + lengthVarint.Length + QuicPnLength];
        Buffer.BlockCopy(headerPrefix, 0, header, 0, headerPrefix.Length);
        Buffer.BlockCopy(lengthVarint, 0, header, headerPrefix.Length, lengthVarint.Length);

        byte[] nonce = (byte[])iv.Clone();
        int pnOffset = header.Length - QuicPnLength;
        for (int i = 0; i < QuicPnLength; i++)
        {
            nonce[nonce.Length - QuicPnLength + i] ^= header[pnOffset + i];
        }

        byte[] ciphertext = new byte[payload.Length];
        byte[] tag = new byte[QuicTagLength];
        using (var aesGcm = new AesGcm(key, QuicTagLength))
        {
            aesGcm.Encrypt(nonce, payload, ciphertext, tag, header);
        }

        byte[] protectedPayload = new byte[ciphertext.Length + tag.Length];
        Buffer.BlockCopy(ciphertext, 0, protectedPayload, 0, ciphertext.Length);
        Buffer.BlockCopy(tag, 0, protectedPayload, ciphertext.Length, tag.Length);

        byte[] sample = new byte[16];
        Buffer.BlockCopy(protectedPayload, 4 - QuicPnLength, sample, 0, 16);
        byte[] mask;
        using (var aes = Aes.Create())
        {
            aes.Key = hp;
            mask = aes.EncryptEcb(sample, PaddingMode.None);
        }

        header[0] ^= (byte)(mask[0] & 0x0F);
        for (int i = 0; i < QuicPnLength; i++)
        {
            header[pnOffset + i] ^= mask[1 + i];
        }

        byte[] packet = new byte[header.Length + protectedPayload.Length];
        Buffer.BlockCopy(header, 0, packet, 0, header.Length);
        Buffer.BlockCopy(protectedPayload, 0, packet, header.Length, protectedPayload.Length);
        return packet;
    }

    public static byte[] BuildStunBindingRequest()
    {
        byte[] txId = new byte[12];
        RandomNumberGenerator.Fill(txId);
        using var attrs = new MemoryStream();

        WriteStunAttribute(attrs, 0x0006, Encoding.ASCII.GetBytes($"{RandomToken(4)}:{RandomToken(4)}"));
        byte[] iceBytes = new byte[8];
        RandomNumberGenerator.Fill(iceBytes);
        WriteStunAttribute(attrs, 0x802A, iceBytes);
        byte[] prioBytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(prioBytes, (uint)(0x6E7F00FF - Random.Shared.Next(0x100)));
        WriteStunAttribute(attrs, 0x0024, prioBytes);

        byte[] beforeIntegrity = attrs.ToArray();
        byte[] hdrIntegrity = BuildStunHeader(beforeIntegrity.Length + 24, txId);
        byte[] hmacInput = new byte[hdrIntegrity.Length + beforeIntegrity.Length];
        Buffer.BlockCopy(hdrIntegrity, 0, hmacInput, 0, hdrIntegrity.Length);
        Buffer.BlockCopy(beforeIntegrity, 0, hmacInput, hdrIntegrity.Length, beforeIntegrity.Length);
        byte[] integrity = HMACSHA1.HashData(Encoding.ASCII.GetBytes(RandomToken(22)), hmacInput);
        WriteStunAttribute(attrs, 0x0008, integrity);

        byte[] beforeFp = attrs.ToArray();
        byte[] hdrFp = BuildStunHeader(beforeFp.Length + 8, txId);
        byte[] crcInput = new byte[hdrFp.Length + beforeFp.Length];
        Buffer.BlockCopy(hdrFp, 0, crcInput, 0, hdrFp.Length);
        Buffer.BlockCopy(beforeFp, 0, crcInput, hdrFp.Length, beforeFp.Length);
        uint crc = ComputeCrc32(crcInput) ^ 0x5354554Eu;
        byte[] fpBytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(fpBytes, crc);
        WriteStunAttribute(attrs, 0x8028, fpBytes);

        byte[] body = attrs.ToArray();
        byte[] header = BuildStunHeader(body.Length, txId);
        byte[] packet = new byte[header.Length + body.Length];
        Buffer.BlockCopy(header, 0, packet, 0, header.Length);
        Buffer.BlockCopy(body, 0, packet, header.Length, body.Length);
        return packet;
    }

    public static byte[] BuildDnsQuery(string? domain = null)
    {
        string target = string.IsNullOrWhiteSpace(domain)
            ? DomesticSnis[Random.Shared.Next(DomesticSnis.Length)]
            : domain.Trim().TrimEnd('.');

        using var ms = new MemoryStream();
        Span<byte> hdr = stackalloc byte[12];
        BinaryPrimitives.WriteUInt16BigEndian(hdr[..2], (ushort)Random.Shared.Next(0x10000));
        BinaryPrimitives.WriteUInt16BigEndian(hdr.Slice(2, 2), 0x0120);
        BinaryPrimitives.WriteUInt16BigEndian(hdr.Slice(4, 2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(hdr.Slice(6, 2), 0);
        BinaryPrimitives.WriteUInt16BigEndian(hdr.Slice(8, 2), 0);
        BinaryPrimitives.WriteUInt16BigEndian(hdr.Slice(10, 2), 1);
        ms.Write(hdr);

        foreach (string label in target.Split('.'))
        {
            byte[] lb = Encoding.ASCII.GetBytes(label);
            ms.WriteByte((byte)lb.Length);
            ms.Write(lb);
        }
        ms.WriteByte(0);
        byte qtype = Random.Shared.Next(2) == 0 ? (byte)1 : (byte)65;
        ms.Write([0x00, qtype, 0x00, 0x01]);
        ms.Write([0x00, 0x00, 0x29, 0x04, 0xD0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]);
        return ms.ToArray();
    }

    public static byte[] BuildSipOptions()
    {
        int user = 1000 + Random.Shared.Next(9000);
        string host = SipHosts[Random.Shared.Next(SipHosts.Length)];
        string localIp = $"192.168.{1 + Random.Shared.Next(254)}.{2 + Random.Shared.Next(252)}";
        int cseq = 1 + Random.Shared.Next(499);
        string sip =
            $"OPTIONS sip:{host} SIP/2.0\r\n" +
            $"Via: SIP/2.0/UDP {localIp}:5060;rport;branch=z9hG4bK{RandomToken(10)}\r\n" +
            "Max-Forwards: 70\r\n" +
            $"From: <sip:user{user}@{host}>;tag={RandomToken(8)}\r\n" +
            $"To: <sip:user{user}@{host}>\r\n" +
            $"Call-ID: {RandomToken(16)}@{localIp}\r\n" +
            $"CSeq: {cseq} OPTIONS\r\n" +
            $"Contact: <sip:user{user}@{localIp}:5060>\r\n" +
            "User-Agent: MicroSIP/3.21.4\r\n" +
            "Accept: application/sdp\r\n" +
            "Content-Length: 0\r\n\r\n";
        return Encoding.ASCII.GetBytes(sip);
    }

    public static byte[]? BuildFirstPacket(DisguiseKind kind, string? sni = null) => kind switch
    {
        DisguiseKind.Quic => BuildQuicInitial(sni),
        DisguiseKind.Stun => BuildStunBindingRequest(),
        DisguiseKind.Dns => BuildDnsQuery(sni),
        DisguiseKind.Sip => BuildSipOptions(),
        _ => null
    };

    public static List<IspNoiseRule> BuildXrayNoises(DisguiseKind kind, string? sni = null)
    {
        var list = new List<IspNoiseRule>();
        if (kind == DisguiseKind.Heavy)
        {
            for (int i = 0; i < 8; i++)
            {
                list.Add(new IspNoiseRule("rand", "24-420", "4-14"));
            }
            return list;
        }

        byte[]? first = BuildFirstPacket(kind, sni);
        if (first != null && first.Length > 0)
        {
            list.Add(new IspNoiseRule("base64", Convert.ToBase64String(first), "8-15"));
        }

        int junkCount = 3 + Random.Shared.Next(2);
        for (int i = 0; i < junkCount; i++)
        {
            int jmin = 40 + Random.Shared.Next(25);
            int jmax = jmin + 20 + Random.Shared.Next(41);
            list.Add(new IspNoiseRule("rand", $"{jmin}-{jmax}", "6-16"));
        }
        return list;
    }

    private static byte[] HkdfExpandLabel(byte[] secret, string label, int length)
    {
        byte[] fullLabel = Encoding.ASCII.GetBytes("tls13 " + label);
        byte[] info = new byte[4 + fullLabel.Length + 1];
        BinaryPrimitives.WriteUInt16BigEndian(info.AsSpan(0, 2), (ushort)length);
        info[2] = (byte)fullLabel.Length;
        Buffer.BlockCopy(fullLabel, 0, info, 3, fullLabel.Length);
        info[3 + fullLabel.Length] = 0;
        info[^1] = 1;
        byte[] block = HMACSHA256.HashData(secret, info);
        byte[] result = new byte[length];
        Buffer.BlockCopy(block, 0, result, 0, length);
        return result;
    }

    private static byte[] BuildQuicCryptoFrame(byte[] data)
    {
        byte[] lenEnc = EncodeQuicVarInt(data.Length, 0);
        byte[] frame = new byte[2 + lenEnc.Length + data.Length];
        frame[0] = 0x06;
        frame[1] = 0x00;
        Buffer.BlockCopy(lenEnc, 0, frame, 2, lenEnc.Length);
        Buffer.BlockCopy(data, 0, frame, 2 + lenEnc.Length, data.Length);
        return frame;
    }

    private static byte[] BuildQuicClientHello(string sni)
    {
        using var ext = new MemoryStream();
        byte[] sniBytes = Encoding.ASCII.GetBytes(sni);
        using (var sniBody = new MemoryStream())
        {
            WriteU16(sniBody, sniBytes.Length + 3);
            sniBody.WriteByte(0);
            WriteU16(sniBody, sniBytes.Length);
            sniBody.Write(sniBytes);
            WriteExt(ext, 0x0000, sniBody.ToArray());
        }

        WriteExt(ext, 0x000A, [0x00, 0x06, 0x00, 0x1D, 0x00, 0x17, 0x00, 0x18]);
        WriteExt(ext, 0x000D,
        [
            0x00, 0x10,
            0x04, 0x03, 0x08, 0x04, 0x04, 0x01, 0x05, 0x03,
            0x08, 0x05, 0x05, 0x01, 0x08, 0x06, 0x06, 0x01
        ]);
        WriteExt(ext, 0x0010, [0x00, 0x03, 0x02, (byte)'h', (byte)'3']);
        WriteExt(ext, 0x002B, [0x02, 0x03, 0x04]);
        WriteExt(ext, 0x002D, [0x01, 0x01]);

        byte[] share = new byte[32];
        RandomNumberGenerator.Fill(share);
        byte[] keyShareBody = new byte[38];
        BinaryPrimitives.WriteUInt16BigEndian(keyShareBody.AsSpan(0, 2), 36);
        BinaryPrimitives.WriteUInt16BigEndian(keyShareBody.AsSpan(2, 2), 0x001D);
        BinaryPrimitives.WriteUInt16BigEndian(keyShareBody.AsSpan(4, 2), 32);
        Buffer.BlockCopy(share, 0, keyShareBody, 6, 32);
        WriteExt(ext, 0x0033, keyShareBody);

        WriteExt(ext, 0x0039, BuildQuicTransportParams());

        byte[] extBytes = ext.ToArray();
        using var body = new MemoryStream();
        WriteU16(body, 0x0303);
        byte[] random = new byte[32];
        RandomNumberGenerator.Fill(random);
        body.Write(random);
        body.WriteByte(0);
        body.Write([0x00, 0x06, 0x13, 0x01, 0x13, 0x02, 0x13, 0x03]);
        body.Write([0x01, 0x00]);
        WriteU16(body, extBytes.Length);
        body.Write(extBytes);

        byte[] bodyBytes = body.ToArray();
        byte[] ch = new byte[4 + bodyBytes.Length];
        ch[0] = 0x01;
        ch[1] = (byte)(bodyBytes.Length >> 16);
        ch[2] = (byte)(bodyBytes.Length >> 8);
        ch[3] = (byte)bodyBytes.Length;
        Buffer.BlockCopy(bodyBytes, 0, ch, 4, bodyBytes.Length);
        return ch;
    }

    private static byte[] BuildQuicTransportParams()
    {
        using var ms = new MemoryStream();
        WriteTp(ms, 0x01, 30_000);
        WriteTp(ms, 0x03, 1472);
        WriteTp(ms, 0x04, 15_728_640);
        WriteTp(ms, 0x05, 6_291_456);
        WriteTp(ms, 0x06, 6_291_456);
        WriteTp(ms, 0x07, 6_291_456);
        WriteTp(ms, 0x08, 100);
        WriteTp(ms, 0x09, 103);
        ms.Write(EncodeQuicVarInt(0x0F, 0));
        ms.WriteByte(0);
        return ms.ToArray();
    }

    private static void WriteTp(MemoryStream ms, long id, long val)
    {
        byte[] idEnc = EncodeQuicVarInt(id, 0);
        byte[] valEnc = EncodeQuicVarInt(val, 0);
        byte[] lenEnc = EncodeQuicVarInt(valEnc.Length, 0);
        ms.Write(idEnc);
        ms.Write(lenEnc);
        ms.Write(valEnc);
    }

    private static void WriteExt(MemoryStream ms, int type, byte[] body)
    {
        WriteU16(ms, type);
        WriteU16(ms, body.Length);
        ms.Write(body);
    }

    private static void WriteU16(MemoryStream ms, int val)
    {
        ms.WriteByte((byte)(val >> 8));
        ms.WriteByte((byte)val);
    }

    private static byte[] EncodeQuicVarInt(long value, int forceLength)
    {
        int length = forceLength != 0
            ? forceLength
            : value < 0x40 ? 1 : value < 0x4000 ? 2 : value < 0x40000000 ? 4 : 8;
        int prefix = length switch { 1 => 0x00, 2 => 0x40, 4 => 0x80, _ => 0xC0 };
        byte[] output = new byte[length];
        for (int i = 0; i < length; i++)
        {
            output[i] = (byte)(value >> (8 * (length - 1 - i)));
        }
        output[0] |= (byte)prefix;
        return output;
    }

    private static byte[] BuildStunHeader(int bodyLength, byte[] txId)
    {
        byte[] header = new byte[20];
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(0, 2), 0x0001);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2, 2), (ushort)bodyLength);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4, 4), 0x2112A442u);
        Buffer.BlockCopy(txId, 0, header, 8, 12);
        return header;
    }

    private static void WriteStunAttribute(MemoryStream ms, ushort type, byte[] value)
    {
        Span<byte> hdr = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(hdr[..2], type);
        BinaryPrimitives.WriteUInt16BigEndian(hdr.Slice(2, 2), (ushort)value.Length);
        ms.Write(hdr);
        ms.Write(value);
        int pad = (4 - (value.Length % 4)) % 4;
        for (int i = 0; i < pad; i++)
        {
            ms.WriteByte(0);
        }
    }

    private static string RandomToken(int length)
    {
        const string alphabet = "abcdefghijklmnopqrstuvwxyz0123456789";
        char[] chars = new char[length];
        for (int i = 0; i < length; i++)
        {
            chars[i] = alphabet[Random.Shared.Next(alphabet.Length)];
        }
        return new string(chars);
    }

    private static uint[] BuildCrc32Table()
    {
        uint[] table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int j = 0; j < 8; j++)
            {
                c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            }
            table[i] = c;
        }
        return table;
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        for (int i = 0; i < data.Length; i++)
        {
            crc = Crc32Table[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
        }
        return ~crc;
    }
}

public static class SplitHelloHttp
{
    public static bool TrySplitClientHello(ReadOnlySpan<byte> data, out byte[] firstRecord, out byte[] secondRecord)
    {
        firstRecord = [];
        secondRecord = [];
        if (data.Length < 6 || data[0] != 0x16 || data[1] != 0x03)
        {
            return false;
        }

        int recordLength = (data[3] << 8) | data[4];
        if (data.Length < 5 + recordLength || recordLength < 2)
        {
            return false;
        }

        ReadOnlySpan<byte> payload = data.Slice(5, recordLength);
        ReadOnlySpan<byte> rest = data[(5 + recordLength)..];
        int sniOffset = FindSniOffset(payload);
        int cut = Math.Clamp(sniOffset >= 0 ? sniOffset + 2 : recordLength / 2, 1, recordLength - 1);

        firstRecord = new byte[5 + cut];
        firstRecord[0] = 0x16;
        firstRecord[1] = data[1];
        firstRecord[2] = data[2];
        firstRecord[3] = (byte)(cut >> 8);
        firstRecord[4] = (byte)cut;
        payload[..cut].CopyTo(firstRecord.AsSpan(5));

        int secondPayloadLen = recordLength - cut;
        secondRecord = new byte[5 + secondPayloadLen + rest.Length];
        secondRecord[0] = 0x16;
        secondRecord[1] = data[1];
        secondRecord[2] = data[2];
        secondRecord[3] = (byte)(secondPayloadLen >> 8);
        secondRecord[4] = (byte)secondPayloadLen;
        payload[cut..].CopyTo(secondRecord.AsSpan(5));
        if (rest.Length > 0)
        {
            rest.CopyTo(secondRecord.AsSpan(5 + secondPayloadLen));
        }

        return true;
    }

    public static HttpClient CreateSplitHttpClient(TimeSpan connectTimeout, TimeSpan totalTimeout)
    {
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = connectTimeout,
            ConnectCallback = async (context, cancellationToken) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp)
                {
                    NoDelay = true
                };
                try
                {
                    await socket.ConnectAsync(context.DnsEndPoint, cancellationToken).ConfigureAwait(false);
                    var netStream = new NetworkStream(socket, ownsSocket: true);
                    return new SplitHelloStream(netStream, socket);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };

        return new HttpClient(handler)
        {
            Timeout = totalTimeout
        };
    }

    private static int FindSniOffset(ReadOnlySpan<byte> hello)
    {
        try
        {
            if (hello.Length < 40 || hello[0] != 0x01)
            {
                return -1;
            }
            int p = 4 + 2 + 32;
            p += 1 + hello[p];
            p += 2 + ((hello[p] << 8) | hello[p + 1]);
            p += 1 + hello[p];
            int extLen = (hello[p] << 8) | hello[p + 1];
            int end = p + 2 + extLen;
            p += 2;
            while (p + 4 <= end && p + 4 <= hello.Length)
            {
                int type = (hello[p] << 8) | hello[p + 1];
                int len = (hello[p + 2] << 8) | hello[p + 3];
                if (type == 0x0000 && len >= 5)
                {
                    return p + 4 + 5;
                }
                p += 4 + len;
            }
        }
        catch
        {
        }
        return -1;
    }

    private sealed class SplitHelloStream : Stream
    {
        private readonly NetworkStream _inner;
        private readonly Socket _socket;
        private int _firstWrite = 1;

        public SplitHelloStream(NetworkStream inner, Socket socket)
        {
            _inner = inner;
            _socket = socket;
        }

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => _inner.CanWrite;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => _inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            _inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Interlocked.Exchange(ref _firstWrite, 0) == 1 &&
                TrySplitClientHello(buffer.AsSpan(offset, count), out byte[] first, out byte[] second))
            {
                _socket.NoDelay = true;
                _inner.Write(first, 0, first.Length);
                _inner.Flush();
                Thread.Sleep(20);
                _inner.Write(second, 0, second.Length);
                _inner.Flush();
                return;
            }
            _inner.Write(buffer, offset, count);
        }

        public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref _firstWrite, 0) == 1 &&
                TrySplitClientHello(buffer.AsSpan(offset, count), out byte[] first, out byte[] second))
            {
                _socket.NoDelay = true;
                await _inner.WriteAsync(first, cancellationToken).ConfigureAwait(false);
                await _inner.FlushAsync(cancellationToken).ConfigureAwait(false);
                await Task.Delay(20, cancellationToken).ConfigureAwait(false);
                await _inner.WriteAsync(second, cancellationToken).ConfigureAwait(false);
                await _inner.FlushAsync(cancellationToken).ConfigureAwait(false);
                return;
            }
            await _inner.WriteAsync(buffer.AsMemory(offset, count), cancellationToken).ConfigureAwait(false);
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _firstWrite, 0) == 1 &&
                TrySplitClientHello(buffer.Span, out byte[] first, out byte[] second))
            {
                _socket.NoDelay = true;
                await _inner.WriteAsync(first, cancellationToken).ConfigureAwait(false);
                await _inner.FlushAsync(cancellationToken).ConfigureAwait(false);
                await Task.Delay(20, cancellationToken).ConfigureAwait(false);
                await _inner.WriteAsync(second, cancellationToken).ConfigureAwait(false);
                await _inner.FlushAsync(cancellationToken).ConfigureAwait(false);
                return;
            }
            await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

public static class TelegramMtprotoProbe
{
    public const int Port = 443;
    private const byte AbridgedMarker = 0xEF;
    private const uint ReqPqMulti = 0xBE7E8EF1u;
    private const uint ResPq = 0x05162463u;

    public static readonly string[] DcAddresses =
    [
        "149.154.175.53",
        "149.154.167.51",
        "149.154.175.100",
        "149.154.167.91",
        "91.108.56.130"
    ];

    public static byte[] BuildReqPqPacket(long nowUnixMs)
    {
        byte[] packet = new byte[42];
        packet[0] = AbridgedMarker;
        packet[1] = 10;
        BinaryPrimitives.WriteInt64LittleEndian(packet.AsSpan(2, 8), 0L);
        long msgId = ((nowUnixMs / 1000L) << 32) | (((nowUnixMs % 1000L) * 4_000_000L) & 0xFFFFFFFCL);
        BinaryPrimitives.WriteInt64LittleEndian(packet.AsSpan(10, 8), msgId);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(18, 4), 20);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(22, 4), ReqPqMulti);
        RandomNumberGenerator.Fill(packet.AsSpan(26, 16));
        return packet;
    }

    public static bool IsResPq(ReadOnlySpan<byte> payload)
    {
        return payload.Length >= 24 && BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(20, 4)) == ResPq;
    }

    public static async Task<long> ProbeDcViaSocks5Async(int socksPort, string dcIp, int timeoutMs, CancellationToken token)
    {
        if (socksPort <= 0 || !IPAddress.TryParse(dcIp, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            return 0;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(Math.Max(500, timeoutMs));
        try
        {
            using var tcp = new TcpClient { NoDelay = true };
            await tcp.ConnectAsync(IPAddress.Loopback, socksPort, cts.Token).ConfigureAwait(false);
            var stream = tcp.GetStream();

            await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00 }, cts.Token).ConfigureAwait(false);
            byte[] authReply = new byte[2];
            await stream.ReadExactlyAsync(authReply, cts.Token).ConfigureAwait(false);
            if (authReply[0] != 0x05 || authReply[1] != 0x00)
            {
                return 0;
            }

            byte[] req = new byte[10];
            req[0] = 0x05;
            req[1] = 0x01;
            req[2] = 0x00;
            req[3] = 0x01;
            ip.TryWriteBytes(req.AsSpan(4, 4), out _);
            req[8] = (byte)(Port >> 8);
            req[9] = (byte)(Port & 0xFF);
            await stream.WriteAsync(req, cts.Token).ConfigureAwait(false);

            byte[] head = new byte[4];
            await stream.ReadExactlyAsync(head, cts.Token).ConfigureAwait(false);
            if (head[0] != 0x05 || head[1] != 0x00)
            {
                return 0;
            }

            int skip = head[3] switch
            {
                0x01 => 4,
                0x04 => 16,
                0x03 => await ReadByteAsync(stream, cts.Token).ConfigureAwait(false),
                _ => -1
            };
            if (skip < 0)
            {
                return 0;
            }
            byte[] tail = new byte[skip + 2];
            await stream.ReadExactlyAsync(tail, cts.Token).ConfigureAwait(false);

            var sw = Stopwatch.StartNew();
            byte[] probe = BuildReqPqPacket(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            await stream.WriteAsync(probe, cts.Token).ConfigureAwait(false);
            await stream.FlushAsync(cts.Token).ConfigureAwait(false);

            byte[] payload = await ReadAbridgedFrameAsync(stream, cts.Token).ConfigureAwait(false);
            sw.Stop();
            return IsResPq(payload) ? Math.Max(1, sw.ElapsedMilliseconds) : 0;
        }
        catch
        {
            return 0;
        }
    }

    public static async Task<long> ProbeAnyDcViaSocks5Async(int socksPort, int timeoutMs, CancellationToken token)
    {
        if (socksPort <= 0)
        {
            return 0;
        }

        using var raceCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        var tasks = new List<Task<long>>
        {
            ProbeDcViaSocks5Async(socksPort, DcAddresses[1], timeoutMs, raceCts.Token),
            ProbeDcViaSocks5Async(socksPort, DcAddresses[3], timeoutMs, raceCts.Token)
        };

        while (tasks.Count > 0)
        {
            var finished = await Task.WhenAny(tasks).ConfigureAwait(false);
            tasks.Remove(finished);
            long lat = await finished.ConfigureAwait(false);
            if (lat > 0)
            {
                try
                {
                    raceCts.Cancel();
                }
                catch
                {
                }
                return lat;
            }
        }
        return 0;
    }

    private static async Task<int> ReadByteAsync(NetworkStream stream, CancellationToken token)
    {
        byte[] b = new byte[1];
        await stream.ReadExactlyAsync(b, token).ConfigureAwait(false);
        return b[0];
    }

    private static async Task<byte[]> ReadAbridgedFrameAsync(NetworkStream stream, CancellationToken token)
    {
        int words = await ReadByteAsync(stream, token).ConfigureAwait(false);
        if (words == 0x7F)
        {
            byte[] len3 = new byte[3];
            await stream.ReadExactlyAsync(len3, token).ConfigureAwait(false);
            words = len3[0] | (len3[1] << 8) | (len3[2] << 16);
        }

        int byteLen = words * 4;
        if (byteLen <= 0 || byteLen > 65536)
        {
            throw new InvalidDataException("Invalid abridged frame length.");
        }

        byte[] payload = new byte[byteLen];
        await stream.ReadExactlyAsync(payload, token).ConfigureAwait(false);
        return payload;
    }
}

public sealed record WarpRouteEntry(
    string Endpoint,
    DisguiseKind Disguise,
    bool TelegramVerified,
    long OkAtMs,
    int Failures);

public sealed class WarpRouteBook
{
    public const int MaxRoutes = 6;
    public const int MaxFailures = 3;
    public const long RouteTtlMs = 7L * 24 * 3600 * 1000;
    public const long BadFamilyTtlMs = 24L * 3600 * 1000;

    private readonly List<WarpRouteEntry> _routes = [];
    private readonly Dictionary<string, long> _badFamilies = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<WarpRouteEntry> Routes => _routes;

    public static string FamilyOf(string endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return "unknown";
        }
        string s = endpoint.Trim();
        if (s.StartsWith('['))
        {
            return "v6";
        }
        int colon = s.LastIndexOf(':');
        string host = colon > 0 ? s[..colon] : s;
        string[] parts = host.Split('.');
        if (parts.Length == 4)
        {
            return $"{parts[0]}.{parts[1]}.{parts[2]}.";
        }
        return host.ToLowerInvariant();
    }

    public List<WarpRouteEntry> KnownGood(long nowMs)
    {
        return _routes
            .Where(r => nowMs - r.OkAtMs < RouteTtlMs)
            .OrderByDescending(r => r.TelegramVerified)
            .ThenBy(r => r.Failures)
            .ThenByDescending(r => r.OkAtMs)
            .ToList();
    }

    public void RecordSuccess(string endpoint, DisguiseKind disguise, bool telegramVerified, long nowMs)
    {
        _routes.RemoveAll(r =>
            string.Equals(r.Endpoint, endpoint, StringComparison.OrdinalIgnoreCase) && r.Disguise == disguise);
        _routes.Add(new WarpRouteEntry(endpoint, disguise, telegramVerified, nowMs, 0));

        string family = FamilyOf(endpoint);
        if (telegramVerified)
        {
            _badFamilies.Remove(family);
        }
        else
        {
            _badFamilies[family] = nowMs;
        }

        Trim(nowMs);
    }

    public void RecordFailure(string endpoint, DisguiseKind disguise)
    {
        int idx = _routes.FindIndex(r =>
            string.Equals(r.Endpoint, endpoint, StringComparison.OrdinalIgnoreCase) && r.Disguise == disguise);
        if (idx < 0)
        {
            return;
        }
        var current = _routes[idx];
        if (current.Failures + 1 >= MaxFailures)
        {
            _routes.RemoveAt(idx);
        }
        else
        {
            _routes[idx] = current with { Failures = current.Failures + 1 };
        }
    }

    public void MarkBadFamily(string endpoint, long nowMs)
    {
        _badFamilies[FamilyOf(endpoint)] = nowMs;
    }

    public bool IsBadFamily(string endpoint, long nowMs)
    {
        return _badFamilies.TryGetValue(FamilyOf(endpoint), out long atMs) &&
               (nowMs - atMs) >= 0 &&
               (nowMs - atMs) < BadFamilyTtlMs;
    }

    public List<(string Endpoint, DisguiseKind Disguise, long RttMs)> AttemptOrder(
        IEnumerable<(string Endpoint, DisguiseKind Disguise, long RttMs)> hits,
        long nowMs)
    {
        var perFamily = hits
            .GroupBy(h => FamilyOf(h.Endpoint), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(x => x.RttMs).First())
            .ToList();

        var fresh = perFamily
            .Where(h => !IsBadFamily(h.Endpoint, nowMs))
            .OrderBy(h => h.RttMs)
            .ToList();
        var bad = perFamily
            .Where(h => IsBadFamily(h.Endpoint, nowMs))
            .OrderBy(h => h.RttMs)
            .ToList();

        fresh.AddRange(bad);
        return fresh;
    }

    public string ToJson()
    {
        var dto = new RouteBookDto
        {
            Routes = _routes,
            BadFamilies = _badFamilies
        };
        return JsonSerializer.Serialize(dto);
    }

    public static WarpRouteBook FromJson(string? json)
    {
        var book = new WarpRouteBook();
        if (string.IsNullOrWhiteSpace(json))
        {
            return book;
        }
        try
        {
            var dto = JsonSerializer.Deserialize<RouteBookDto>(json);
            if (dto?.Routes != null)
            {
                book._routes.AddRange(dto.Routes.Where(r => !string.IsNullOrWhiteSpace(r.Endpoint)));
            }
            if (dto?.BadFamilies != null)
            {
                foreach (var kv in dto.BadFamilies)
                {
                    if (!string.IsNullOrWhiteSpace(kv.Key))
                    {
                        book._badFamilies[kv.Key] = kv.Value;
                    }
                }
            }
        }
        catch
        {
        }
        return book;
    }

    private void Trim(long nowMs)
    {
        _routes.RemoveAll(r => nowMs - r.OkAtMs >= RouteTtlMs);
        if (_routes.Count <= MaxRoutes)
        {
            return;
        }
        var keep = KnownGood(nowMs).Take(MaxRoutes).ToHashSet();
        _routes.RemoveAll(r => !keep.Contains(r));
    }

    private sealed class RouteBookDto
    {
        public List<WarpRouteEntry>? Routes { get; set; }
        public Dictionary<string, long>? BadFamilies { get; set; }
    }
}

public sealed class TunnelStallDetector
{
    private readonly long _windowMs;
    private readonly long _minTxBytes;
    private readonly int _maxConsecutiveProbeFailures;
    private readonly Queue<(long AtMs, long Rx, long Tx)> _samples = new();
    private long _lastRx;
    private long _lastTx;
    private int _consecutiveFailures;

    public TunnelStallDetector(long windowMs = 20_000, long minTxBytes = 4_096, int maxConsecutiveProbeFailures = 2)
    {
        _windowMs = windowMs;
        _minTxBytes = minTxBytes;
        _maxConsecutiveProbeFailures = Math.Max(1, maxConsecutiveProbeFailures);
    }

    public void Reset()
    {
        _samples.Clear();
        _lastRx = 0;
        _lastTx = 0;
        _consecutiveFailures = 0;
    }

    public bool RecordProbeResult(bool ok)
    {
        if (ok)
        {
            _consecutiveFailures = 0;
            return false;
        }
        _consecutiveFailures++;
        return _consecutiveFailures >= _maxConsecutiveProbeFailures;
    }

    public bool UpdateTraffic(long nowMs, long rxBytes, long txBytes)
    {
        if (_samples.Count > 0 && (rxBytes < _lastRx || txBytes < _lastTx))
        {
            _samples.Clear();
        }
        _samples.Enqueue((nowMs, rxBytes, txBytes));
        _lastRx = rxBytes;
        _lastTx = txBytes;

        while (_samples.Count > 1 && nowMs - _samples.Peek().AtMs > _windowMs)
        {
            _samples.Dequeue();
        }

        var oldest = _samples.Peek();
        if (nowMs - oldest.AtMs < (_windowMs * 3) / 4)
        {
            return false;
        }

        long sent = txBytes - oldest.Tx;
        long received = rxBytes - oldest.Rx;
        return sent >= _minTxBytes && received == 0;
    }
}

public static class WarpHandshakeScanner
{
    public static async Task<long> ProbeEndpointAsync(
        string ip,
        int port,
        byte[] privateKey,
        byte[] staticPublic,
        byte[] peerPublic,
        DisguiseKind disguise,
        int timeoutMs,
        CancellationToken token)
    {
        if (!IPAddress.TryParse(ip, out var addr))
        {
            return 0;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(Math.Max(400, timeoutMs + 250));
        try
        {
            using var udp = new UdpClient(addr.AddressFamily);
            udp.Connect(addr, port);

            byte[]? firstPacket = PacketDisguise.BuildFirstPacket(disguise);
            if (firstPacket != null)
            {
                await udp.SendAsync(firstPacket, firstPacket.Length).ConfigureAwait(false);
            }

            for (int i = 0; i < 3; i++)
            {
                byte[] junk = new byte[40 + Random.Shared.Next(57)];
                RandomNumberGenerator.Fill(junk);
                await udp.SendAsync(junk, junk.Length).ConfigureAwait(false);
            }

            uint senderIndex = (uint)RandomNumberGenerator.GetInt32(1, int.MaxValue);
            byte[] initiation = WarpCrypto.BuildWgInitiation(privateKey, staticPublic, peerPublic, senderIndex);

            var sw = Stopwatch.StartNew();
            await udp.SendAsync(initiation, initiation.Length).ConfigureAwait(false);

            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                long remaining = timeoutMs - sw.ElapsedMilliseconds;
                if (remaining <= 0)
                {
                    break;
                }
                var receiveTask = udp.ReceiveAsync(cts.Token).AsTask();
                var delayTask = Task.Delay((int)remaining, cts.Token);
                var completed = await Task.WhenAny(receiveTask, delayTask).ConfigureAwait(false);
                if (completed != receiveTask)
                {
                    break;
                }
                var res = await receiveTask.ConfigureAwait(false);
                if (WarpCrypto.IsWgReplyTo(res.Buffer, res.Buffer.Length, senderIndex))
                {
                    sw.Stop();
                    return Math.Max(1, sw.ElapsedMilliseconds);
                }
            }
        }
        catch
        {
        }
        return 0;
    }
}
