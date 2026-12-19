namespace Ferrite.Core;

/// <summary>One (id, offset) pair from an FCAB v3 bundle table.</summary>
public readonly record struct BundleTableEntry(int Slot, ulong Id, ulong Offset);

/// <summary>
/// FCAB — generic asset bundle container. Used for Prefab, Scene, Data, Model, ScriptIndex,
/// PrefabAttributes, LodChain, LodMeshes, AssetIndex (u16@6 carries the concrete AssetType).
/// Two container versions observed:
/// <list type="bullet">
/// <item><description><b>v1</b> (ScriptIndex, LodChain, PrefabAttributes, FGL2 section bundle):
/// header sizes 0x28/0x48/0x68; u64@0x10 = payload/section size; data follows the header.</description></item>
/// <item><description><b>v3</b> (Prefab, Scene, Data, Model): header size 0xD8; u64@0x18 is a constant
/// 224; from 0x20 a table of 16-byte (u64 id, u64 offset) pairs runs to the header end.
/// Ids are small integers (observed 1..1546), offsets point into the file. The exact id
/// semantics are TBD; offsets/sizes below are best-effort.</description></item>
/// </list>
/// </summary>
public sealed class BundleContainer : FerriteContainer
{
    public ulong F10 => U64At(0x10);
    public ulong F18 => Raw.Length >= 0x20 ? U64At(0x18) : 0;

    /// <summary>FCAB v3 bundle table entries (empty for v1).</summary>
    public IReadOnlyList<BundleTableEntry> Table { get; private set; } = [];

    internal static BundleContainer Create(byte[] data, ushort version, AssetType type, uint field08, uint headerSize)
    {
        var c = new BundleContainer
        {
            Magic = "FCAB",
            Version = version,
            Type = type,
            Field08 = field08,
            HeaderSize = headerSize,
            Raw = data,
        };

        var blobs = new List<ContainerBlob>();
        if (version >= 3 && headerSize >= 0x20)
        {
            // Scan (id, offset) pairs from 0x20 while they look valid.
            var table = new List<BundleTableEntry>();
            int pos = 0x20;
            int limit = (int)Math.Min((long)headerSize + 16, data.Length - 16);
            int slot = 0;
            while (pos + 16 <= limit)
            {
                ulong id = Le.U64(data, pos);
                ulong off = Le.U64(data, pos + 8);
                if (id > 0xFFFFF || off == 0 || off >= (ulong)data.Length) break;
                table.Add(new BundleTableEntry(slot++, id, off));
                pos += 16;
            }
            c.Table = table;

            // Best-effort blob ranges: sort offsets, each blob spans to the next higher offset.
            var ordered = table.OrderBy(t => t.Offset).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                ulong end = i + 1 < ordered.Count ? ordered[i + 1].Offset : (ulong)data.Length;
                if (end > ordered[i].Offset)
                    blobs.Add(new ContainerBlob(ordered[i].Slot, (long)ordered[i].Offset, (long)(end - ordered[i].Offset),
                        $"bundle-entry id={ordered[i].Id}"));
            }
        }
        else
        {
            // v1: single payload region after the header
            if (headerSize < data.Length)
                blobs.Add(new ContainerBlob(0, headerSize, data.Length - headerSize, "payload"));
        }
        c.Blobs = blobs;
        return c;
    }

    public override string DumpFields()
    {
        string tableDump = Table.Count == 0 ? "" :
            "\ntable (id, offset):\n" + string.Join("\n", Table.Select(t =>
                $"  [{t.Slot}] id={t.Id} offset=0x{t.Offset:X}"));
        return base.DumpFields() +
            $"f10={F10} f18={F18}\n" +
            $"blobs: {string.Join(", ", Blobs.Select(b => $"[{b.Index}] {b.Label} @0x{b.Offset:X} len {b.Length}"))}\n" +
            tableDump + "\n";
    }
}