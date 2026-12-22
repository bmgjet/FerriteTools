using System.Buffers.Binary;
using System.Text;
using Ferrite.Content;
using Ferrite.Content.Format;
using Ferrite.Core;
using Ferrite.Export;
using GpuPixelFormat = Ferrite.Content.Format.GpuPixelFormat;
using GpuSwizzle = Ferrite.Content.Format.GpuSwizzle;
using GpuTextureFlags = Ferrite.Content.Format.GpuTextureFlags;
using GpuTextureHeader = Ferrite.Content.Format.GpuTextureHeader;

namespace Ferrite.Edit;

/// <summary>Decoded audio payload ready to be packed into an FACL container.</summary>
public sealed record AudioInput(byte[] Payload, AudioClipEncoding Encoding, int Channels, int Frequency, long Frames);

/// <summary>Rebuilds FTXT / FACL / FGTX container blobs from editable source files (text, OGG/WAV, PNG),
/// preserving the template's flags/name/other non-payload metadata and fixing all offsets/sizes.</summary>
public static class BlobBuilders
{
    public const int TextHeaderSize = 0x38;
    public const int AudioHeaderSize = 0x58;
    public const int GpuTextureHeaderSize = 0x90;
    public const int TextDataOffset = 0x40;
    public const int AudioDataOffset = 0x60;

    static int Align16(int n) => (int)(((long)n + 15) & ~15L);

    static void WriteCommon(Span<byte> blob, string magic, ushort version, CookedKind kind, uint flags, uint headerSize, int totalSize)
    {
        Encoding.ASCII.GetBytes(magic, blob);
        Le.P16(blob, 4, version);
        Le.P16(blob, 6, (ushort)kind);
        Le.P32(blob, 8, flags);
        Le.P32(blob, 12, headerSize);
        Le.P64(blob, 16, (ulong)totalSize);
    }

    static byte[] ReadSection(byte[] blob, int offsetField, int countField, string what)
    {
        long off = Le.I64(blob, offsetField), cnt = Le.I64(blob, countField);
        if (off < 0 || cnt < 0 || off > blob.Length || cnt > blob.Length - off)
            throw new InvalidDataException($"{what} template has an out-of-range section @0x{offsetField:X}/0x{countField:X}");
        return blob.AsSpan((int)off, (int)cnt).ToArray();
    }

    // ---------- text (FTXT) ----------

    public static byte[] RebuildText(byte[] template, ReadOnlySpan<byte> utf8)
    {
        if (template == null || template.Length < TextHeaderSize || Le.Magic4(template, 0) != "FTXT"
            || Le.U16(template, 4) != 1 || Le.U16(template, 6) != (ushort)CookedKind.Text
            || Le.U32(template, 12) != TextHeaderSize)
            throw new InvalidDataException("current blob is not a valid FTXT (Text) container");
        uint flags = Le.U32(template, 8);
        byte[] name = ReadSection(template, 0x28, 0x30, "FTXT");
        return BuildText(flags, utf8, name);
    }

    public static byte[] BuildText(uint flags, ReadOnlySpan<byte> data, ReadOnlySpan<byte> name = default)
    {
        int dataOffset = TextDataOffset;
        int nameOffset = Align16(checked(dataOffset + data.Length));
        int total = checked(nameOffset + name.Length);
        byte[] blob = new byte[total];
        WriteCommon(blob, "FTXT", 1, CookedKind.Text, flags, TextHeaderSize, total);
        Le.P64(blob, 0x18, (ulong)dataOffset);
        Le.P64(blob, 0x20, (ulong)data.Length);
        Le.P64(blob, 0x28, (ulong)nameOffset);
        Le.P64(blob, 0x30, (ulong)name.Length);
        data.CopyTo(blob.AsSpan(dataOffset));
        name.CopyTo(blob.AsSpan(nameOffset));
        return blob;
    }

    // ---------- audio (FACL) ----------

