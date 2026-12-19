namespace Ferrite.Core;

/// <summary>One container inside an .fblk file's chain.</summary>
/// <param name="Index">0-based position in the chain.</param>
/// <param name="Offset">File offset of the container start.</param>
/// <param name="Size">Physical stride of the container in bytes (the span it occupies in the file).</param>
/// <param name="LogicalSize">Raw u64@+0x10 (logical/record size; equals Size except for padded types such as lod-chain, where Size = align16(LogicalSize)).</param>
/// <param name="Magic">4-char container magic.</param>
/// <param name="Version">u16@+4.</param>
/// <param name="Type">u16@+6 as AssetType.</param>
/// <param name="Field08">u32@+8 (format/flags enum — type-specific).</param>
/// <param name="HeaderSize">u32@+0xC (FCLP: u32@+8).</param>
public readonly record struct FblkContainer(
    int Index,
    long Offset,
    long Size,
    ulong LogicalSize,
    string Magic,
    ushort Version,
    AssetType Type,
    uint Field08,
    uint HeaderSize);

/// <summary>
/// Typed view of one FGTX (GpuTexture) container.
/// Field offsets verified across all 3,858 gpu-texture files:
/// Width/Height @0x30/0x34, MipCount @0x38 (== u64@0x68, 3858/3858),
/// FormatCode @0x3C (low byte = codec class), PixelDataSize @0x78, MetaSize @0x70,
/// TotalSize @0x80 (== Meta+Pixel, 3858/3858), Page dimensions @0x54/0x58,
/// 16-byte hash @0x18, constant 2,800,000 @0x28.
/// <para>
/// Format census (11,557 containers): the codec class (FormatCode &amp; 0xFF) determines
/// the pixel layout — <b>verified by decoding real mip0 data to PNG</b>:
/// 1 = BC1/DXT1 (4 bpp RGB), 4 = BC4 (4 bpp single channel; f08=384 → RGB24 24 bpp
/// uncompressed exception), 5 = BC5 (8 bpp two channel), 7 = BC7 (8 bpp RGBA),
/// 8 = RGBA32 uncompressed (32 bpp, RGBA byte order). Field08 (u32@8) is a
/// flags/quality enum that JOINTLY matters (f08 ≥ 128 ↔ codec class 4).
/// <b>Pixel region is end-anchored</b>: pixelStart = containerEnd − PixelDataSize
/// (the u64@0x70 meta field OVER-reports the stored meta region; stored meta =
/// stride − 0x90 − PixelDataSize). Verified clean decodes for all five codecs.
/// The meta region holds 24-byte per-mip groups: [(w,h) packed u64]
/// [metaSize + Σ later-mip sizes u64][mip chain size u64] with exact block math.
/// </para>
/// </summary>
public readonly record struct GpuTextureView(
    int ContainerIndex,
    long Offset,
    uint Width,
    uint Height,
    uint MipCount,
    uint Format,          // Field08 (u32@8) — flags/quality enum
    uint FormatCode,      // u32@0x3C — format code (low byte = codec class {1,4,5,7,8})
    string Codec,         // derived codec family name (see CodecName)
    ulong PayloadSize,    // u64@0x10 — whole container size
    ulong MetaSize,       // u64@0x70
    ulong PixelDataSize,  // u64@0x78
    ulong TotalSize,      // u64@0x80 (== MetaSize + PixelDataSize)
    uint PageWidth,       // u32@0x54
    uint PageHeight,      // u32@0x58
    ReadOnlyMemory<byte> Hash16) // 16 bytes @0x18
{
    /// <summary>Maps the format-code low byte (+ field08 for the RGB24 exception) to a codec name.
    /// Verified by decoding real mip0 data to PNG and cross-checking against a reference BC library:
    /// 1 = BC1/DXT1, 4 = BC4 (single channel; f08=384 → RGB24 uncompressed exception),
    /// 5 = BC5 (two channel), 7 = BC7, 8 = RGBA32 (RGBA byte order).</summary>
    public static string CodecName(uint formatCode, uint field08) => (formatCode & 0xFF) switch
    {
        1 => "BC1/DXT1",
        4 => field08 == 384 ? "RGB24" : "BC4",
        5 => "BC5",
        7 => "BC7",
        8 => "RGBA32",
        _ => $"fmt{formatCode & 0xFF}",
    };

    public static GpuTextureView? From(FblkFile file, FblkContainer c)
    {
        if (c.Magic != "FGTX" || c.Offset + 0x90 > file.Raw.Length) return null;
        var s = file.Raw.Span.Slice((int)c.Offset);
        uint formatCode = Le.U32(s, 0x3C);
        return new GpuTextureView(
            c.Index, c.Offset,
            Le.U32(s, 0x30), Le.U32(s, 0x34), Le.U32(s, 0x38), c.Field08,
            formatCode, CodecName(formatCode, c.Field08),
            Le.U64(s, 0x10), Le.U64(s, 0x70), Le.U64(s, 0x78), Le.U64(s, 0x80),
            Le.U32(s, 0x54), Le.U32(s, 0x58),
            file.Raw.Slice((int)c.Offset + 0x18, 16));
    }
}

