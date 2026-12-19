namespace Ferrite.Core;

/// <summary>
/// Fallback container for magics without a dedicated reader (FGTX, FMSH, FTEX, FCLP,
/// FRMS, FMTL, FCOL, FVCL, ...). Exposes the raw header fields, marker scan and the raw
/// payload region after the header.
/// </summary>
public sealed class GenericContainer : FerriteContainer
{
    internal static GenericContainer Create(byte[] data, string magic, ushort version, AssetType type, uint field08, uint headerSize)
    {
        var c = new GenericContainer
        {
            Magic = magic,
            Version = version,
            Type = type,
            Field08 = field08,
            HeaderSize = headerSize,
            Raw = data,
        };
        var blobs = new List<ContainerBlob>();
        int hs = (int)Math.Min(headerSize, data.Length);
        if (hs < data.Length)
            blobs.Add(new ContainerBlob(0, hs, data.Length - hs, "raw-payload"));
        // marker-derived blobs (e.g. embedded OggS) are surfaced via ScanMarkers() instead
        c.Blobs = blobs;
        return c;
    }

    public override string DumpFields() => base.DumpFields() +
        $"blobs: {string.Join(", ", Blobs.Select(b => $"[{b.Index}] {b.Label} @0x{b.Offset:X} len {b.Length}"))}\n" +
        $"markers: {string.Join(", ", ScanMarkers().Take(8).Select(m => $"{m.Marker}@0x{m.Offset:X}"))}\n";
}