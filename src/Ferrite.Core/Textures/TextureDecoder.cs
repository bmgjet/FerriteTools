namespace Ferrite.Core;

/// <summary>
/// Decodes FGTX (GpuTexture) container pixel data to RGBA8888.
/// Codec map (u32@0x3C low byte, verified by decoding real mip0 data to PNG):
/// 1 = BC1/DXT1 (4bpp RGB), 4 = BC4 (4bpp single channel; grayscale output),
/// 5 = BC5 (8bpp two channel), 8 = RGBA32 (RGBA byte order), f08=384 → RGB24.
/// Code 7 = BC7 is identified but not decoded here (raw payload only).
/// <b>The pixel region is end-anchored</b>: pixelStart = containerEnd − PixelDataSize.
/// <para>
/// Palette/tables follow the standard DXT1/DXT4/DXT5 spec: opaque mode C2 = (C0+C1)/2,
/// C3 = (C0+2·C1)/3; alpha mode C2 = (C0+2·C1)/3, C3 = (C0+C1)/3 with alpha 0; BC4/BC5 use
/// the /7 and /5 3-bit index tables. NOTE: the python `texture2ddecoder` reference's
/// decode_bc1/bc4/bc5 are NOT spec-conformant (BGRA byte order, thirds-based opaque
/// palette, opaque-black alpha mode) — it was used only for codec identification and
/// visual plausibility, never as byte-exact ground truth.
/// </para>
/// </summary>
public static class TextureDecoder
{
    /// <summary>Codecs this decoder can turn into RGBA8888.</summary>
    public static bool CanDecode(string codec) =>
        codec is "BC1/DXT1" or "BC4" or "BC5" or "BC7" or "RGBA32" or "RGB24";

    /// <summary>
    /// Inflates an FTEX (Texture) container's zlib-compressed source payload.
    /// FTEX layout (verified from the client validator @0x2E5FA2F and parser @0x2E5FB00):
    /// header 0x58 with packed (w,h) u32 pair @0x18, u32@0x20 == 4 (bytes per pixel),
    /// u8@0x2A compression flag (0 = raw, 1 = zlib, other = other codec), u64@0x30 == w*h*4,
    /// u64@0x38 zlib stream offset (8-aligned), u64@0x40 compressed size, u64@0x48/u64@0x50
    /// = ASCII texture NAME string offset/size inside the container (e.g. "SplatTexture1" —
    /// the asset's leaf name, usable for asset→container mapping); 8 zero bytes after the
    /// header, then the stream, then padding, then the name.
    /// The inflated stream is h rows of (w*4 pixel bytes + 1 trailing byte); pixels are
    /// RGBX8888. The trailing byte is 0 for ~97.5% of rows; rare non-zero values (1/2/254/255)
    /// are unexplained — they are NOT row filters (3/4 near-absent; unfiltering 1..4 introduced
    /// banding). Rows are taken raw; the trailing byte is skipped. Verified against the client
    /// parser @0x2E5FB00 (row stride w*4+1) and by decoding real assets to coherent textures.
    /// </summary>
    public static byte[]? InflateFtex(FblkFile file, FblkContainer c, out uint width, out uint height)
    {
        width = height = 0;
        if (c.Magic != "FTEX") return null;
        long hdr = c.HeaderSize;
        if (hdr < 0x58) return null;
        uint w = Le.U32(file.Raw.Span, (int)c.Offset + 0x18);
        uint h = Le.U32(file.Raw.Span, (int)c.Offset + 0x1C);
        long zOff = (long)Le.U64(file.Raw.Span, (int)c.Offset + 0x38);
        long compSize = (long)Le.U64(file.Raw.Span, (int)c.Offset + 0x40);
        long rgbaSize = (long)Le.U64(file.Raw.Span, (int)c.Offset + 0x30);
        if (w == 0 || h == 0 || zOff < hdr || compSize <= 0) return null;
        long abs = c.Offset + zOff;
        if (abs + compSize > file.Raw.Length) return null;
        if (rgbaSize != (long)w * h * 4) return null;
        width = w; height = h;

        using var src = new MemoryStream(file.Raw.Span.Slice((int)abs, (int)compSize).ToArray());
        using var zs = new System.IO.Compression.ZLibStream(src, System.IO.Compression.CompressionMode.Decompress);
        using var ms = new MemoryStream();
        zs.CopyTo(ms);
        byte[] all = ms.ToArray();

        int px = (int)(w * 4);
        byte[] outBuf = new byte[px * (int)h];
        if (all.Length == (long)h * (px + 1))
        {
            // rows: [w*4 pixel bytes (RGBX)][1 trailing byte]. The trailing byte is 0 for
            // ~97.5% of rows; rare non-zero values (1/2/254/255 observed) are UNEXPLAINED —
            // they are NOT row filters (values 3/4 are near-absent, and applying PNG-style
            // unfilter for 1..4 introduced banding artifacts). Rows are taken raw; the
            // trailing byte is skipped.
            for (int y = 0; y < h; y++)
                Array.Copy(all, y * (px + 1), outBuf, y * px, px);
            return outBuf;
        }
        if (all.Length == (long)w * h * 4) return all; // flat, unfiltered
        return null;
    }

