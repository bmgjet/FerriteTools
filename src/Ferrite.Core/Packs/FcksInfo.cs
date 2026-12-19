using System.IO.Compression;

namespace Ferrite.Core;

/// <summary>
/// Decoded FCKS section of an FPAK pack.
/// </summary>
/// <remarks>
/// FCKS ("Ferrite CHunked/Cooked Key Store") layout — cracked via Brotli decompression
/// (the client statically links the full Brotli encoder/decoder API; confirmed by RustClient.exe strings):
/// <code>
/// +0x00  "FCKS" magic
/// +0x04  u32  format version (observed: 9)
/// +0x08  u64  uncompressed size (exact — decoded stream length must equal it)
/// +0x0C  u32  reserved/unknown
/// +0x10  Brotli compressed stream
/// </code>
/// The decoded stream holds compact cooked-asset records referenced by secA asset records:
/// <c>DataOffset (X)</c> is the <b>16-aligned</b> byte offset (all 321,835 observed non-zero X values are
/// multiples of 16) into a dense entry-table region spanning 80..~3.8 MB. Entries repeat a unit of roughly
/// [f32 ≈19.609][zero bytes][u32 0x1E=30][16-byte entropy/hash] — the u32 value 30 appears within 32 bytes
/// of 91% of sampled records. X=0 for meta types (StringPool, ScriptIndex, AssetIndex, LodMeshes,
/// PrefabAttributes, TerrainData) and some other records. Assets sharing an identical 64-byte content
/// hash share the same X and V (dedup verified on 245/245 multi-member groups). Y (DataSize) is the
/// logical asset size, NOT a length within this stream.
/// Heavy payloads (meshes, pixels, audio) live in the store .fblk files; FCKS holds the compact cooked
/// side (references, hashes, names, LOD params) — it also contains readable strings (animation clip
/// names like "dismount (1)", collider names like "collisionrot2", cook metadata).
/// </remarks>
public sealed class FcksInfo
{
    public uint Version { get; }
    /// <summary>Uncompressed size declared in the FCKS header (u64@0x08).</summary>
    public ulong DeclaredSize { get; }
    /// <summary>The Brotli-decoded stream.</summary>
    public byte[] Data { get; }

    internal FcksInfo(uint version, ulong declaredSize, byte[] data)
    {
        Version = version;
        DeclaredSize = declaredSize;
        Data = data;
    }

    /// <summary>Decodes an FCKS section (Brotli stream starting at +0x10).</summary>
    public static FcksInfo Decode(ReadOnlyMemory<byte> section)
    {
        ReadOnlySpan<byte> s = section.Span;
        if (s.Length < 0x10) throw new InvalidDataException("FCKS section too small");
        if (Le.Magic4(s, 0) != "FCKS") throw new InvalidDataException("section is not FCKS");
        uint version = Le.U32(s, 4);
        ulong declared = Le.U64(s, 8);

        using var input = new MemoryStream(s.Slice(0x10).ToArray(), writable: false);
        using var brotli = new BrotliStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream(declared > 0 && declared < int.MaxValue ? (int)declared : 1 << 20);
        brotli.CopyTo(output);
        byte[] data = output.ToArray();

        if ((ulong)data.Length != declared)
            throw new InvalidDataException(
                $"FCKS decoded size {data.Length} != declared {declared} (corrupt or unknown variant)");
        return new FcksInfo(version, declared, data);
    }

    /// <summary>Bounds-checked slice of the decoded stream.</summary>
    public ReadOnlySpan<byte> Slice(long offset, int length)
    {
        if (offset < 0 || length < 0 || offset + length > Data.Length)
            throw new ArgumentOutOfRangeException(nameof(offset));
        return Data.AsSpan((int)offset, length);
    }

    public bool ContainsOffset(long offset) => offset >= 0 && offset < Data.Length;
}