/// <summary>
/// Typed view of one FMSH (Mesh) container.
/// Verified across all 2,048 mesh files: u32@0x1C == u64@0x60 (2048/2048) and divisible by 3
/// (2048/2048) → ExpandedVertexCount = 3 × TriangleCount. Field08 ∈ {4, 6}; per the client
/// validator (cmove at 0x2E5DF8D) element size = 2 (f16) when Field08 bit0 == 0, else 4 (f32).
/// Bounds-like floats @0x20..0x37 (6 × f32). u64@0x68 ≈ 2–3× expanded verts (semantics TBD).
/// u32@0x18 ≤ expanded count (best guess: unique vertex count).
/// </summary>
public readonly record struct MeshView(
    int ContainerIndex,
    long Offset,
    uint TriangleCount,          // u32@0x1C / 3
    uint ExpandedVertexCount,    // u32@0x1C (== u64@0x60)
    uint UniqueVertexField,      // u32@0x18 (best guess)
    uint Field08,
    int ElementSize,             // 2 (f16) or 4 (f32) from Field08 bit0
    float[] Bounds,              // 6 floats @0x20
    ulong Field68,               // u64@0x68
    ulong PayloadSize)           // u64@0x10
{
    public static MeshView? From(FblkFile file, FblkContainer c)
    {
        if (c.Magic != "FMSH" || c.Offset + 0x98 > file.Raw.Length) return null;
        var s = file.Raw.Span.Slice((int)c.Offset);
        uint expanded = Le.U32(s, 0x1C);
        var bounds = new float[6];
        for (int i = 0; i < 6; i++) bounds[i] = Le.F32(s, 0x20 + i * 4);
        return new MeshView(
            c.Index, c.Offset,
            expanded / 3, expanded, Le.U32(s, 0x18),
            c.Field08, (c.Field08 & 1) == 0 ? 2 : 4,
            bounds, Le.U64(s, 0x68), Le.U64(s, 0x10));
    }
}