    /// <summary>Reads the FTEX container's embedded ASCII texture name (u64@0x48 offset, u64@0x50 size).</summary>
    public static string? FtexName(FblkFile file, FblkContainer c)
    {
        if (c.Magic != "FTEX") return null;
        long off = (long)Le.U64(file.Raw.Span, (int)c.Offset + 0x48);
        long size = (long)Le.U64(file.Raw.Span, (int)c.Offset + 0x50);
        if (off <= 0 || size <= 0 || off + size > c.Size || off + size > file.Raw.Length) return null;
        var span = file.Raw.Span.Slice((int)(c.Offset + off), (int)size);
        var s = System.Text.Encoding.ASCII.GetString(span);
        return s.All(ch => ch >= 32 && ch < 127) ? s : null;
    }

    /// <summary>True when the FVCL (VideoClip) payload carries an EBML/WebM stream at payload+8.</summary>
    public static bool IsFvclWebm(ReadOnlySpan<byte> containerBytes, long headerSize)
    {
        int off = (int)headerSize + 8;
        return containerBytes.Length >= off + 4 &&
               containerBytes[off] == 0x1A && containerBytes[off + 1] == 0x45 &&
               containerBytes[off + 2] == 0xDF && containerBytes[off + 3] == 0xA3;
    }

    /// <summary>Byte size of the mip0 block data for a codec.</summary>
    public static long Mip0Size(string codec, uint w, uint h)
    {
        long bx = (w + 3) / 4, by = (h + 3) / 4;
        return codec switch
        {
            "BC1/DXT1" or "BC4" => bx * by * 8,
            "BC5" or "BC7" => bx * by * 16,
            "RGBA32" => (long)w * h * 4,
            "RGB24" => (long)w * h * 3,
            _ => 0,
        };
    }

    /// <summary>Decodes mip0 of a GpuTexture container to row-major RGBA8888, or null when undecodable.</summary>
    public static byte[]? DecodeMip0(FblkFile file, GpuTextureView t)
    {
        if (!CanDecode(t.Codec)) return null;
        long pixelStart = t.Offset + (long)t.PayloadSize - (long)t.PixelDataSize; // end-anchored
        long m0 = Mip0Size(t.Codec, t.Width, t.Height);
        if (pixelStart < 0 || m0 <= 0 || pixelStart + m0 > file.Raw.Length) return null;
        ReadOnlySpan<byte> src = file.Raw.Span.Slice((int)pixelStart, (int)m0);

        int w = (int)t.Width, h = (int)t.Height;
        var rgba = new byte[w * h * 4];
        switch (t.Codec)
        {
            case "RGBA32":
                src.Slice(0, w * h * 4).CopyTo(rgba);
                return rgba;
            case "RGB24":
                for (int i = 0; i < w * h; i++)
                {
                    rgba[i * 4] = src[i * 3];
                    rgba[i * 4 + 1] = src[i * 3 + 1];
                    rgba[i * 4 + 2] = src[i * 3 + 2];
                    rgba[i * 4 + 3] = 255;
                }
                return rgba;
            case "BC1/DXT1":
                DecodeBc1(src, w, h, rgba, false);
                return rgba;
            case "BC4":
                DecodeBc4(src, w, h, rgba);
                return rgba;
            case "BC5":
                DecodeBc5(src, w, h, rgba);
                return rgba;
            case "BC7":
                return GpuTexturePixels.Decode(src, w, h, GpuPixelFormat.Bc7);
        }
        return null;
    }

    private static void Expand565(ushort v, out int r, out int g, out int b)
    {
        int r5 = (v >> 11) & 0x1F, g6 = (v >> 5) & 0x3F, b5 = v & 0x1F;
        r = (r5 << 3) | (r5 >> 2);
        g = (g6 << 2) | (g6 >> 4);
        b = (b5 << 3) | (b5 >> 2);
    }

