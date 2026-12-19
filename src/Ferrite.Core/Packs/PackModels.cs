namespace Ferrite.Core;

/// <summary>
/// Parsed FPAK v6 header (0x90 bytes).
/// Layout reverse-engineered from RustClient.exe (NativeAOT) validation code at 0x2E52751
/// and confirmed against client.fpack / server.fpack.
/// </summary>
public sealed class PackHeader
{
    public const int Size = 0x90;

    public uint Magic { get; init; }
    public ushort Version { get; init; }
    /// <summary>u16@0x06 — build variant (client=2, server=1 in the observed ships). Meaning TBD.</summary>
    public ushort Variant { get; init; }
    /// <summary>u32@0x08 — observed 28 (client) / 4 (server). Meaning TBD.</summary>
    public uint Field08 { get; init; }
    public uint HeaderSize { get; init; }
    /// <summary>u64@0x10 — total file size.</summary>
    public ulong FileSize { get; init; }
    public ulong Reserved18 { get; init; }

    // Section descriptors: (offset, count) pairs. Validator in client:
    //   secA: count*120 bytes; secB: count*16; secC: count*4; secD: raw length; secE: count*24 (+8 trailer).
    public ulong AssetTableOffset { get; init; }   // 0x20
    public ulong AssetCount { get; init; }         // 0x28
    public ulong HashIndexOffset { get; init; }    // 0x30 (secB)
    public ulong HashIndexCount { get; init; }     // 0x38
    public ulong NameOffsetsOffset { get; init; }  // 0x40 (secC: u32 offsets into the string blob; 0 = empty name)
    public ulong NameCount { get; init; }          // 0x48
    public ulong StringBlobOffset { get; init; }   // 0x50 (secD)
    public ulong StringBlobLength { get; init; }   // 0x58
    /// <summary>u32[4]@0x60 — indices (into secC) of the four build-info strings.</summary>
    public uint[] SpecialStringIndices { get; init; } = new uint[4];
    public ulong Reserved70 { get; init; }
    public ulong Reserved78 { get; init; }
    public ulong FileIndexOffset { get; init; }    // 0x80 (secE: store file table)
    public ulong FileIndexCount { get; init; }     // 0x88

    public static PackHeader Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < Size) throw new InvalidDataException($"FPAK header needs {Size} bytes, got {data.Length}");
        uint magic = Le.U32(data, 0);
        if (magic != FerriteMagics.FPAK) throw new InvalidDataException($"Bad FPAK magic: {Le.Magic4(data)}");
        ushort version = Le.U16(data, 4);
        if (version != 6) throw new InvalidDataException($"Unsupported FPAK version {version} (expected 6)");
        uint headerSize = Le.U32(data, 0x0C);
        if (headerSize < Size) throw new InvalidDataException($"FPAK header size {headerSize} < {Size}");

        var special = new uint[4];
        for (int i = 0; i < 4; i++) special[i] = Le.U32(data, 0x60 + i * 4);

        return new PackHeader
        {
            Magic = magic,
            Version = version,
            Variant = Le.U16(data, 6),
            Field08 = Le.U32(data, 8),
            HeaderSize = headerSize,
            FileSize = Le.U64(data, 0x10),
            Reserved18 = Le.U64(data, 0x18),
            AssetTableOffset = Le.U64(data, 0x20),
            AssetCount = Le.U64(data, 0x28),
            HashIndexOffset = Le.U64(data, 0x30),
            HashIndexCount = Le.U64(data, 0x38),
            NameOffsetsOffset = Le.U64(data, 0x40),
            NameCount = Le.U64(data, 0x48),
            StringBlobOffset = Le.U64(data, 0x50),
            StringBlobLength = Le.U64(data, 0x58),
            SpecialStringIndices = special,
            Reserved70 = Le.U64(data, 0x70),
            Reserved78 = Le.U64(data, 0x78),
            FileIndexOffset = Le.U64(data, 0x80),
            FileIndexCount = Le.U64(data, 0x88),
        };
    }
}