/// <summary>
/// Typed view of one FACL (AudioClip) container. Header fields per the client validator
/// (RustClient.exe @ 0x2E5D670) and the multi-container chain census of store/audio-clip:
/// sampleCount @0x18, channels @0x20, sampleRate @0x24, volume @0x2C, blob0Offset @0x38.
/// <b>blob0Offset is CONTAINER-RELATIVE</b> (verified: "OggS" sits at container+0x60 for
/// every container of audio-clip chains, e.g. 7/7 in 0000.fblk).
/// </summary>
public readonly record struct AudioClipView(
    int ContainerIndex,
    long Offset,
    ulong SampleCount,   // u64@0x18 (e.g. 25679 ≈ 0.58 s @ 44.1 kHz mono)
    int Channels,        // u32@0x20
    int SampleRate,      // u32@0x24
    uint Flags,          // u32@0x28
    float Volume,        // f32@0x2C
    long BlobOffset,     // u64@0x38 — container-relative offset of the Ogg bitstream
    long ContainerSize,
    bool OggAtBlob)      // "OggS" found at Offset + BlobOffset
{
    public long OggStart => Offset + BlobOffset;
    public long OggEnd => Offset + ContainerSize;
    public long OggLength => OggEnd - OggStart;
    public double DurationSeconds => SampleRate > 0 && Channels > 0 ? (double)SampleCount / (SampleRate * Channels) : 0;

    public static AudioClipView? From(FblkFile file, FblkContainer c)
    {
        if (c.Magic != "FACL" || c.Offset + 0x40 > file.Raw.Length) return null;
        var s = file.Raw.Span.Slice((int)c.Offset);
        long blob = (long)Le.U64(s, 0x38);
        bool ogg = blob >= 0 && blob + 4 <= c.Size && Le.Magic4(s, (int)blob) == "OggS";
        return new AudioClipView(
            c.Index, c.Offset,
            Le.U64(s, 0x18), Le.I32(s, 0x20), Le.I32(s, 0x24), Le.U32(s, 0x28), Le.F32(s, 0x2C),
            blob, c.Size, ogg);
    }
}

/// <summary>
/// Typed view of one FTXT (Text) container. dataOffset @0x18 and dataEnd @0x20 are
/// <b>CONTAINER-RELATIVE</b> (verified on multi-container chains: text/0000.fblk container 1
/// has dataOffset=64, dataEnd=505 while sitting at file offset 139,488). Payloads are UTF-8
/// (typically JSON localization documents).
/// </summary>
public readonly record struct TextEntryView(
    int ContainerIndex,
    long Offset,
    long DataOffset,     // u64@0x18 — container-relative
    long DataEnd,        // u64@0x20 — container-relative end (exclusive)
    long ContainerSize)
{
    public long DataStart => Offset + DataOffset;
    public long Length => DataEnd - DataOffset;

    public static TextEntryView? From(FblkFile file, FblkContainer c)
    {
        if (c.Magic != "FTXT" || c.Offset + 0x28 > file.Raw.Length) return null;
        var s = file.Raw.Span.Slice((int)c.Offset);
        return new TextEntryView(c.Index, c.Offset, (long)Le.U64(s, 0x18), (long)Le.U64(s, 0x20), c.Size);
    }
}

/// <summary>
/// An .fblk store file: a chain of self-sized containers followed by a 16-byte FBKT footer.
/// </summary>
/// <remarks>
/// Structure (fully verified by census + universal chain walk over the shipped client data):
/// <code>
/// [container 0][container 1]...[container N-1][FBKT footer: "FBKT" + u32(0) + u64 fileHash]
/// </code>
/// <list type="bullet">
/// <item><description><b>Universal chaining</b>: every .fblk type (all 19 magics) is a chain of
/// containers that tiles the file exactly up to the footer. Stride = u64@+0x10 (logical size);
/// when that stride does not land on the next container magic, align16(stride) is tried instead
/// (padded records — observed for lod-chain, e.g. logical 419 → physical 432). Verified: 38 files
/// across all 19 types walk 100% cleanly (1–1,304 containers per file).</description></item>
/// <item><description><b>One container = one secA asset</b>: model tiles exactly (15,404 containers =
/// 15,404 secA Model assets); audio-clip ~7 containers/file × 2,040 files ≈ 11,390 AudioClip assets;
/// mesh/prefab/data ≈ 0.97–0.99 ratio (content-hash dedup: 318 duplicate 64B hashes in secA).</description></item>
/// <item><description><b>Container-relative fields</b>: header offset fields inside a container
/// (FACL blob0Offset @0x38, FTXT dataOffset/dataEnd @0x18/0x20) are relative to the container
/// start, not the file — chains are self-contained.</description></item>
/// <item><description><b>FBKT footer</b> (16 bytes, universal): magic "FBKT", u32 field (always 0
/// observed), u64 file hash. <b>The hash is XXH64 (seed 0) over the file bytes excluding this
/// 16-byte footer</b> — verified against the secE store-file index for all 19,447 files (0 bad).
/// See <see cref="FerriteHash"/> for the managed implementation.</description></item>
/// </list>
/// </remarks>
public sealed class FblkFile
{
    private const int MaxStride = 0x7FFFFFFF;

