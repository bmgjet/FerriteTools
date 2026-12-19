using System.Buffers.Binary;
using System.IO.Compression;

namespace Ferrite.Core;

/// <summary>
/// Minimal PNG encoder (8-bit RGBA, non-interlaced) with no external dependencies:
/// zlib stream = 0x78 0x9C header + raw deflate scanlines + Adler-32 trailer;
/// chunks carry CRC-32. Used to write decoded FGTX textures out as viewable PNGs.
/// </summary>
public static class PngWriter
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFFu;
        foreach (byte b in data)
            c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    private static uint Adler32(ReadOnlySpan<byte> data)
    {
        uint s1 = 1, s2 = 0;
        foreach (byte b in data)
        {
            s1 = (s1 + b) % 65521;
            s2 = (s2 + s1) % 65521;
        }
        return (s2 << 16) | s1;
    }

    /// <summary>Encodes row-major RGBA8888 (stride = width*4) as a PNG file byte array.</summary>
    public static byte[] Encode(int width, int height, ReadOnlySpan<byte> rgba)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (rgba.Length < width * height * 4) throw new ArgumentException("rgba buffer too small");

        // scanlines with filter byte 0
        int rowBytes = width * 4;
        var raw = new byte[height * (rowBytes + 1)];
        for (int y = 0; y < height; y++)
        {
            int dst = y * (rowBytes + 1);
            raw[dst] = 0;
            rgba.Slice(y * rowBytes, rowBytes).CopyTo(raw.AsSpan(dst + 1, rowBytes));
        }

        using var ms = new MemoryStream();
        using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            ds.Write(raw);
        var deflated = ms.ToArray();

        var zlib = new byte[deflated.Length + 6];
        zlib[0] = 0x78; zlib[1] = 0x9C;
        deflated.CopyTo(zlib, 2);
        uint adler = Adler32(raw);
        zlib[^4] = (byte)(adler >> 24); zlib[^3] = (byte)(adler >> 16);
        zlib[^2] = (byte)(adler >> 8); zlib[^1] = (byte)adler;

        using var png = new MemoryStream();
        png.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        WriteChunk(png, "IHDR", width, height);
        WriteChunk(png, "IDAT", zlib);
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream s, string type, int width, int height)
    {
        byte[] data =
            type == "IHDR"
                ? Be(width).Concat(Be(height)).Concat(new byte[] { 8, 6, 0, 0, 0 }).ToArray()
                : [];
        WriteChunk(s, type, data);
    }

    private static void WriteChunk(Stream s, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(len, (uint)data.Length);
        s.Write(len);
        s.Write(System.Text.Encoding.ASCII.GetBytes(type));
        s.Write(data);
        Span<byte> crcBuf = stackalloc byte[4 + data.Length];
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(crcBuf);
        data.CopyTo(crcBuf[4..]);
        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(crcBuf));
        s.Write(crc);
    }

    private static byte[] Be(int v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(b, (uint)v);
        return b;
    }
}