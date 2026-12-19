namespace Ferrite.Core;

/// <summary>
/// Chain-aware rewriting of .fblk store files.
/// Replaces one container's bytes, rebuilds the container chain, and re-hashes the FBKT
/// footer (XXH64 over the footer-excluded bytes — the algorithm verified against all 19,447
/// shipped files). Container header offset fields (FACL blob0Offset @0x38, FTXT dataOffset/
/// dataEnd @0x18/0x20) are CONTAINER-RELATIVE, so untouched containers stay byte-identical
/// when one is replaced.
/// </summary>
public static class FblkWriter
{
    /// <summary>
    /// Replaces container <paramref name="index"/> with <paramref name="newContainerBytes"/>
    /// (same magic required), patches the new container's u64@0x10 size field to its length,
    /// rebuilds the file and re-hashes the FBKT footer.
    /// </summary>
    public static byte[] ReplaceContainer(byte[] fileBytes, int index, ReadOnlySpan<byte> newContainerBytes)
    {
        var fblk = FblkFile.Load(fileBytes);
        if ((uint)index >= (uint)fblk.Containers.Count)
            throw new ArgumentOutOfRangeException(nameof(index), $"container {index} not in chain (file has {fblk.Containers.Count})");
        var c = fblk.Containers[index];
        if (newContainerBytes.Length < 16 || Le.Magic4(newContainerBytes, 0) != c.Magic)
            throw new ArgumentException($"replacement container magic '{(newContainerBytes.Length >= 4 ? Le.Magic4(newContainerBytes, 0) : "?")}' != container magic '{c.Magic}'");

        byte[] nb = newContainerBytes.ToArray();
        Le.P64(nb, 0x10, (ulong)nb.Length); // keep the chain stride consistent with the new length

        byte[] result = ContainerWriter.ReplaceRegion(fileBytes, c.Offset, c.Size, nb);
        FerriteHash.PatchFooterHash(result);
        return result;
    }

    /// <summary>
    /// Recomputes and patches the FBKT footer hash of an already-edited file (in memory).
    /// Returns false when the file has no FBKT footer.
    /// </summary>
    public static bool Rehash(byte[] fileBytes) => FerriteHash.PatchFooterHash(fileBytes);
}