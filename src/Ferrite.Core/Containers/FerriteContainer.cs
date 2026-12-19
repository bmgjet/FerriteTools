namespace Ferrite.Core;

/// <summary>A payload region inside a container file.</summary>
public readonly record struct ContainerBlob(int Index, long Offset, long Length, string Label);

/// <summary>
/// Base class for Ferrite container files (.fblk blocks and pack sections).
/// Common header (observed across all magics):
/// <code>
/// +0x00  u32  magic ("FACL", "FCAB", "FGTX", "FMSH", "FTEX", "FTXT", "FCLP", "FRMS", "FMTL", "FCOL", "FVCL")
/// +0x04  u16  container version
/// +0x06  u16  asset type (AssetType enum — confirmed via writer code: FACL=16, FGTX=14, FCOL=7/21/22, ...)
/// +0x08  u32  per-type field (blob count / flags; for FCLP this is the header size)
/// +0x0C  u32  header size (0 for FCLP)
/// </code>
/// </summary>
public abstract class FerriteContainer
{
    public required string Magic { get; init; }
    public required ushort Version { get; init; }
    public required AssetType Type { get; init; }
    public required uint Field08 { get; init; }
    public required uint HeaderSize { get; init; }
    public required ReadOnlyMemory<byte> Raw { get; init; }

    public ReadOnlySpan<byte> Header => Raw.Span.Slice(0, (int)Math.Min(HeaderSize, Raw.Length));
    public ReadOnlySpan<byte> Payload => Raw.Span.Slice((int)Math.Min(HeaderSize, Raw.Length));

    /// <summary>Reads any u64 from the raw file at an absolute offset (bounds-checked).</summary>
    public ulong U64At(long offset) =>
        offset >= 0 && offset + 8 <= Raw.Length ? Le.U64(Raw.Span, (int)offset) : throw new ArgumentOutOfRangeException(nameof(offset));

    public uint U32At(long offset) =>
        offset >= 0 && offset + 4 <= Raw.Length ? Le.U32(Raw.Span, (int)offset) : throw new ArgumentOutOfRangeException(nameof(offset));

    public ushort U16At(long offset) =>
        offset >= 0 && offset + 2 <= Raw.Length ? Le.U16(Raw.Span, (int)offset) : throw new ArgumentOutOfRangeException(nameof(offset));

    /// <summary>Payload blobs found in this container (best-effort; semantics documented per type).</summary>
    public virtual IReadOnlyList<ContainerBlob> Blobs { get; protected set; } = [];

    /// <summary>Dumps the raw header as u16/u32/u64 fields for inspection.</summary>
    public virtual string DumpFields()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"magic={Magic} version={Version} type={Type}({(ushort)Type}) field08={Field08} headerSize=0x{HeaderSize:X}");
        int end = (int)Math.Min(HeaderSize, Raw.Length);
        for (int o = 0x10; o + 8 <= end; o += 8)
        {
            ulong v = Le.U64(Raw.Span, o);
            sb.AppendLine($"  u64@0x{o:X2} = {v} (0x{v:X})");
        }
        return sb.ToString();
    }

    /// <summary>Scans the payload for known embedded markers (OggS audio, RIFF video, PNG, JPEG...).</summary>
    public IEnumerable<(long Offset, string Marker)> ScanMarkers()
    {
        (byte[] Magic, string Name)[] markers =
        [
            ("OggS"u8.ToArray(), "OggS (Vorbis/Opus stream)"),
            ([0x52, 0x49, 0x46, 0x46], "RIFF"),
            ([0x1A, 0x45, 0xDF, 0xA3], "EBML/WebM"),
            ([0x89, 0x50, 0x4E, 0x47], "PNG"),
            ([0xFF, 0xD8, 0xFF], "JPEG"),
            ("vp8 "u8.ToArray(), "vp8"),
            ("DRAC"u8.ToArray(), "DRAC"),
        ];
        ReadOnlyMemory<byte> data = Raw;
        int start = (int)Math.Min(HeaderSize, data.Length);
        foreach (var (magic, name) in markers)
        {
            int searchFrom = start;
            while (searchFrom < data.Length)
            {
                int idx = data.Span.Slice(searchFrom).IndexOf(magic);
                if (idx < 0) break;
                yield return (searchFrom + idx, name);
                searchFrom += idx + 1;
            }
        }
    }

    /// <summary>Detects and loads a container from raw bytes.</summary>
    public static FerriteContainer Load(ReadOnlySpan<byte> data)
    {
        if (data.Length < 16) throw new InvalidDataException("container too small");
        string magic = Le.Magic4(data, 0);
        ushort version = Le.U16(data, 4);
        ushort typeRaw = Le.U16(data, 6);
        uint field08 = Le.U32(data, 8);
        uint headerSize = Le.U32(data, 0x0C);

        // FCLP stores its header size at u32@8 instead of u32@0xC
        if (magic == "FCLP") headerSize = field08;
        if (headerSize == 0 || headerSize > data.Length) headerSize = 0;

        AssetType type = typeRaw is > 0 and <= 26 ? (AssetType)typeRaw : AssetType.Prefab;
        byte[] copy = data.ToArray();

        return magic switch
        {
            "FACL" => AudioClipContainer.Create(copy, version, type, field08, headerSize),
            "FTXT" => TextContainer.Create(copy, version, type, field08, headerSize),
            "FCAB" => BundleContainer.Create(copy, version, type, field08, headerSize),
            _ => GenericContainer.Create(copy, magic, version, type, field08, headerSize),
        };
    }

    /// <summary>True if the buffer starts with a known container magic.</summary>
    public static bool IsContainer(ReadOnlySpan<byte> data) =>
        data.Length >= 16 && FerriteMagics.ContainerMagics.Contains(Le.Magic4(data, 0));
}