    public ReadOnlyMemory<byte> Raw { get; }
    /// <summary>Magic of the first container.</summary>
    public string FileMagic { get; }
    public IReadOnlyList<FblkContainer> Containers { get; }
    public bool HasFooter { get; }
    /// <summary>u32 at footer+4 (always 0 in observations).</summary>
    public uint FooterField { get; }
    /// <summary>u64 at footer+8 — equals the secE store-file index hash (XXH64 of footer-excluded bytes).</summary>
    public ulong FileHash { get; }
    /// <summary>Structural anomalies encountered while walking (empty for well-formed files).</summary>
    public IReadOnlyList<string> Anomalies { get; }

    private FblkFile(ReadOnlyMemory<byte> raw, string magic, List<FblkContainer> containers,
        bool hasFooter, uint footerField, ulong fileHash, List<string> anomalies)
    {
        Raw = raw;
        FileMagic = magic;
        Containers = containers;
        HasFooter = hasFooter;
        FooterField = footerField;
        FileHash = fileHash;
        Anomalies = anomalies;
    }

    public static FblkFile Load(string path) => Load(File.ReadAllBytes(path));

    public static FblkFile Load(ReadOnlyMemory<byte> data)
    {
        ReadOnlySpan<byte> s = data.Span;
        if (s.Length < 16) throw new InvalidDataException("file too small for .fblk structure");
        string magic = Le.Magic4(s, 0);
        if (!FerriteMagics.ContainerMagics.Contains(magic))
            throw new InvalidDataException($"not a known .fblk container file: magic '{magic}'");

        var containers = new List<FblkContainer>();
        var anomalies = new List<string>();

        // Determine footer
        long footerOffset = -1;
        if (s.Length >= 16 && Le.Magic4(s, s.Length - 16) == "FBKT")
        {
            footerOffset = s.Length - 16;
        }
        else
        {
            anomalies.Add("no FBKT footer at end of file");
        }

        long pos = 0;
        long limit = footerOffset >= 0 ? footerOffset : s.Length;

        // Universal chain walk: every type is a chain; stride = u64@+0x10, falling back to
        // align16(u64@+0x10) when the logical size is padded (lod-chain records).
        while (pos < limit)
        {
            if (pos + 0x10 > limit)
            {
                anomalies.Add($"truncated container at 0x{pos:X}");
                break;
            }
            if (Le.Magic4(s, (int)pos) != magic)
            {
                anomalies.Add($"magic mismatch at 0x{pos:X}: found '{Le.Magic4(s, (int)pos)}' expected '{magic}'");
                break;
            }
            ulong logical = Le.U64(s, (int)pos + 0x10);
            if (logical == 0 || logical > (ulong)(limit - pos) || logical > (ulong)MaxStride)
            {
                anomalies.Add($"bad container size {logical} at 0x{pos:X}");
                break;
            }
            long stride = PickStride(s, (int)pos, (long)logical, limit, magic);
            if (stride < 0)
            {
                anomalies.Add($"no valid stride for size {logical} at 0x{pos:X}");
                break;
            }
            containers.Add(MakeContainer(s, containers.Count, pos, stride, logical));
            pos += stride;
        }
        if (pos < limit && anomalies.Count == 0)
            anomalies.Add($"chain ended at 0x{pos:X}, {limit - pos} bytes before footer");

        // Defensive fallback: a structurally valid single container with no walkable stride
        // (also tolerates files without an FBKT footer — legacy/garbage inputs).
        if (containers.Count == 0 && anomalies.All(a =>
                a.Contains("no valid stride") || a.Contains("bad container size") || a.Contains("no FBKT footer")))
        {
            containers.Add(MakeContainer(s, 0, 0, limit, (ulong)limit));
        }

        if (containers.Count == 0)
            throw new InvalidDataException($"no containers parsed from '{magic}' file");

        uint footerField = 0;
        ulong fileHash = 0;
        if (footerOffset >= 0)
        {
            footerField = Le.U32(s, (int)footerOffset + 4);
            fileHash = Le.U64(s, (int)footerOffset + 8);
        }

        return new FblkFile(data, magic, containers, footerOffset >= 0, footerField, fileHash, anomalies);
    }

