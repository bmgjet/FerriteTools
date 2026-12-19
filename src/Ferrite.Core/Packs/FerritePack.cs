namespace Ferrite.Core;

/// <summary>
/// Reader for Ferrite pack archives (FPAK v6) — client.fpack / server.fpack.
/// </summary>
/// <remarks>
/// File layout (all offsets from the reverse-engineered validator in RustClient.exe @ 0x2E52751
/// and confirmed empirically against the shipped client/server packs):
/// <code>
/// [0x0000] header (0x90 bytes, see PackHeader)
/// [secA  ] asset table:      AssetCount × 120-byte AssetRecord
/// [secB  ] hash index:       HashIndexCount × 16-byte HashIndexEntry
/// [secE  ] store file index: FileIndexCount × 24-byte StoreFileEntry (+ 8-byte zero trailer)
/// [secC  ] name offsets:     NameCount × u32 (offset into secD; 0 = empty name)
/// [secD  ] string blob:      StringBlobLength bytes of concatenated (non-terminated) strings
/// [secs  ] directory sections (FCKS / FGL2 / FMS1), each listed in the footer directory
/// [dir   ] footer: count × 24-byte (tag[4] pad[4] offset u64 size u64), then
///          u64 directoryOffset, u32 directoryCount, "FPXT" (final 4 bytes of the file)
/// </code>
/// Sections are laid out in ascending offset order; small zero gaps exist between some of them.
/// </remarks>
public sealed class FerritePack
{
    private readonly byte[] _data;

    public PackHeader Header { get; }
    public IReadOnlyList<PackSection> Sections { get; }
    public PackBuildInfo BuildInfo { get; }

    /// <summary>Number of asset records (secA).</summary>
    public long AssetCount => (long)Header.AssetCount;
    /// <summary>Number of store-file index entries (secE).</summary>
    public long StoreFileCount => (long)Header.FileIndexCount;

    private FerritePack(byte[] data)
    {
        _data = data;
        Header = PackHeader.Parse(data);
        Validate();
        Sections = ReadDirectory();
        BuildInfo = ReadBuildInfo();
    }

    public static FerritePack Open(string path) => FromBytes(File.ReadAllBytes(path));

    public static FerritePack FromStream(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return FromBytes(ms.ToArray());
    }

    public static FerritePack FromBytes(byte[] data) => new(data);

    /// <summary>Raw pack bytes.</summary>
    public ReadOnlyMemory<byte> Raw => _data;

    private void Validate()
    {
        long len = _data.Length;
        if (Header.FileSize > (ulong)len)
            throw new InvalidDataException($"FPAK declares size {Header.FileSize} but buffer is {len}");
        if (Header.HeaderSize > (ulong)len)
            throw new InvalidDataException("FPAK header size exceeds buffer");

        void CheckSection(ulong off, ulong count, ulong stride, string name)
        {
            if (off is 0 or > 0x7FFFFFFF) throw new InvalidDataException($"{name} offset {off} out of range");
            if (off % 8 != 0) throw new InvalidDataException($"{name} offset {off} not 8-aligned");
            if (count > 0x7FFFFFFF) throw new InvalidDataException($"{name} count {count} out of range");
            if ((long)len - (long)(count * stride) < (long)off)
                throw new InvalidDataException($"{name} region [{off} .. +{count * stride}) exceeds buffer ({len})");
        }

        CheckSection(Header.AssetTableOffset, Header.AssetCount, AssetRecord.Size, "secA(assetTable)");
        CheckSection(Header.HashIndexOffset, Header.HashIndexCount, HashIndexEntry.Size, "secB(hashIndex)");
        CheckSection(Header.NameOffsetsOffset, Header.NameCount, 4, "secC(nameOffsets)");
        CheckSection(Header.FileIndexOffset, Header.FileIndexCount, StoreFileEntry.Size, "secE(fileIndex)");

        if (Header.StringBlobOffset > (ulong)len || Header.StringBlobOffset + Header.StringBlobLength > (ulong)len)
            throw new InvalidDataException("secD(stringBlob) exceeds buffer");

        // footer sanity
        if (len < 16 || Le.Magic4(_data, (int)len - 4) != "FPXT")
            throw new InvalidDataException("missing FPXT footer magic");
    }

    private IReadOnlyList<PackSection> ReadDirectory()
    {
        int len = _data.Length;
        uint count = Le.U32(_data, len - 8);
        ulong dirOffset = Le.U64(_data, len - 16);
        if (dirOffset + count * PackSection.EntrySize > (ulong)len)
            throw new InvalidDataException("directory out of bounds");
        var list = new List<PackSection>((int)count);
        for (uint i = 0; i < count; i++)
        {
            int p = (int)(dirOffset + i * (ulong)PackSection.EntrySize);
            string tag = Le.Magic4(_data, p);
            ulong off = Le.U64(_data, p + 8);
            ulong size = Le.U64(_data, p + 16);
            list.Add(new PackSection(tag, off, size));
        }
        return list;
    }

