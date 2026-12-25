namespace Beshkan.Services;

using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public static class QrCodeEncoder
{
    private readonly record struct VersionSpec(int Version, int TotalCodewords, int EcPerBlock, int NumBlocksG1, int DataCwG1, int NumBlocksG2, int DataCwG2, int[] Alignment);

    private static readonly VersionSpec[] LevelLSpecs =
    [
        new(1, 26, 7, 1, 19, 0, 0, []),
        new(2, 44, 10, 1, 34, 0, 0, [6, 18]),
        new(3, 70, 15, 1, 55, 0, 0, [6, 22]),
        new(4, 100, 20, 1, 80, 0, 0, [6, 26]),
        new(5, 134, 26, 1, 108, 0, 0, [6, 30]),
        new(6, 172, 18, 2, 68, 0, 0, [6, 34]),
        new(7, 196, 20, 2, 78, 0, 0, [6, 22, 38]),
        new(8, 242, 24, 2, 97, 0, 0, [6, 24, 42]),
        new(9, 292, 30, 2, 116, 0, 0, [6, 26, 46]),
        new(10, 346, 18, 2, 68, 2, 69, [6, 28, 50]),
        new(11, 404, 20, 4, 81, 0, 0, [6, 30, 54]),
        new(12, 466, 24, 2, 92, 2, 93, [6, 32, 58]),
        new(13, 532, 26, 4, 107, 0, 0, [6, 34, 62]),
        new(14, 581, 30, 3, 115, 1, 116, [6, 26, 46, 66]),
        new(15, 655, 22, 5, 87, 1, 88, [6, 26, 48, 70]),
        new(16, 733, 24, 5, 98, 1, 99, [6, 26, 50, 74]),
        new(17, 815, 28, 1, 107, 5, 108, [6, 30, 54, 78]),
        new(18, 901, 30, 5, 120, 1, 121, [6, 30, 56, 82]),
        new(19, 991, 28, 3, 113, 4, 114, [6, 30, 58, 86]),
        new(20, 1085, 28, 3, 107, 5, 108, [6, 34, 62, 90]),
        new(21, 1156, 28, 4, 116, 4, 117, [6, 28, 50, 72, 94]),
        new(22, 1258, 28, 2, 111, 7, 112, [6, 26, 50, 74, 98]),
        new(23, 1364, 30, 4, 121, 5, 122, [6, 30, 54, 78, 102]),
        new(24, 1474, 30, 6, 117, 4, 118, [6, 28, 54, 80, 106]),
        new(25, 1588, 26, 8, 106, 4, 107, [6, 32, 58, 84, 110]),
        new(26, 1706, 28, 10, 114, 2, 115, [6, 30, 58, 86, 114]),
        new(27, 1828, 30, 8, 122, 4, 123, [6, 34, 62, 90, 118]),
        new(28, 1921, 30, 3, 117, 10, 118, [6, 26, 50, 74, 98, 122]),
        new(29, 2051, 30, 7, 116, 7, 117, [6, 30, 54, 78, 102, 126]),
        new(30, 2185, 30, 5, 115, 10, 116, [6, 26, 52, 78, 104, 130]),
        new(31, 2323, 30, 13, 115, 3, 116, [6, 30, 56, 82, 108, 134]),
        new(32, 2465, 30, 17, 115, 0, 0, [6, 34, 60, 86, 112, 138]),
        new(33, 2611, 30, 17, 115, 1, 116, [6, 30, 58, 86, 114, 142]),
        new(34, 2761, 30, 13, 115, 6, 116, [6, 34, 62, 90, 118, 146]),
        new(35, 2876, 30, 12, 121, 7, 122, [6, 30, 54, 78, 102, 126, 150]),
        new(36, 3034, 30, 6, 121, 14, 122, [6, 24, 50, 76, 102, 128, 154]),
        new(37, 3196, 30, 17, 122, 4, 123, [6, 28, 54, 80, 106, 132, 158]),
        new(38, 3362, 30, 4, 122, 18, 123, [6, 32, 58, 84, 110, 136, 162]),
        new(39, 3532, 30, 20, 117, 4, 118, [6, 26, 54, 82, 110, 138, 166]),
        new(40, 3706, 30, 19, 118, 6, 119, [6, 30, 58, 86, 114, 142, 170])
    ];

    public static bool[,] Encode(string text)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        VersionSpec? chosen = null;
        foreach (var spec in LevelLSpecs)
        {
            int dataCap = spec.NumBlocksG1 * spec.DataCwG1 + spec.NumBlocksG2 * spec.DataCwG2;
            int headerBits = 4 + (spec.Version <= 9 ? 8 : 16);
            int maxBytes = (dataCap * 8 - headerBits) / 8;
            if (utf8.Length <= maxBytes)
            {
                chosen = spec;
                break;
            }
        }
        if (chosen == null)
        {
            throw new InvalidOperationException("QR payload exceeds version 40 capacity.");
        }

        var v = chosen.Value;
        byte[] dataCw = BuildDataCodewords(utf8, v);
        byte[] fullCw = InterleaveWithEcc(dataCw, v);

        int size = 17 + 4 * v.Version;
        bool[,] modules = new bool[size, size];
        bool[,] isFunc = new bool[size, size];

        DrawFunctionPatterns(modules, isFunc, v, size);
        PlaceDataBits(modules, isFunc, fullCw, size);

        int bestMask = 0;
        int bestPenalty = int.MaxValue;
        bool[,] bestMatrix = modules;
        for (int mask = 0; mask < 8; mask++)
        {
            bool[,] candidate = (bool[,])modules.Clone();
            ApplyMask(candidate, isFunc, mask, size);
            DrawFormatBits(candidate, mask, size);
            int penalty = ComputePenalty(candidate, size);
            if (penalty < bestPenalty)
            {
                bestPenalty = penalty;
                bestMask = mask;
                bestMatrix = candidate;
            }
        }

        _ = bestMask;
        return bestMatrix;
    }

    public static BitmapSource RenderBitmap(string text, int scale = 6, int quietZone = 3)
    {
        bool[,] matrix = Encode(text);
        int n = matrix.GetLength(0);
        int total = (n + quietZone * 2) * scale;
        int stride = total * 4;
        byte[] pixels = new byte[stride * total];

        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 255;
            pixels[i + 1] = 255;
            pixels[i + 2] = 255;
            pixels[i + 3] = 255;
        }

        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                if (!matrix[y, x])
                {
                    continue;
                }
                int py0 = (y + quietZone) * scale;
                int px0 = (x + quietZone) * scale;
                for (int dy = 0; dy < scale; dy++)
                {
                    int rowOff = (py0 + dy) * stride;
                    for (int dx = 0; dx < scale; dx++)
                    {
                        int off = rowOff + (px0 + dx) * 4;
                        pixels[off] = 0;
                        pixels[off + 1] = 0;
                        pixels[off + 2] = 0;
                        pixels[off + 3] = 255;
                    }
                }
            }
        }

        var bmp = BitmapSource.Create(total, total, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        bmp.Freeze();
        return bmp;
    }

    private static byte[] BuildDataCodewords(byte[] data, VersionSpec v)
    {
        int capBytes = v.NumBlocksG1 * v.DataCwG1 + v.NumBlocksG2 * v.DataCwG2;
        int capBits = capBytes * 8;
        var bits = new List<bool>(capBits);

        void AppendBits(int value, int length)
        {
            for (int i = length - 1; i >= 0; i--)
            {
                bits.Add(((value >> i) & 1) != 0);
            }
        }

        AppendBits(0b0100, 4);
        AppendBits(data.Length, v.Version <= 9 ? 8 : 16);
        foreach (byte b in data)
        {
            AppendBits(b, 8);
        }

        int terminator = Math.Min(4, capBits - bits.Count);
        AppendBits(0, terminator);
        while (bits.Count % 8 != 0)
        {
            bits.Add(false);
        }

        byte[] outBytes = new byte[capBytes];
        int byteCount = bits.Count / 8;
        for (int i = 0; i < byteCount; i++)
        {
            int val = 0;
            for (int b = 0; b < 8; b++)
            {
                val = (val << 1) | (bits[i * 8 + b] ? 1 : 0);
            }
            outBytes[i] = (byte)val;
        }

        byte pad = 0xEC;
        for (int i = byteCount; i < capBytes; i++)
        {
            outBytes[i] = pad;
            pad = pad == 0xEC ? (byte)0x11 : (byte)0xEC;
        }
        return outBytes;
    }

    private static byte[] InterleaveWithEcc(byte[] dataCw, VersionSpec v)
    {
        int totalBlocks = v.NumBlocksG1 + v.NumBlocksG2;
        byte[][] dataBlocks = new byte[totalBlocks][];
        byte[][] ecBlocks = new byte[totalBlocks][];
        byte[] generator = RsComputeDivisor(v.EcPerBlock);

        int offset = 0;
        int maxDataLen = 0;
        for (int i = 0; i < totalBlocks; i++)
        {
            int len = i < v.NumBlocksG1 ? v.DataCwG1 : v.DataCwG2;
            dataBlocks[i] = new byte[len];
            Array.Copy(dataCw, offset, dataBlocks[i], 0, len);
            offset += len;
            if (len > maxDataLen)
            {
                maxDataLen = len;
            }
            ecBlocks[i] = RsComputeRemainder(dataBlocks[i], generator);
        }

        byte[] result = new byte[v.TotalCodewords];
        int pos = 0;
        for (int i = 0; i < maxDataLen; i++)
        {
            for (int b = 0; b < totalBlocks; b++)
            {
                if (i < dataBlocks[b].Length)
                {
                    result[pos++] = dataBlocks[b][i];
                }
            }
        }
        for (int i = 0; i < v.EcPerBlock; i++)
        {
            for (int b = 0; b < totalBlocks; b++)
            {
                result[pos++] = ecBlocks[b][i];
            }
        }
        return result;
    }

    private static byte[] RsComputeDivisor(int degree)
    {
        byte[] result = new byte[degree];
        result[degree - 1] = 1;
        int root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                result[j] = (byte)GfMul(result[j], root);
                if (j + 1 < degree)
                {
                    result[j] ^= result[j + 1];
                }
            }
            root = GfMul(root, 0x02);
        }
        return result;
    }

    private static byte[] RsComputeRemainder(byte[] data, byte[] divisor)
    {
        byte[] rem = new byte[divisor.Length];
        foreach (byte b in data)
        {
            int factor = b ^ rem[0];
            Array.Copy(rem, 1, rem, 0, rem.Length - 1);
            rem[^1] = 0;
            for (int i = 0; i < rem.Length; i++)
            {
                rem[i] ^= (byte)GfMul(divisor[i], factor);
            }
        }
        return rem;
    }

    private static int GfMul(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return z;
    }

    private static void SetFunc(bool[,] m, bool[,] isFunc, int x, int y, bool dark, int size)
    {
        if (x < 0 || y < 0 || x >= size || y >= size)
        {
            return;
        }
        m[y, x] = dark;
        isFunc[y, x] = true;
    }

    private static void DrawFunctionPatterns(bool[,] m, bool[,] isFunc, VersionSpec v, int size)
    {
        for (int i = 0; i < size; i++)
        {
            SetFunc(m, isFunc, 6, i, i % 2 == 0, size);
            SetFunc(m, isFunc, i, 6, i % 2 == 0, size);
        }

        DrawFinderPattern(m, isFunc, 3, 3, size);
        DrawFinderPattern(m, isFunc, size - 4, 3, size);
        DrawFinderPattern(m, isFunc, 3, size - 4, size);

        int[] pos = v.Alignment;
        for (int i = 0; i < pos.Length; i++)
        {
            for (int j = 0; j < pos.Length; j++)
            {
                if (!((i == 0 && j == 0) || (i == 0 && j == pos.Length - 1) || (i == pos.Length - 1 && j == 0)))
                {
                    DrawAlignmentPattern(m, isFunc, pos[i], pos[j], size);
                }
            }
        }

        ReserveFormatBits(m, isFunc, size);

        if (v.Version >= 7)
        {
            DrawVersionBits(m, isFunc, v.Version, size);
        }
    }

    private static void DrawFinderPattern(bool[,] m, bool[,] isFunc, int cx, int cy, int size)
    {
        for (int dy = -4; dy <= 4; dy++)
        {
            for (int dx = -4; dx <= 4; dx++)
            {
                int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                bool dark = dist != 2 && dist != 4;
                SetFunc(m, isFunc, cx + dx, cy + dy, dark, size);
            }
        }
    }

    private static void DrawAlignmentPattern(bool[,] m, bool[,] isFunc, int cx, int cy, int size)
    {
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                SetFunc(m, isFunc, cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1, size);
            }
        }
    }

    private static void ReserveFormatBits(bool[,] m, bool[,] isFunc, int size)
    {
        for (int i = 0; i <= 5; i++) SetFunc(m, isFunc, 8, i, false, size);
        SetFunc(m, isFunc, 8, 7, false, size);
        SetFunc(m, isFunc, 8, 8, false, size);
        SetFunc(m, isFunc, 7, 8, false, size);
        for (int i = 9; i < 15; i++) SetFunc(m, isFunc, 14 - i, 8, false, size);

        for (int i = 0; i < 8; i++) SetFunc(m, isFunc, size - 1 - i, 8, false, size);
        for (int i = 8; i < 15; i++) SetFunc(m, isFunc, 8, size - 15 + i, false, size);
        SetFunc(m, isFunc, 8, size - 8, true, size);
    }

    private static void DrawVersionBits(bool[,] m, bool[,] isFunc, int version, int size)
    {
        int rem = version;
        for (int i = 0; i < 12; i++)
        {
            rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
        }
        int bits = (version << 12) | rem;
        for (int i = 0; i < 18; i++)
        {
            bool dark = ((bits >> i) & 1) != 0;
            int a = size - 11 + i % 3;
            int b = i / 3;
            SetFunc(m, isFunc, a, b, dark, size);
            SetFunc(m, isFunc, b, a, dark, size);
        }
    }

    private static void DrawFormatBits(bool[,] m, int mask, int size)
    {
        int data = (1 << 3) | mask;
        int rem = data;
        for (int i = 0; i < 10; i++)
        {
            rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        }
        int bits = ((data << 10) | rem) ^ 0x5412;

        for (int i = 0; i <= 5; i++) m[i, 8] = ((bits >> i) & 1) != 0;
        m[7, 8] = ((bits >> 6) & 1) != 0;
        m[8, 8] = ((bits >> 7) & 1) != 0;
        m[8, 7] = ((bits >> 8) & 1) != 0;
        for (int i = 9; i < 15; i++) m[8, 14 - i] = ((bits >> i) & 1) != 0;

        for (int i = 0; i < 8; i++) m[8, size - 1 - i] = ((bits >> i) & 1) != 0;
        for (int i = 8; i < 15; i++) m[size - 15 + i, 8] = ((bits >> i) & 1) != 0;
        m[size - 8, 8] = true;
    }

    private static void PlaceDataBits(bool[,] m, bool[,] isFunc, byte[] data, int size)
    {
        int bitIdx = 0;
        int totalBits = data.Length * 8;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6)
            {
                right = 5;
            }
            for (int vert = 0; vert < size; vert++)
            {
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j;
                    bool upward = ((right + 1) & 2) == 0;
                    int y = upward ? size - 1 - vert : vert;
                    if (!isFunc[y, x] && bitIdx < totalBits)
                    {
                        m[y, x] = ((data[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                        bitIdx++;
                    }
                }
            }
        }
    }

    private static void ApplyMask(bool[,] m, bool[,] isFunc, int mask, int size)
    {
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (isFunc[y, x])
                {
                    continue;
                }
                bool invert = mask switch
                {
                    0 => (x + y) % 2 == 0,
                    1 => y % 2 == 0,
                    2 => x % 3 == 0,
                    3 => (x + y) % 3 == 0,
                    4 => (x / 3 + y / 2) % 2 == 0,
                    5 => x * y % 2 + x * y % 3 == 0,
                    6 => (x * y % 2 + x * y % 3) % 2 == 0,
                    7 => ((x + y) % 2 + x * y % 3) % 2 == 0,
                    _ => false
                };
                if (invert)
                {
                    m[y, x] = !m[y, x];
                }
            }
        }
    }

    private static int ComputePenalty(bool[,] m, int size)
    {
        int penalty = 0;
        for (int y = 0; y < size; y++)
        {
            bool runColor = false;
            int runLen = 0;
            for (int x = 0; x < size; x++)
            {
                if (m[y, x] == runColor)
                {
                    runLen++;
                    if (runLen == 5) penalty += 3;
                    else if (runLen > 5) penalty += 1;
                }
                else
                {
                    runColor = m[y, x];
                    runLen = 1;
                }
            }
        }
        for (int x = 0; x < size; x++)
        {
            bool runColor = false;
            int runLen = 0;
            for (int y = 0; y < size; y++)
            {
                if (m[y, x] == runColor)
                {
                    runLen++;
                    if (runLen == 5) penalty += 3;
                    else if (runLen > 5) penalty += 1;
                }
                else
                {
                    runColor = m[y, x];
                    runLen = 1;
                }
            }
        }
        for (int y = 0; y < size - 1; y++)
        {
            for (int x = 0; x < size - 1; x++)
            {
                bool c = m[y, x];
                if (c == m[y, x + 1] && c == m[y + 1, x] && c == m[y + 1, x + 1])
                {
                    penalty += 3;
                }
            }
        }
        int darkCount = 0;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (m[y, x]) darkCount++;
            }
        }
        int total = size * size;
        int k = Math.Abs(darkCount * 20 - total * 10) / total;
        penalty += Math.Max(0, k - 1) * 10;
        return penalty;
    }
}