    public static byte[] RebuildAudio(byte[] template, byte[] audioBytes)
    {
        if (template == null || template.Length < AudioHeaderSize || Le.Magic4(template, 0) != "FACL"
            || Le.U16(template, 4) != 1 || Le.U16(template, 6) != (ushort)CookedKind.AudioClip
            || Le.U32(template, 12) != AudioHeaderSize)
            throw new InvalidDataException("current blob is not a valid FACL (AudioClip) container");
        uint flags = Le.U32(template, 8);
        var loadType = (AudioClipLoadKind)template[0x29];
        byte reserved = template[0x2B];
        float quality = Le.F32(template, 0x2C);
        long templateFrames = Le.I64(template, 0x18);
        byte[] name = ReadSection(template, 0x48, 0x50, "FACL");
        var input = ParseAudio(audioBytes, templateFrames);
        byte compressionFormat = input.Encoding == AudioClipEncoding.Vorbis ? (byte)1 : (byte)0;
        return BuildAudio(flags, loadType, compressionFormat, reserved, quality, input.Encoding,
            input.Channels, input.Frequency, input.Frames, input.Payload, name);
    }

    public static byte[] BuildAudio(uint flags, AudioClipLoadKind loadType, byte compressionFormat, byte reserved, float quality,
        AudioClipEncoding encoding, int channels, int frequency, long frames, ReadOnlySpan<byte> payload, ReadOnlySpan<byte> name = default)
    {
        if (channels <= 0 || frequency <= 0 || frames < 0)
            throw new ArgumentOutOfRangeException(nameof(channels), "audio needs channels > 0, frequency > 0 and frames >= 0");
        int dataOffset = AudioDataOffset;
        int nameOffset = Align16(checked(dataOffset + payload.Length));
        int total = checked(nameOffset + name.Length);
        byte[] blob = new byte[total];
        WriteCommon(blob, "FACL", 1, CookedKind.AudioClip, flags, AudioHeaderSize, total);
        Le.P64(blob, 0x18, (ulong)frames);
        Le.P32(blob, 0x20, (uint)channels);
        Le.P32(blob, 0x24, (uint)frequency);
        blob[0x28] = (byte)encoding;
        blob[0x29] = (byte)loadType;
        blob[0x2A] = compressionFormat;
        blob[0x2B] = reserved;
        BinaryPrimitives.WriteSingleLittleEndian(blob.AsSpan(0x2C), quality);
        Le.P32(blob, 0x30, (uint)channels);
        Le.P32(blob, 0x34, (uint)frequency);
        Le.P64(blob, 0x38, (ulong)dataOffset);
        Le.P64(blob, 0x40, (ulong)payload.Length);
        Le.P64(blob, 0x48, (ulong)nameOffset);
        Le.P64(blob, 0x50, (ulong)name.Length);
        payload.CopyTo(blob.AsSpan(dataOffset));
        name.CopyTo(blob.AsSpan(nameOffset));
        return blob;
    }

    /// <summary>Accepts Ogg Vorbis (.ogg) or 16-bit PCM RIFF/WAVE (.wav) files.</summary>
    public static AudioInput ParseAudio(byte[] file, long fallbackFrames = 0)
    {
        if (file == null || file.Length < 4) throw new InvalidDataException("audio file is empty or too small");
        if (file[0] == 'O' && file[1] == 'g' && file[2] == 'g' && file[3] == 'S')
            return ParseOggVorbis(file, fallbackFrames);
        if (file.Length >= 12 && file[0] == 'R' && file[1] == 'I' && file[2] == 'F' && file[3] == 'F'
            && file[8] == 'W' && file[9] == 'A' && file[10] == 'V' && file[11] == 'E')
            return ParseWavPcm16(file);
        throw new InvalidDataException("unsupported audio file: expected Ogg Vorbis (.ogg) or 16-bit PCM WAV (.wav)");
    }

    static AudioInput ParseOggVorbis(byte[] data, long fallbackFrames)
    {
        var span = data.AsSpan();
        int id = span.IndexOf("\x01vorbis"u8);
        if (id < 0 || id + 16 > data.Length)
            throw new InvalidDataException("not an Ogg Vorbis stream (identification header not found)");
        int channels = data[id + 11];
        int rate = Le.I32(data, id + 12);
        if (channels <= 0 || rate <= 0)
            throw new InvalidDataException("Ogg Vorbis identification header has invalid channels/sample rate");
        long frames = LastOggGranule(span);
        if (frames <= 0) frames = fallbackFrames;
        return new AudioInput(data, AudioClipEncoding.Vorbis, channels, rate, frames);
    }

    static long LastOggGranule(ReadOnlySpan<byte> data)
    {
        long last = 0;
        int pos = 0;
        while (pos + 27 <= data.Length && data[pos] == 'O' && data[pos + 1] == 'g' && data[pos + 2] == 'g' && data[pos + 3] == 'S')
        {
            long granule = Le.I64(data, pos + 6);
            int segments = data[pos + 26];
            if (pos + 27 + segments > data.Length) break;
            int body = 0;
            for (int i = 0; i < segments; i++) body += data[pos + 27 + i];
            if (pos + 27 + segments + body > data.Length) break;
            if (granule > 0) last = granule;
            pos += 27 + segments + body;
        }
        return last;
    }