    private PackBuildInfo ReadBuildInfo()
    {
        string Get(uint idx) => idx < (uint)Header.NameCount ? GetAssetName((int)idx) : "";
        var si = Header.SpecialStringIndices;
        return new PackBuildInfo
        {
            CookInfo = Get(si[0]),
            Commit = Get(si[1]),
            Mode = Get(si[2]),
            TypeEnum = Get(si[3]),
        };
    }

    /// <summary>Parses asset record <paramref name="index"/> (0-based) from secA.</summary>
    public AssetRecord GetAsset(long index)
    {
        if ((uint)index >= (uint)AssetCount) throw new ArgumentOutOfRangeException(nameof(index));
        return AssetRecord.Parse(_data, (int)(Header.AssetTableOffset + (ulong)index * AssetRecord.Size));
    }

    /// <summary>Enumerates all asset records.</summary>
    public IEnumerable<AssetRecord> Assets()
    {
        for (long i = 0; i < AssetCount; i++) yield return GetAsset(i);
    }

    /// <summary>Parses store-file entry <paramref name="index"/> from secE.</summary>
    public StoreFileEntry GetStoreFile(long index)
    {
        if ((uint)index >= (uint)StoreFileCount) throw new ArgumentOutOfRangeException(nameof(index));
        return StoreFileEntry.Parse(_data, (int)(Header.FileIndexOffset + (ulong)index * StoreFileEntry.Size));
    }

    public IEnumerable<StoreFileEntry> StoreFiles()
    {
        for (long i = 0; i < StoreFileCount; i++) yield return GetStoreFile(i);
    }

    /// <summary>Parses hash-index entry <paramref name="index"/> from secB.</summary>
    public HashIndexEntry GetHashIndex(long index)
    {
        if ((uint)index >= (uint)Header.HashIndexCount) throw new ArgumentOutOfRangeException(nameof(index));
        return HashIndexEntry.Parse(_data, (int)(Header.HashIndexOffset + (ulong)index * HashIndexEntry.Size));
    }

    public IEnumerable<HashIndexEntry> HashIndex()
    {
        for (long i = 0; i < (long)Header.HashIndexCount; i++) yield return GetHashIndex(i);
    }

    /// <summary>
    /// Returns the name for a secC name index. Strings in secD are concatenated without
    /// terminators; the length of name i is (nextOffset - offset). Offset 0 means "empty".
    /// </summary>
    public string GetAssetName(long nameIndex)
    {
        if ((uint)nameIndex >= (uint)Header.NameCount) throw new ArgumentOutOfRangeException(nameof(nameIndex));
        uint off = Le.U32(_data, (int)(Header.NameOffsetsOffset + (ulong)nameIndex * 4));
        if (off == 0) return "";
        // secC is monotonic non-decreasing: binary search for the first j > nameIndex with val[j] > off
        int lo = (int)nameIndex + 1, hi = (int)Header.NameCount;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            uint v = Le.U32(_data, (int)(Header.NameOffsetsOffset + (ulong)mid * 4));
            if (v > off) hi = mid; else lo = mid + 1;
        }
        uint end = lo < (int)Header.NameCount
            ? Le.U32(_data, (int)(Header.NameOffsetsOffset + (ulong)lo * 4))
            : (uint)Header.StringBlobLength;
        if (end <= off) return "";
        int start = (int)(Header.StringBlobOffset + off);
        return System.Text.Encoding.UTF8.GetString(_data, start, (int)(end - off));
    }

    /// <summary>Bytes of a directory section (FCKS / FGL2 / FMS1 ...).</summary>
    public ReadOnlyMemory<byte> GetSectionData(string tag)
    {
        foreach (var s in Sections)
            if (s.Tag == tag)
                return _data.AsMemory((int)s.Offset, (int)s.Size);
        throw new KeyNotFoundException($"section '{tag}' not found (have: {string.Join(", ", Sections.Select(x => x.Tag))})");
    }

    public bool HasSection(string tag) => Sections.Any(s => s.Tag == tag);

    /// <summary>Decodes the FCKS section (Brotli). Throws when the pack has no FCKS section.</summary>
    public FcksInfo DecodeFcks()
    {
        if (!HasSection("FCKS")) throw new InvalidOperationException("pack has no FCKS section");
        return FcksInfo.Decode(GetSectionData("FCKS"));
    }

    /// <summary>Lazily decoded FCKS stream, or null when the pack has no FCKS section.</summary>
    public FcksInfo? Fcks
    {
        get
        {
            if (!HasSection("FCKS")) return null;
            return _fcksCache ??= DecodeFcks();
        }
    }
    private FcksInfo? _fcksCache;

    /// <summary>
    /// Computes the store-relative path for a secE entry, e.g. (GpuTexture, 3269) →
    /// "gpu-texture/3269.fblk" (relative to the store root folder, e.g. data/content/store).
    /// </summary>
    public static string StorePathFor(StoreFileEntry entry)
    {
        string? folder = entry.Type.FolderName();
        if (folder is null) throw new InvalidOperationException($"type {entry.Type} has no store folder");
        return Path.Combine(folder, $"{entry.FileIndex:D4}.fblk");
    }
}