/// <summary>
/// One 120-byte asset record from the FPAK asset table (secA).
/// Field names reflect confirmed semantics; unknown fields keep positional names.
/// </summary>
/// <remarks>
/// Confirmed (client.fpack analysis):
/// <list type="bullet">
/// <item><description><c>W (NameIndex)</c> indexes the secC name table; equals the record index in observed packs.</description></item>
/// <item><description><c>Type</c> is the AssetType enum (low 16 bits of the u32@0x68; high bits are flags, 0x2/0x4 observed).</description></item>
/// <item><description><c>DataSize (Y)</c> is the logical asset size in bytes (per-type averages are realistic:
/// GpuTexture ~1.8 MB, AudioClip ~114 KB, Scene ~6.7 MB, LodChain ~344 B).</description></item>
/// <item><description><c>DataOffset (X)</c> is the <b>16-aligned</b> offset of the asset's shared cooked record inside the
/// Brotli-decoded FCKS stream (see <see cref="FcksInfo"/>): all 321,835 non-zero X values are multiples of 16,
/// densely spanning 80..3.82 MB — a table of ~16-byte entries. X=0 for meta types (StringPool, ScriptIndex,
/// AssetIndex, LodMeshes, PrefabAttributes, TerrainData) and for some records of other types (e.g. many
/// AudioClips — their data is read from store files). Assets with identical <c>ContentHash</c> share X
/// and V (dedup verified on all 245 multi-member groups). Note: <c>DataSize (Y)</c> is the logical size,
/// NOT the byte length at X — ranges [X, X+Y) mostly overlap following entries
/// (only 15/39,860 sampled Z=26 pairs satisfy X1+Y1 ≤ X2).</description></item>
/// <item><description><c>ContentHash</c> (64 B @0x18) is stable across client/server packs for identical content
/// (350,158 distinct hashes over 350,476 records — heavy dedup).</description></item>
/// <item><description><c>F70 (V)</c> is a shared-content reference id (0xFFFFFFFF = none; max observed 8191).
/// Correlates perfectly with X dedup; exact semantics TBD.</description></item>
/// </list>
/// TBD: F00/F08/F10 (zero/small for early records, high-entropy for later ones — possibly GUID/parent refs);
/// the file-level hash algorithm used by secE/secB (not xxHash/BLAKE3/SHA-256/FNV/Murmur3 — likely keyed).
/// </remarks>
public readonly record struct AssetRecord(
    ulong F00,
    ulong F08,
    ulong F10,
    ReadOnlyMemory<byte> ContentHash, // 64 bytes @0x18; stable across client/server packs for identical content
    ulong DataOffset,                 // u64@0x58 ("X") — target region TBD (likely FCKS cooked stream)
    ulong DataSize,                   // u64@0x60 ("Y") — logical asset size in bytes
    ushort Type,                      // u32@0x68 low 16 bits — AssetType enum
    ushort TypeFlags,                 // u32@0x68 high 16 bits (observed 0x0002/0x0004 flag bits)
    uint NameIndex,                   // u32@0x6C — index into secC name table
    ulong F70                         // u64@0x70 — 0xFFFFFFFF = none; otherwise small index (TBD)
)
{
    public const int Size = 120;

    public AssetType AssetType => (AssetType)Type;

    public static AssetRecord Parse(ReadOnlyMemory<byte> data, int offset)
    {
        var rec = data.Slice(offset, Size);
        ReadOnlySpan<byte> r = rec.Span;
        uint typeRaw = Le.U32(r, 0x68);
        return new AssetRecord(
            Le.U64(r, 0x00),
            Le.U64(r, 0x08),
            Le.U64(r, 0x10),
            rec.Slice(0x18, 64),
            Le.U64(r, 0x58),
            Le.U64(r, 0x60),
            (ushort)(typeRaw & 0xFFFF),
            (ushort)(typeRaw >> 16),
            Le.U32(r, 0x6C),
            Le.U64(r, 0x70));
    }
}

/// <summary>One 24-byte entry of the FPAK store-file index (secE).</summary>
/// <remarks>
/// Verified 1:1 against data/content/store: every .fblk file on disk appears here exactly once,
/// grouped by type, with (type, per-type file index, on-disk file size, per-file hash).
/// The hash algorithm is not yet identified (not xxHash64/xxHash3/BLAKE3/SHA-256 of the whole file).
/// </remarks>
public readonly record struct StoreFileEntry(
    AssetType Type,
    uint FileIndex,
    ulong FileSize,
    ulong FileHash)
{
    public const int Size = 24;

    public static StoreFileEntry Parse(ReadOnlySpan<byte> data, int offset)
    {
        var rec = data.Slice(offset, Size);
        return new StoreFileEntry(
            (AssetType)Le.U32(rec, 0),
            Le.U32(rec, 4),
            Le.U64(rec, 8),
            Le.U64(rec, 16));
    }
}

/// <summary>One 16-byte entry of the FPAK hash index (secB): (u64 hash, u64 index in asset-index range).</summary>
public readonly record struct HashIndexEntry(ulong Hash, ulong Index)
{
    public const int Size = 16;
    public static HashIndexEntry Parse(ReadOnlySpan<byte> data, int offset) =>
        new(Le.U64(data, offset), Le.U64(data, offset + 8));
}

/// <summary>A directory section stored at the tail of an FPAK (FCKS / FGL2 / FMS1 ...).</summary>
public readonly record struct PackSection(string Tag, ulong Offset, ulong Size)
{
    public const int EntrySize = 24; // tag(4) + pad(4) + offset(8) + size(8)
}

/// <summary>Build metadata carried by the four special strings at the end of the name table.</summary>
public sealed class PackBuildInfo
{
    /// <summary>e.g. "ferrite-cook/3 cooked-format/1 mesh-format/1 collision-format/1"</summary>
    public string CookInfo { get; init; } = "";
    /// <summary>e.g. git commit "90d66a6e90951e449b5ba0a6a3a450a3910d7383"</summary>
    public string Commit { get; init; } = "";
    /// <summary>e.g. "data-only"</summary>
    public string Mode { get; init; } = "";
    /// <summary>The full "Prefab=1,Scene=2,..." type enum string.</summary>
    public string TypeEnum { get; init; } = "";

    public override string ToString() =>
        $"cook: {CookInfo}\ncommit: {Commit}\nmode: {Mode}\ntypeEnum: {TypeEnum}";
}