    static AudioInput ParseWavPcm16(byte[] data)
    {
        int fmtTag = 0, channels = 0, rate = 0, bits = 0;
        int dataOff = -1, dataLen = 0;
        int pos = 12;
        while (pos + 8 <= data.Length)
        {
            string id = Encoding.ASCII.GetString(data, pos, 4);
            uint sizeU = Le.U32(data, pos + 4);
            if (sizeU > int.MaxValue) throw new InvalidDataException("WAV chunk is too large");
            int size = (int)sizeU;
            pos += 8;
            if (size > data.Length - pos) throw new InvalidDataException($"WAV '{id}' chunk is truncated");
            if (id == "fmt ")
            {
                if (size < 16) throw new InvalidDataException("WAV fmt chunk is too small");
                fmtTag = Le.U16(data, pos);
                channels = Le.U16(data, pos + 2);
                rate = Le.I32(data, pos + 4);
                bits = Le.U16(data, pos + 14);
                if (fmtTag == 0xFFFE && size >= 40 && Le.U16(data, pos + 24) == 1) fmtTag = 1;
            }
            else if (id == "data")
            {
                dataOff = pos;
                dataLen = size;
                break;
            }
            pos += size + (size & 1);
        }
        if (fmtTag != 1 || bits != 16)
            throw new InvalidDataException("only 16-bit PCM WAV files are supported");
        if (channels <= 0 || rate <= 0) throw new InvalidDataException("WAV has invalid channels/sample rate");
        if (dataOff < 0 || dataLen <= 0) throw new InvalidDataException("WAV has no data chunk");
        int block = channels * 2;
        if (dataLen % block != 0) throw new InvalidDataException("WAV data size is not a whole number of frames");
        byte[] payload = data.AsSpan(dataOff, dataLen).ToArray();
        return new AudioInput(payload, AudioClipEncoding.Pcm16, channels, rate, dataLen / block);
    }

    // ---------- gpu texture (FGTX) ----------

