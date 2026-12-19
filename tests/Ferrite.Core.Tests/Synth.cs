using System.Text;
using Ferrite.Core;

namespace Ferrite.Core.Tests;

/// <summary>Builders for synthetic Ferrite files used in round-trip tests.</summary>
internal static class Synth
{
    /// <summary>
    /// Builds a minimal but fully valid FPAK v6 pack:
    /// 2 assets, 1 hash entry, 2 store files, 3 names ("", "", "world"),
    /// directory sections FCKS (brotli-compressed 4096-byte pattern payload) and TEST (32 bytes),
    /// FPXT footer.
    /// </summary>
    public static byte[] BuildPack()
    {
        // FCKS section: 4096-byte pattern payload, brotli-compressed
        byte[] payload = new byte[4096];
        for (int i = 0; i < payload.Length; i++) payload[i] = (byte)(i & 0xFF);
        byte[] compressed;
        using (var ms = new MemoryStream())
        {
            using (var bs = new System.IO.Compression.BrotliStream(ms, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
                bs.Write(payload);
            compressed = ms.ToArray();
        }
        int fcksSize = 0x10 + compressed.Length;

        const int secAOff = 0x90, secACnt = 2;
        const int secBOff = 0x180, secBCnt = 1;
        const int secEOff = 0x190, secECnt = 2;
        const int secCOff = 0x1C8, secCCnt = 3;
        const int secDOff = 0x1D4;
        int fcksOff = 0x1E0;
        int testOff = fcksOff + fcksSize;
        const int testSize = 32;
        int dirOff = testOff + testSize;
        int total = dirOff + 2 * PackSection.EntrySize + 16; // 2 entries + dirOffset(8) + count(4) + FPXT(4)

        var data = new byte[total];
        PutTag(data, 0, "FPAK");
        Le.P16(data, 4, 6);
        Le.P16(data, 6, 1);
        Le.P32(data, 8, 0);
        Le.P32(data, 0xC, 0x90);
        Le.P64(data, 0x10, (ulong)total);
        Le.P64(data, 0x20, secAOff); Le.P64(data, 0x28, secACnt);
        Le.P64(data, 0x30, secBOff); Le.P64(data, 0x38, secBCnt);
        Le.P64(data, 0x40, secCOff); Le.P64(data, 0x48, secCCnt);
        Le.P64(data, 0x50, secDOff); Le.P64(data, 0x58, 10); // "helloworld"
        Le.P64(data, 0x80, secEOff); Le.P64(data, 0x88, secECnt);

        WriteAsset(data, secAOff, type: 1, nameIndex: 0, dataSize: 100, dataOffset: (ulong)fcksOff, seed: 1);
        WriteAsset(data, secAOff + 120, type: 12, nameIndex: 2, dataSize: 200, dataOffset: (ulong)testOff, seed: 2);

        Le.P64(data, secBOff, 0xABCD);
        Le.P64(data, secBOff + 8, 1);

        WriteStoreFile(data, secEOff, type: 1, fileIndex: 0, size: 144144, hash: 0x1234);
        WriteStoreFile(data, secEOff + 24, type: 12, fileIndex: 0, size: 5678, hash: 0x5678);
        // +8 byte zero trailer already zero

        Le.P32(data, secCOff, 0);
        Le.P32(data, secCOff + 4, 0);
        Le.P32(data, secCOff + 8, 5);

        Encoding.UTF8.GetBytes("helloworld").CopyTo(data, secDOff);

        // FCKS section: magic + version + declared uncompressed size + reserved + brotli stream
        PutTag(data, fcksOff, "FCKS");
        Le.P32(data, fcksOff + 4, 9);
        Le.P64(data, fcksOff + 8, (ulong)payload.Length);
        Le.P32(data, fcksOff + 0xC, 0);
        compressed.CopyTo(data, fcksOff + 0x10);

        for (int i = 0; i < testSize; i++) data[testOff + i] = (byte)(0xA0 + i);

        // directory: FCKS then TEST (ascending offset order)
        PutTag(data, dirOff, "FCKS");
        Le.P64(data, dirOff + 8, (ulong)fcksOff);
        Le.P64(data, dirOff + 16, (ulong)fcksSize);
        PutTag(data, dirOff + 24, "TEST");
        Le.P64(data, dirOff + 32, (ulong)testOff);
        Le.P64(data, dirOff + 40, (ulong)testSize);
        Le.P64(data, total - 16, (ulong)dirOff);
        Le.P32(data, total - 8, 2);
        PutTag(data, total - 4, "FPXT");
        return data;
    }

    internal static void PutTag(byte[] data, int off, string tag)
    {
        for (int i = 0; i < 4; i++) data[off + i] = (byte)tag[i];
    }

    public static void WriteAsset(byte[] data, int off, ushort type, uint nameIndex, ulong dataSize, ulong dataOffset, int seed)
    {
        Le.P64(data, off + 0x00, 0);
        Le.P64(data, off + 0x08, (ulong)seed);
        Le.P64(data, off + 0x10, 0);
        new Random(seed).NextBytes(data.AsSpan(off + 0x18, 64));
        Le.P64(data, off + 0x58, dataOffset);
        Le.P64(data, off + 0x60, dataSize);
        Le.P32(data, off + 0x68, type);
        Le.P32(data, off + 0x6C, nameIndex);
        Le.P64(data, off + 0x70, 0xFFFFFFFF);
    }

    public static void WriteStoreFile(byte[] data, int off, uint type, uint fileIndex, ulong size, ulong hash)
    {
        Le.P32(data, off, type);
        Le.P32(data, off + 4, fileIndex);
        Le.P64(data, off + 8, size);
        Le.P64(data, off + 16, hash);
    }

    /// <summary>Synthetic FACL audio container: 0x60 header + fake OggS payload (0x100 bytes).</summary>
    public static byte[] BuildAudioClip()
    {
        int total = 0x60 + 0x100;
        var data = new byte[total];
        PutTag(data, 0, "FACL");
        Le.P16(data, 4, 1);
        Le.P16(data, 6, 16);
        Le.P32(data, 8, 3);
        Le.P32(data, 0xC, 0x58);
        Le.P64(data, 0x10, (ulong)total);       // payloadSize == container size (real FACL chains stride on this)
        Le.P64(data, 0x18, 233530);            // sampleCount
        Le.P32(data, 0x20, 2);                 // channels
        Le.P32(data, 0x24, 44100);             // sampleRate
        Le.P32(data, 0x28, 0x00010102);        // flags
        Le.P32(data, 0x2C, 0x3F4CCCCC);        // volume 0.2
        Le.P32(data, 0x30, 2);
        Le.P32(data, 0x34, 44100);
        Le.P64(data, 0x38, 0x60);              // blob0Offset (container-relative in chains)
        Le.P64(data, 0x40, (ulong)(total - 0x60)); // f40
        Le.P64(data, 0x48, 0x800);             // blob2Offset
        Le.P64(data, 0x50, 0x100);             // f50
        Encoding.ASCII.GetBytes("OggS").CopyTo(data, 0x60);
        for (int i = 4; i < 0x100; i++) data[0x60 + i] = (byte)i;
        return data;
    }

    /// <summary>Synthetic FTXT text container with a small JSON payload.</summary>
    public static byte[] BuildText(string json)
    {
        int total = 0x40 + json.Length;
        var data = new byte[total];
        PutTag(data, 0, "FTXT");
        Le.P16(data, 4, 1);
        Le.P16(data, 6, 12);
        Le.P32(data, 8, 0);
        Le.P32(data, 0xC, 0x38);
        Le.P64(data, 0x10, (ulong)total);
        Le.P64(data, 0x18, 0x40);
        Le.P64(data, 0x20, (ulong)total);
        Le.P64(data, 0x28, 0);
        Le.P64(data, 0x30, 16);
        Encoding.UTF8.GetBytes(json).CopyTo(data.AsSpan(0x40));
        return data;
    }

    /// <summary>Synthetic FCAB v3 bundle: header 0xD8, 2 table entries, data at 0xE0 and 0xF0.</summary>
    public static byte[] BuildBundle()
    {
        int total = 0x120;
        var data = new byte[total];
        PutTag(data, 0, "FCAB");
        Le.P16(data, 4, 3);
        Le.P16(data, 6, 1); // Prefab
        Le.P32(data, 8, 0);
        Le.P32(data, 0xC, 0xD8);
        Le.P64(data, 0x10, 0x100);
        Le.P64(data, 0x18, 224);
        Le.P64(data, 0x20, 1);   Le.P64(data, 0x28, 0xE0);
        Le.P64(data, 0x30, 2);   Le.P64(data, 0x38, 0xF0);
        for (int i = 0; i < 16; i++) data[0xE0 + i] = (byte)(0x10 + i);
        for (int i = 0; i < total - 0xF0; i++) data[0xF0 + i] = (byte)(0x80 + i);
        return data;
    }

    /// <summary>
    /// Synthetic FGTX chain file: 2 texture containers (256x256 mips9 f08=13, 512x512 mips10 f08=17)
    /// + FBKT footer (hash 0xCAFEBABE12345678).
    /// </summary>
    public static byte[] BuildFgtxChain()
    {
        const int hdr = 0x90;
        int c0Size = hdr + 100;
        int c1Size = hdr + 200;
        int total = c0Size + c1Size + 16;
        var data = new byte[total];
        BuildFgtxContainer(data, 0, 256, 256, 9, 13, c0Size, 0);
        BuildFgtxContainer(data, c0Size, 512, 512, 10, 17, c1Size, 7);
        PutFooter(data, c0Size + c1Size, 0xCAFEBABE12345678);
        return data;
    }

    private static void BuildFgtxContainer(byte[] data, int off, uint w, uint h, uint mips, uint f08, long size, byte hashSeed)
    {
        PutTag(data, off, "FGTX");
        Le.P16(data, off + 4, 1);
        Le.P16(data, off + 6, 14);
        Le.P32(data, off + 8, f08);
        Le.P32(data, off + 0xC, 0x90);
        Le.P64(data, off + 0x10, (ulong)size);
        for (int i = 0; i < 16; i++) data[off + 0x18 + i] = (byte)(hashSeed * 16 + i);
        Le.P64(data, off + 0x28, 2_800_000);
        Le.P32(data, off + 0x30, w);
        Le.P32(data, off + 0x34, h);
        Le.P32(data, off + 0x38, mips);
        Le.P32(data, off + 0x3C, 7); // format code: 7 = DXT5/BC5 family (8 bpp)
        Le.P32(data, off + 0x54, (uint)(w * 2));
        Le.P32(data, off + 0x58, (uint)(h * 2));
        Le.P64(data, off + 0x60, 0x90);
        Le.P64(data, off + 0x68, mips);
        Le.P64(data, off + 0x70, 32);                              // meta
        Le.P64(data, off + 0x78, (ulong)(size - 0x90 - 32));       // pixel chain
        Le.P64(data, off + 0x80, (ulong)(size - 0x90));            // total = meta + pixel
    }

    /// <summary>
    /// Synthetic FMSH chain file: 2 mesh containers (expanded verts 789 → 263 tris f08=4,
    /// 12 → 4 tris f08=6) + FBKT footer (hash 0x1122334455667788).
    /// </summary>
    public static byte[] BuildFmshChain()
    {
        const int hdr = 0x98;
        int c0Size = hdr + 64;
        int c1Size = hdr + 32;
        int total = c0Size + c1Size + 16;
        var data = new byte[total];
        BuildFmshContainer(data, 0, 789, 4, c0Size);
        BuildFmshContainer(data, c0Size, 12, 6, c1Size);
        PutFooter(data, c0Size + c1Size, 0x1122334455667788);
        return data;
    }

    private static void BuildFmshContainer(byte[] data, int off, uint expanded, uint f08, long size)
    {
        PutTag(data, off, "FMSH");
        Le.P16(data, off + 4, 2);
        Le.P16(data, off + 6, 6);
        Le.P32(data, off + 8, f08);
        Le.P32(data, off + 0xC, 0x98);
        Le.P64(data, off + 0x10, (ulong)size);
        Le.P32(data, off + 0x18, expanded / 2);   // unique-verts-ish field
        Le.P32(data, off + 0x1C, expanded);
        Le.P64(data, off + 0x60, expanded);
        Le.P64(data, off + 0x68, (ulong)(expanded * 2));
        for (int i = 0; i < size - 0x98; i++) data[off + 0x98 + i] = (byte)(i & 0xFF);
    }

    /// <summary>Appends a 16-byte FBKT footer at <paramref name="off"/> in <paramref name="data"/>.</summary>
    public static void PutFooter(byte[] data, int off, ulong hash)
    {
        PutTag(data, off, "FBKT");
        Le.P32(data, off + 4, 0);
        Le.P64(data, off + 8, hash);
    }
}