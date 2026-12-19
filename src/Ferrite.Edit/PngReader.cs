using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Ferrite.Export;

namespace Ferrite.Edit;

/// <summary>Minimal PNG decoder (non-interlaced + Adam7, colour types 0/2/3/4/6, depths 1..16) to RGBA8.
/// Used by the GpuTexture importer; no Windows/GDI dependency.</summary>
public static class PngReader
{
    static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

    public static Rgba8Image Decode(byte[] png)
    {
        if (png == null || png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(Signature))
            throw new InvalidDataException("not a PNG file (bad signature)");

        int width = 0, height = 0, bitDepth = 0, colorType = 0, interlace = 0;
        bool sawIhdr = false;
        byte[] palette = null, trns = null;
        using var idat = new MemoryStream();
        int pos = 8;
        while (pos + 12 <= png.Length)
        {
            uint lenU = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(pos));
            if (lenU > int.MaxValue) throw new InvalidDataException("PNG chunk too large");
            int len = (int)lenU;
            if (pos + 12 + len > png.Length) throw new InvalidDataException("PNG chunk is truncated");
            string type = Encoding.ASCII.GetString(png, pos + 4, 4);
            var data = png.AsSpan(pos + 8, len);
            pos += 12 + len;
            switch (type)
            {
                case "IHDR":
                    if (len != 13) throw new InvalidDataException("bad PNG IHDR length");
                    width = BinaryPrimitives.ReadInt32BigEndian(data);
                    height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(4));
                    bitDepth = data[8];
                    colorType = data[9];
                    int compression = data[10], filter = data[11];
                    interlace = data[12];
                    if (width <= 0 || height <= 0) throw new InvalidDataException("PNG has zero size");
                    if ((long)width * height > 268_435_456) throw new InvalidDataException("PNG is too large to decode");
                    if (compression != 0 || filter != 0 || interlace is not (0 or 1))
                        throw new InvalidDataException("unsupported PNG compression/filter/interlace method");
                    if (!ValidDepth(colorType, bitDepth))
                        throw new InvalidDataException($"unsupported PNG colour type {colorType} / bit depth {bitDepth}");
                    sawIhdr = true;
                    break;
                case "PLTE":
                    if (len == 0 || len % 3 != 0) throw new InvalidDataException("bad PNG palette length");
                    palette = data.ToArray();
                    break;
                case "tRNS":
                    trns = data.ToArray();
                    break;
                case "IDAT":
                    idat.Write(data);
                    break;
                case "IEND":
                    pos = png.Length;
                    break;
            }
        }
        if (!sawIhdr || idat.Length == 0) throw new InvalidDataException("PNG is missing IHDR or IDAT");
        if (colorType == 3 && palette == null) throw new InvalidDataException("indexed PNG has no palette");
        if (colorType != 3 && palette != null) palette = null;
        if (colorType == 0 && trns != null && trns.Length < 2) trns = null;
        if (colorType == 2 && trns != null && trns.Length < 6) trns = null;

        byte[] raw = InflateZlib(idat.ToArray());
        int channels = Channels(colorType);
        int pixelBits = channels * bitDepth;
        int bpp = Math.Max(1, (pixelBits + 7) / 8);

        int expected = 0;
        for (int pass = 0; pass < (interlace == 1 ? 7 : 1); pass++)
        {
            GetPass(pass, interlace, width, height, out int pw, out int ph, out _, out _, out _, out _);
            if (pw == 0 || ph == 0) continue;
            int stride = (pw * pixelBits + 7) / 8;
            expected += (stride + 1) * ph;
        }
        if (raw.Length < expected) throw new InvalidDataException($"PNG image data is truncated ({raw.Length} < {expected} bytes)");

        byte[] pixels = new byte[checked(width * height * 4)];
        int rawPos = 0;
        for (int pass = 0; pass < (interlace == 1 ? 7 : 1); pass++)
        {
            GetPass(pass, interlace, width, height, out int pw, out int ph, out int x0, out int xd, out int y0, out int yd);
            if (pw == 0 || ph == 0) continue;
            int stride = (pw * pixelBits + 7) / 8;
            byte[] rows = new byte[stride * ph];
            Unfilter(raw, rawPos, stride, ph, bpp, rows);
            rawPos += (stride + 1) * ph;
            ExpandPass(rows, stride, pw, ph, x0, xd, y0, yd, width, pixels, colorType, bitDepth, palette, trns);
        }
        return new Rgba8Image { Width = width, Height = height, Pixels = pixels };
    }

    static bool ValidDepth(int colorType, int depth) => colorType switch
    {
        0 => depth is 1 or 2 or 4 or 8 or 16,
        2 => depth is 8 or 16,
        3 => depth is 1 or 2 or 4 or 8,
        4 => depth is 8 or 16,
        6 => depth is 8 or 16,
        _ => false
    };

    static int Channels(int colorType) => colorType switch
    {
        0 => 1,
        2 => 3,
        3 => 1,
        4 => 2,
        6 => 4,
        _ => 0
    };

    static void GetPass(int pass, int interlace, int width, int height, out int pw, out int ph, out int x0, out int xd, out int y0, out int yd)
    {
        if (interlace == 0)
        {
            pw = width; ph = height; x0 = y0 = 0; xd = yd = 1;
            return;
        }
        ReadOnlySpan<int> xs = [0, 4, 0, 2, 0, 1, 0];
        ReadOnlySpan<int> ys = [0, 0, 4, 0, 2, 0, 1];
        ReadOnlySpan<int> dxs = [8, 8, 4, 4, 2, 2, 1];
        ReadOnlySpan<int> dys = [8, 8, 8, 4, 4, 2, 2];
        x0 = xs[pass]; y0 = ys[pass]; xd = dxs[pass]; yd = dys[pass];
        pw = width > x0 ? (width - x0 + xd - 1) / xd : 0;
        ph = height > y0 ? (height - y0 + yd - 1) / yd : 0;
    }

    static byte[] InflateZlib(byte[] z)
    {
        if (z.Length < 6) throw new InvalidDataException("PNG zlib stream is too short");
        byte cmf = z[0], flg = z[1];
        if ((cmf & 0x0F) != 8 || ((cmf << 8) | flg) % 31 != 0)
            throw new InvalidDataException("PNG has an invalid zlib header");
        if ((flg & 0x20) != 0) throw new InvalidDataException("PNG uses a preset zlib dictionary (unsupported)");
        using var input = new MemoryStream(z, 2, z.Length - 6, writable: false);
        using var deflate = new DeflateStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        deflate.CopyTo(output);
        return output.ToArray();
    }

    static void Unfilter(byte[] raw, int rawPos, int stride, int height, int bpp, byte[] rows)
    {
        for (int y = 0; y < height; y++)
        {
            int srcRow = rawPos + y * (stride + 1);
            int ft = raw[srcRow];
            if (ft is < 0 or > 4) throw new InvalidDataException($"PNG row {y} has an invalid filter type {ft}");
            int dstRow = y * stride;
            for (int x = 0; x < stride; x++)
            {
                int v = raw[srcRow + 1 + x];
                int a = x >= bpp ? rows[dstRow + x - bpp] : 0;
                int b = y > 0 ? rows[dstRow - stride + x] : 0;
                int c = (x >= bpp && y > 0) ? rows[dstRow - stride + x - bpp] : 0;
                int add = ft switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) >> 1,
                    _ => Paeth(a, b, c)
                };
                rows[dstRow + x] = (byte)(v + add);
            }
        }
    }

    static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    static void ExpandPass(byte[] rows, int stride, int pw, int ph, int x0, int xd, int y0, int yd,
        int width, byte[] pixels, int colorType, int bitDepth, byte[] palette, byte[] trns)
    {
        int channels = Channels(colorType);
        int bps = bitDepth == 16 ? 2 : 1;
        bool packed = colorType is 0 or 3 && bitDepth < 8;
        for (int y = 0; y < ph; y++)
        {
            int rowOff = y * stride;
            int destRow = y0 + y * yd;
            for (int x = 0; x < pw; x++)
            {
                int r, g, b, a = 255;
                if (packed)
                {
                    int bitPos = x * bitDepth;
                    int v = (rows[rowOff + (bitPos >> 3)] >> (8 - bitDepth - (bitPos & 7))) & ((1 << bitDepth) - 1);
                    if (colorType == 3)
                    {
                        int idx = v;
                        int po = idx * 3;
                        if (po + 2 >= palette.Length) throw new InvalidDataException("PNG palette index out of range");
                        r = palette[po]; g = palette[po + 1]; b = palette[po + 2];
                        a = trns != null && idx < trns.Length ? trns[idx] : 255;
                    }
                    else
                    {
                        r = g = b = v * 255 / ((1 << bitDepth) - 1);
                        if (trns != null && v == BinaryPrimitives.ReadUInt16BigEndian(trns)) a = 0;
                    }
                }
                else
                {
                    int o = rowOff + x * channels * bps;
                    switch (colorType)
                    {
                        case 0:
                            r = g = b = rows[o];
                            if (trns != null && Sample16(rows, o, bps) == BinaryPrimitives.ReadUInt16BigEndian(trns)) a = 0;
                            break;
                        case 2:
                            r = rows[o]; g = rows[o + bps]; b = rows[o + 2 * bps];
                            if (trns != null && Sample16(rows, o, bps) == BinaryPrimitives.ReadUInt16BigEndian(trns)
                                && Sample16(rows, o + bps, bps) == BinaryPrimitives.ReadUInt16BigEndian(trns.AsSpan(2))
                                && Sample16(rows, o + 2 * bps, bps) == BinaryPrimitives.ReadUInt16BigEndian(trns.AsSpan(4))) a = 0;
                            break;
                        case 4:
                            r = g = b = rows[o]; a = rows[o + bps];
                            break;
                        case 6:
                            r = rows[o]; g = rows[o + bps]; b = rows[o + 2 * bps]; a = rows[o + 3 * bps];
                            break;
                        default:
                            throw new InvalidDataException("bad PNG colour type");
                    }
                }
                int di = ((destRow * width) + (x0 + x * xd)) * 4;
                pixels[di] = (byte)r; pixels[di + 1] = (byte)g; pixels[di + 2] = (byte)b; pixels[di + 3] = (byte)a;
            }
        }
    }

    static int Sample16(byte[] rows, int o, int bps) => bps == 2 ? (rows[o] << 8) | rows[o + 1] : rows[o];
}