    private static void DecodeBc1(ReadOnlySpan<byte> src, int w, int h, byte[] rgba, bool grayscale)
    {
        int bxN = (w + 3) / 4, byN = (h + 3) / 4;
        for (int by = 0; by < byN; by++)
            for (int bx = 0; bx < bxN; bx++)
            {
                int boff = (by * bxN + bx) * 8;
                ushort c0 = Le.U16(src, boff), c1 = Le.U16(src, boff + 2);
                uint bm = Le.U32(src, boff + 4);
                Expand565(c0, out int r0, out int g0, out int b0);
                Expand565(c1, out int r1, out int g1, out int b1);
                int r2, g2, b2, r3, g3, b3, a3;
                if (c0 > c1) // opaque 4-color mode
                {
                    r2 = (r0 + r1) / 2; g2 = (g0 + g1) / 2; b2 = (b0 + b1) / 2;
                    r3 = (r0 + 2 * r1) / 3; g3 = (g0 + 2 * g1) / 3; b3 = (b0 + 2 * b1) / 3;
                    a3 = 255;
                }
                else // punch-through alpha mode
                {
                    r2 = (r0 + 2 * r1) / 3; g2 = (g0 + 2 * g1) / 3; b2 = (b0 + 2 * b1) / 3;
                    r3 = (r0 + r1) / 3; g3 = (g0 + g1) / 3; b3 = (b0 + b1) / 3;
                    a3 = 0;
                }
                for (int t = 0; t < 16; t++)
                {
                    int x = bx * 4 + (t & 3), y = by * 4 + (t >> 2);
                    if (x >= w || y >= h) continue;
                    int idx = (int)((bm >> (2 * t)) & 3);
                    int r, g, b, a;
                    switch (idx)
                    {
                        case 0: r = r0; g = g0; b = b0; a = 255; break;
                        case 1: r = r1; g = g1; b = b1; a = 255; break;
                        case 2: r = r2; g = g2; b = b2; a = 255; break;
                        default: r = r3; g = g3; b = b3; a = a3; break;
                    }
                    if (grayscale) { g = r; b = r; }
                    int o = (y * w + x) * 4;
                    rgba[o] = (byte)r; rgba[o + 1] = (byte)g; rgba[o + 2] = (byte)b; rgba[o + 3] = (byte)a;
                }
            }
    }

    /// <summary>BC4/DXT4 single-channel decode (same 3-bit index tables as DXT5 alpha).</summary>
    private static void DecodeBc4(ReadOnlySpan<byte> src, int w, int h, byte[] rgba)
    {
        int bxN = (w + 3) / 4, byN = (h + 3) / 4;
        for (int by = 0; by < byN; by++)
            for (int bx = 0; bx < bxN; bx++)
            {
                int boff = (by * bxN + bx) * 8;
                int c0 = src[boff], c1 = src[boff + 1];
                ulong sel = Le.U32(src, boff + 2) | ((ulong)Le.U16(src, boff + 6) << 32); // 6 bytes of 3-bit indices
                int[] table = AlphaTable(c0, c1);
                for (int t = 0; t < 16; t++)
                {
                    int x = bx * 4 + (t & 3), y = by * 4 + (t >> 2);
                    if (x >= w || y >= h) continue;
                    int v = table[(int)((sel >> (3 * t)) & 7)];
                    int o = (y * w + x) * 4;
                    rgba[o] = (byte)v; rgba[o + 1] = (byte)v; rgba[o + 2] = (byte)v; rgba[o + 3] = 255;
                }
            }
    }

    /// <summary>BC5 two-channel decode: R block then G block (each BC4-style).</summary>
    private static void DecodeBc5(ReadOnlySpan<byte> src, int w, int h, byte[] rgba)
    {
        int bxN = (w + 3) / 4, byN = (h + 3) / 4;
        for (int by = 0; by < byN; by++)
            for (int bx = 0; bx < bxN; bx++)
            {
                int boff = (by * bxN + bx) * 16;
                int r0 = src[boff], r1 = src[boff + 1];
                ulong rsel = Le.U32(src, boff + 2) | ((ulong)Le.U16(src, boff + 6) << 32);
                int g0 = src[boff + 8], g1 = src[boff + 9];
                ulong gsel = Le.U32(src, boff + 10) | ((ulong)Le.U16(src, boff + 14) << 32);
                int[] rTable = AlphaTable(r0, r1);
                int[] gTable = AlphaTable(g0, g1);
                for (int t = 0; t < 16; t++)
                {
                    int x = bx * 4 + (t & 3), y = by * 4 + (t >> 2);
                    if (x >= w || y >= h) continue;
                    int o = (y * w + x) * 4;
                    rgba[o] = (byte)rTable[(int)((rsel >> (3 * t)) & 7)];
                    rgba[o + 1] = (byte)gTable[(int)((gsel >> (3 * t)) & 7)];
                    rgba[o + 2] = 0;
                    rgba[o + 3] = 255;
                }
            }
    }

    /// <summary>DXT4/DXT5 3-bit alpha palette tables (a0 &gt; a1 → /7 blends; else /5 blends + 0/255).</summary>
    private static int[] AlphaTable(int a0, int a1)
    {
        if (a0 > a1)
            return new[]
            {
                a0, a1,
                (6 * a0 + 1 * a1) / 7, (5 * a0 + 2 * a1) / 7,
                (4 * a0 + 3 * a1) / 7, (3 * a0 + 4 * a1) / 7,
                (2 * a0 + 5 * a1) / 7, (1 * a0 + 6 * a1) / 7,
            };
        return new[]
        {
            a0, a1,
            (4 * a0 + 1 * a1) / 5, (3 * a0 + 2 * a1) / 5,
            (2 * a0 + 3 * a1) / 5, (1 * a0 + 4 * a1) / 5,
            0, 255,
        };
    }
}