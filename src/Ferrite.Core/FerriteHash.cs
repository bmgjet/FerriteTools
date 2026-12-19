using System.Buffers.Binary;
using System.IO.Hashing;

namespace Ferrite.Core;

/// <summary>
/// File integrity hashing for .fblk store files.
/// Verified against all 19,447 shipped client files (0 mismatches):
/// file hash = <b>XXH64 (default seed 0) over the file bytes excluding the trailing
/// 16-byte FBKT footer</b>, which equals both the secE store-file index hash and the
/// u64 stored in the FBKT footer itself.
/// The client (ferrite-cook) uses this hash; RustClient.exe's FBKT validator only
/// compares footers against the secE index and never recomputes it.
/// </summary>
public static class FerriteHash
{
    /// <summary>XXH64 (seed 0) of the file bytes with the trailing 16-byte FBKT footer excluded.</summary>
    public static ulong FileHash(ReadOnlySpan<byte> fileBytes)
    {
        if (fileBytes.Length < 16) throw new InvalidDataException("file too small for .fblk footer");
        return Hash(fileBytes[..^16]);
    }

    /// <summary>Plain XXH64 (default seed 0) of the given bytes.</summary>
    public static ulong Hash(ReadOnlySpan<byte> data) => XxHash64.HashToUInt64(data, 0);

    /// <summary>XXH64 with an explicit seed.</summary>
    public static ulong Hash(ReadOnlySpan<byte> data, long seed) => XxHash64.HashToUInt64(data, seed);

    /// <summary>Hash stored in the FBKT footer (u64 at file end − 8), or 0 when the file is too small.</summary>
    public static ulong FooterHash(ReadOnlySpan<byte> fileBytes)
        => fileBytes.Length >= 16 ? BinaryPrimitives.ReadUInt64LittleEndian(fileBytes[(fileBytes.Length - 8)..]) : 0;

    /// <summary>Writes a new XXH64 (footer-excluded) hash into the FBKT footer u64 slot.
    /// Returns false when the bytes do not end with an FBKT footer (nothing to patch).</summary>
    public static bool PatchFooterHash(Span<byte> fileBytes)
    {
        if (fileBytes.Length < 16) return false;
        if (Le.Magic4(fileBytes, fileBytes.Length - 16) != "FBKT") return false;
        ulong h = FileHash(fileBytes);
        BinaryPrimitives.WriteUInt64LittleEndian(fileBytes[(fileBytes.Length - 8)..], h);
        return true;
    }
}