    /// <summary>
    /// Builds an FGTX blob from an RGBA8 image (rows flipped to Unity's bottom-up order), keeping the template's name, asset id and
    /// sampling flags. The image is compressed like the texture it replaces: BC5 stays BC5; a one-channel BC4 map stays BC4
    /// when the image still is one; an opaque BC1 stays BC1; other block formats become BC7. An uncompressed texture stays uncompressed, and so
    /// does an image whose sides aren't multiples of 4. Mipmaps are made when the template had them.
    /// </summary>
    /// <param name="uncompressed">store RGBA8 whatever the template's format (exact pixels, several times the size)</param>
    public static byte[] RebuildGpuTexture(byte[] template, Rgba8Image img, bool uncompressed = false)
    {
        if (img == null || img.Width <= 0 || img.Height <= 0 || img.Pixels == null
            || (long)img.Width * img.Height * 4 != img.Pixels.Length)
            throw new ArgumentException("invalid RGBA8 image", nameof(img));
        if (template == null || template.Length < GpuTextureHeaderSize)
            throw new InvalidDataException("current blob is too small to be an FGTX (GpuTexture) container");

        GpuTextureHeader h;
        byte[] name;
        bool mips;
        unsafe
        {
            fixed (byte* p = template)
            {
                if (!CookedGpuTexture.TryOpen(p, template.Length, out var t))
                    throw new InvalidDataException("current blob is not a valid FGTX (GpuTexture) container");
                h = t.Header;
                name = t.Name.ToArray();
                mips = t.MipCount > 1;
            }
        }
        if ((h.Flags & (GpuTextureFlags.Cube | GpuTextureFlags.Volume)) != 0 || h.Layers > 0)
            throw new NotSupportedException("importing into cube, volume or texture-array entries isn't supported yet (RGBA8 2D textures only)");
        long count = (long)img.Width * img.Height;
        if (count > int.MaxValue / 4) throw new InvalidDataException("PNG is too large to store as an RGBA8 texture");
        byte[] pixels = new byte[checked((int)count * 4)];
        int rowBytes = checked(img.Width * 4);
        for (int y = 0; y < img.Height; y++)
            Buffer.BlockCopy(img.Pixels, (img.Height - 1 - y) * rowBytes, pixels, y * rowBytes, rowBytes);

        bool alpha = false;
        for (int i = 3; i < pixels.Length; i += 4)
            if (pixels[i] != 255) { alpha = true; break; }

        h.Width = img.Width;
        h.Height = img.Height;
        h.SourceWidth = img.Width;
        h.SourceHeight = img.Height;
        h.Layers = 0;
        h.Flags &= ~(GpuTextureFlags.Cube | GpuTextureFlags.Volume);
        if (alpha) h.Flags |= GpuTextureFlags.HasAlpha;
        else h.Flags &= ~(GpuTextureFlags.HasAlpha | GpuTextureFlags.AlphaIsTransparency);

        var was = h.Format;
        var to = GpuPixelFormat.Rgba8;
        if (!uncompressed && GpuTextureFormat.IsBlock(was) && img.Width % 4 == 0 && img.Height % 4 == 0)
            to = was switch
            {
                GpuPixelFormat.Bc5 => GpuPixelFormat.Bc5,
                GpuPixelFormat.Bc4 when TakeOneChannel(pixels, h) is { } one => UseOneChannel(one),
                GpuPixelFormat.Bc1Rgb when !alpha => GpuPixelFormat.Bc1Rgb,
                _ => GpuPixelFormat.Bc7,
            };
        GpuPixelFormat UseOneChannel(byte[] one) { pixels = one; return GpuPixelFormat.Bc4; }
        if (to != GpuPixelFormat.Bc4)
        {
            // the image has the channels as shaders see them: no swizzle any more
            h.SwizzleR = h.SwizzleG = h.SwizzleB = h.SwizzleA = GpuSwizzle.Identity;
            h.Flags &= ~GpuTextureFlags.SingleChannel;
        }
        h.Format = to;
        var flags = h.Flags;
        if (to == GpuPixelFormat.Bc5) flags |= GpuTextureFlags.NormalMap;
        if (to == GpuPixelFormat.Bc4) flags &= ~(GpuTextureFlags.PreservedCoverage | GpuTextureFlags.AlphaIsTransparency);
        var levels = mips ? MipChain.Build(pixels, img.Width, img.Height, flags) : new List<byte[]> { pixels };
        if (to != GpuPixelFormat.Rgba8)
            for (int l = 0; l < levels.Count; l++)
                levels[l] = BlockEncoder.Encode(levels[l], GpuTextureFormat.MipSize(img.Width, l), GpuTextureFormat.MipSize(img.Height, l), to);
        return GpuTextureFormat.Write(h, name, levels.ToArray());
    }

    /// <summary>The one channel a BC4 texture's swizzle spreads over RGBA, in the red channel of a new picture; null when the
    /// image no longer has that shape (say, a grey map replaced by a coloured one).</summary>
    static byte[] TakeOneChannel(byte[] px, in GpuTextureHeader h)
    {
        var sw = new[] { h.SwizzleR, h.SwizzleG, h.SwizzleB, h.SwizzleA };
        if (sw[0] == GpuSwizzle.Identity) sw[0] = GpuSwizzle.R;   // (as the decoder shows an unswizzled BC4: value, 0, 0, 1)
        if (sw[1] == GpuSwizzle.Identity) sw[1] = GpuSwizzle.Zero;
        if (sw[2] == GpuSwizzle.Identity) sw[2] = GpuSwizzle.Zero;
        if (sw[3] == GpuSwizzle.Identity) sw[3] = GpuSwizzle.One;
        int from = Array.IndexOf(sw, GpuSwizzle.R);
        if (from < 0) return null;
        const int Slack = 2;
        var o = new byte[px.Length];
        for (int i = 0; i < px.Length; i += 4)
        {
            int v = px[i + from];
            for (int c = 0; c < 4; c++)
            {
                int want = sw[c] switch { GpuSwizzle.R => v, GpuSwizzle.Zero => 0, GpuSwizzle.One => 255, _ => -1000 };
                if (Math.Abs(px[i + c] - want) > Slack) return null;
            }
            o[i] = o[i + 1] = o[i + 2] = (byte)v; o[i + 3] = 255;
        }
        return o;
    }

    public static byte[] RebuildGpuTexture(byte[] template, byte[] pngFile, bool uncompressed = false)
        => RebuildGpuTexture(template, PngReader.Decode(pngFile), uncompressed);
}
