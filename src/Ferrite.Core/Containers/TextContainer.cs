using System.Text;

namespace Ferrite.Core;

/// <summary>
/// FTXT — Text asset container (.fblk in store/text). Payloads observed: JSON documents
/// (e.g. localization/achievement text).
/// Header layout from sample files:
/// <code>
/// +0x10 u64 totalSize?      (≈ file size; exact meaning TBD)
/// +0x18 u64 dataOffset      (file offset of the text payload — verified: JSON starts here)
/// +0x20 u64 dataEnd?        (candidate end of the primary text; TBD)
/// +0x28 u64 f28             (TBD)
/// +0x30 u64 f30             (TBD; observed 16)
/// </code>
/// </summary>
public sealed class TextContainer : FerriteContainer
{
    public ulong TotalSize => U64At(0x10);
    public long DataOffset => (long)U64At(0x18);
    public ulong DataEnd => U64At(0x20);
    public ulong F28 => U64At(0x28);
    public ulong F30 => U64At(0x30);

    /// <summary>Primary text payload as UTF-8 (best-effort bounds).</summary>
    public string? Text
    {
        get
        {
            long start = DataOffset;
            if (start <= 0 || start >= Raw.Length) return null;
            long end = DataEnd > (ulong)start && DataEnd <= (ulong)Raw.Length ? (long)DataEnd : Raw.Length;
            return Encoding.UTF8.GetString(Raw.Span.Slice((int)start, (int)(end - start)));
        }
    }

    internal static TextContainer Create(byte[] data, ushort version, AssetType type, uint field08, uint headerSize)
    {
        var c = new TextContainer
        {
            Magic = "FTXT",
            Version = version,
            Type = type,
            Field08 = field08,
            HeaderSize = headerSize,
            Raw = data,
        };
        var blobs = new List<ContainerBlob>();
        long start = c.DataOffset;
        if (start > 0 && start < data.Length)
        {
            long end = c.DataEnd > (ulong)start && c.DataEnd <= (ulong)data.Length ? (long)c.DataEnd : data.Length;
            blobs.Add(new ContainerBlob(0, start, end - start, "text"));
            if (end < data.Length)
                blobs.Add(new ContainerBlob(1, end, data.Length - end, "trailing-data"));
        }
        c.Blobs = blobs;
        return c;
    }

    public override string DumpFields() => base.DumpFields() +
        $"totalSize={TotalSize} dataOffset=0x{DataOffset:X} dataEnd={DataEnd} f28={F28} f30={F30}\n" +
        $"blobs: {string.Join(", ", Blobs.Select(b => $"[{b.Index}] {b.Label} @0x{b.Offset:X} len {b.Length}"))}\n";
}