namespace Ferrite.Core;

/// <summary>
/// Rewrite support for Ferrite container files.
/// Operations splice new bytes into the original file. When the replacement size differs
/// from the original region, type-specific header size fields may need patching — the
/// dedicated Replace* methods handle the known cases; <see cref="ReplaceRegion"/> is the
/// raw primitive.
/// </summary>
public static class ContainerWriter
{
    /// <summary>Inserts <paramref name="newData"/> at <paramref name="offset"/>, shifting the tail (no bytes removed).</summary>
    public static byte[] InsertAt(ReadOnlySpan<byte> original, long offset, ReadOnlySpan<byte> newData)
    {
        if (offset < 0 || offset > original.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        var result = new byte[original.Length + newData.Length];
        int i = 0;
        original.Slice(0, (int)offset).CopyTo(result.AsSpan(i)); i += (int)offset;
        newData.CopyTo(result.AsSpan(i)); i += newData.Length;
        original.Slice((int)offset, original.Length - (int)offset).CopyTo(result.AsSpan(i));
        return result;
    }

    /// <summary>Replaces the region [offset, offset+length) with <paramref name="newData"/> (size may differ).</summary>
    public static byte[] ReplaceRegion(ReadOnlySpan<byte> original, long offset, long length, ReadOnlySpan<byte> newData)
    {
        if (offset < 0 || length < 0 || offset + length > original.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        var result = new byte[original.Length - length + newData.Length];
        int i = 0;
        original.Slice(0, (int)offset).CopyTo(result.AsSpan(i)); i += (int)offset;
        newData.CopyTo(result.AsSpan(i)); i += newData.Length;
        original.Slice((int)(offset + length), original.Length - (int)(offset + length)).CopyTo(result.AsSpan(i));
        return result;
    }

    /// <summary>
    /// Replaces the Ogg audio payload of an FACL container (region [Blob0Offset, EOF)).
    /// </summary>
    /// <param name="patchPayloadSize">Best guess: also update u64@0x10 (payload size) in the header.</param>
    public static byte[] ReplaceAudioPayload(AudioClipContainer audio, ReadOnlySpan<byte> oggData, bool patchPayloadSize = false)
    {
        long off = audio.Blob0Offset;
        if (off <= 0 || off >= audio.Raw.Length)
            throw new InvalidOperationException("audio container has no valid blob0 offset");
        byte[] result = ReplaceRegion(audio.Raw.Span, off, audio.Raw.Length - off, oggData);
        if (patchPayloadSize)
            Le.P64(result, 0x10, (ulong)oggData.Length);
        return result;
    }

    /// <summary>Replaces the text payload of an FTXT container.</summary>
    /// <param name="patchTotalSize">Best guess: also update u64@0x10 (≈ total size) in the header.</param>
    public static byte[] ReplaceTextPayload(TextContainer text, ReadOnlySpan<byte> textData, bool patchTotalSize = false)
    {
        long off = text.DataOffset;
        if (off <= 0 || off >= text.Raw.Length)
            throw new InvalidOperationException("text container has no valid data offset");
        long end = text.DataEnd > (ulong)off && text.DataEnd <= (ulong)text.Raw.Length ? (long)text.DataEnd : text.Raw.Length;
        byte[] result = ReplaceRegion(text.Raw.Span, off, end - off, textData);
        // keep DataEnd@0x20 consistent with the new payload length when it was valid before
        if (text.DataEnd > (ulong)off)
            Le.P64(result, 0x20, (ulong)(off + textData.Length));
        if (patchTotalSize)
            Le.P64(result, 0x10, (ulong)result.Length);
        return result;
    }

    /// <summary>
    /// Replaces one FCAB v3 bundle entry (by table slot). v1 supports same-length replacement —
    /// size changes require rebuilding the table and shifting subsequent data (the semantics of
    /// inter-entry padding are still TBD); use <see cref="ReplaceRegion"/> for raw splices.
    /// </summary>
    public static byte[] ReplaceBundleEntry(BundleContainer bundle, int slot, ReadOnlySpan<byte> newData)
    {
        BundleTableEntry entry = default;
        bool found = false;
        foreach (var t in bundle.Table)
            if (t.Slot == slot) { entry = t; found = true; break; }
        if (!found) throw new InvalidOperationException($"bundle slot {slot} not found");

        var ordered = bundle.Table.OrderBy(t => t.Offset).ToList();
        int idx = ordered.FindIndex(t => t.Slot == slot);
        ulong end = idx + 1 < ordered.Count ? ordered[idx + 1].Offset : (ulong)bundle.Raw.Length;
        if (end <= entry.Offset) end = (ulong)bundle.Raw.Length;
        long len = (long)(end - entry.Offset);

        if (newData.Length != len)
            throw new NotSupportedException(
                $"FCAB v3 entry size change is not supported yet (region len {len}, new {newData.Length}). " +
                "Use same-size data, or ReplaceRegion for a raw splice.");
        return ReplaceRegion(bundle.Raw.Span, (long)entry.Offset, len, newData);
    }
}