    /// <summary>Selects the physical stride: logical size if it lands on the next magic (or EOF), else align16(logical).</summary>
    private static long PickStride(ReadOnlySpan<byte> s, int pos, long logical, long limit, string magic)
    {
        long aligned = Align16(logical);
        if ( LandsOnBoundary(s, pos + logical, limit, magic) ) return logical;
        if (aligned != logical && LandsOnBoundary(s, pos + aligned, limit, magic)) return aligned;
        return -1;
    }

    private static bool LandsOnBoundary(ReadOnlySpan<byte> s, long next, long limit, string magic)
    {
        if (next <= 0 || next > limit) return false;
        if (next == limit) return true;
        return Le.Magic4(s, (int)next) == magic;
    }

    private static long Align16(long x) => (x + 15) & ~15L;

    private static FblkContainer MakeContainer(ReadOnlySpan<byte> s, int index, long offset, long size, ulong logical)
    {
        ushort version = Le.U16(s, (int)offset + 4);
        ushort typeRaw = Le.U16(s, (int)offset + 6);
        uint f08 = Le.U32(s, (int)offset + 8);
        uint hdr = Le.U32(s, (int)offset + 0xC);
        string magic = Le.Magic4(s, (int)offset);
        if (magic == "FCLP") hdr = f08;
        AssetType type = typeRaw is > 0 and <= 26 ? (AssetType)typeRaw : AssetType.Prefab;
        return new FblkContainer(index, offset, size, logical, magic, version, type, f08, hdr);
    }

    /// <summary>Typed FGTX views (empty unless this is an FGTX chain file).</summary>
    public IReadOnlyList<GpuTextureView> GpuTextures
    {
        get
        {
            if (FileMagic != "FGTX") return [];
            var list = new List<GpuTextureView>(Containers.Count);
            foreach (var c in Containers)
            {
                var v = GpuTextureView.From(this, c);
                if (v is not null) list.Add(v.Value);
            }
            return list;
        }
    }

    /// <summary>Typed FMSH views (empty unless this is an FMSH chain file).</summary>
    public IReadOnlyList<MeshView> Meshes
    {
        get
        {
            if (FileMagic != "FMSH") return [];
            var list = new List<MeshView>(Containers.Count);
            foreach (var c in Containers)
            {
                var v = MeshView.From(this, c);
                if (v is not null) list.Add(v.Value);
            }
            return list;
        }
    }

    /// <summary>Typed FACL views (empty unless this is an FACL chain file).</summary>
    public IReadOnlyList<AudioClipView> AudioClips
    {
        get
        {
            if (FileMagic != "FACL") return [];
            var list = new List<AudioClipView>(Containers.Count);
            foreach (var c in Containers)
            {
                var v = AudioClipView.From(this, c);
                if (v is not null) list.Add(v.Value);
            }
            return list;
        }
    }

    /// <summary>Typed FTXT views (empty unless this is an FTXT chain file).</summary>
    public IReadOnlyList<TextEntryView> TextEntries
    {
        get
        {
            if (FileMagic != "FTXT") return [];
            var list = new List<TextEntryView>(Containers.Count);
            foreach (var c in Containers)
            {
                var v = TextEntryView.From(this, c);
                if (v is not null) list.Add(v.Value);
            }
            return list;
        }
    }

    /// <summary>Payload span of a container (bytes after its header, up to its end).</summary>
    public ReadOnlySpan<byte> PayloadOf(FblkContainer c)
    {
        long start = c.Offset + c.HeaderSize;
        long end = Math.Min(c.Offset + c.Size, Raw.Length);
        if (start >= end) return [];
        return Raw.Span.Slice((int)start, (int)(end - start));
    }
}