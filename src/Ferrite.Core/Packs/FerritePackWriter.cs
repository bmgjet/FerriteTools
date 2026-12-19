namespace Ferrite.Core;

/// <summary>
/// Rebuilds an FPAK pack, optionally replacing directory sections (FCKS / FGL2 / FMS1 ...).
/// </summary>
/// <remarks>
/// Reconstruction strategy: the file is a sequence of regions —
/// <c>[0 .. firstChangedSection)</c> is copied verbatim; each section slot is emitted with its
/// (possibly replaced) content; inter-section gap bytes (observed zero padding) are copied
/// verbatim so alignment is preserved; the footer directory is rebuilt with recomputed
/// offsets/sizes; the header's declared file size is patched.
///
/// LIMITATIONS (v1):
/// - Head sections (secA..secE, string blob) are assumed untouched; replaced sections must be
///   tail directory sections (FCKS/FGL2/FMS1 style), which is the only observed layout.
/// - A replaced section's internal self-referential fields (e.g. the FCAB v1 header inside
///   FGL2 stores the whole section size at +0x10) are NOT auto-patched; supply consistent data.
/// - Asset payload data lives in FCKS (compressed; encoding not yet identified) — per-asset
///   rewriting is not supported yet, only whole-section replacement.
/// </remarks>
public sealed class FerritePackWriter
{
    private readonly FerritePack _pack;
    private readonly Dictionary<string, byte[]> _replacements = new(StringComparer.Ordinal);

    public FerritePackWriter(FerritePack pack) => _pack = pack;

    /// <summary>Queue replacement bytes for a directory section (by tag, e.g. "FGL2").</summary>
    public FerritePackWriter ReplaceSection(string tag, byte[] newData)
    {
        if (!_pack.HasSection(tag))
            throw new KeyNotFoundException($"section '{tag}' not present in pack");
        _replacements[tag] = newData ?? throw new ArgumentNullException(nameof(newData));
        return this;
    }

    private sealed class Entry
    {
        public string Tag = "";
        public ulong Offset;
        public ulong Size;
    }

    /// <summary>Produces the rebuilt pack bytes.</summary>
    public byte[] ToBytes()
    {
        ReadOnlySpan<byte> src = _pack.Raw.Span;
        int len = src.Length;

        uint dirCount = Le.U32(src, len - 8);
        int dirOffset = (int)Le.U64(src, len - 16);

        var entries = new List<Entry>((int)dirCount);
        for (uint i = 0; i < dirCount; i++)
        {
            int p = dirOffset + (int)i * PackSection.EntrySize;
            entries.Add(new Entry
            {
                Tag = Le.Magic4(src, p),
                Offset = Le.U64(src, p + 8),
                Size = Le.U64(src, p + 16),
            });
        }
        entries.Sort((a, b) => a.Offset.CompareTo(b.Offset));

        int firstChanged = -1;
        for (int i = 0; i < entries.Count; i++)
            if (_replacements.ContainsKey(entries[i].Tag)) { firstChanged = i; break; }

        if (firstChanged < 0)
            return src.ToArray(); // nothing replaced → byte-identical

        int firstChangedStart = (int)entries[firstChanged].Offset;
        using var ms = new MemoryStream(len + 4096);
        ms.Write(src.Slice(0, firstChangedStart));

        int origCursor = firstChangedStart;   // cursor in ORIGINAL coordinates
        ulong nextEnd = entries[firstChanged].Offset + entries[firstChanged].Size; // running end in OUTPUT coordinates

        for (int i = firstChanged; i < entries.Count; i++)
        {
            Entry e = entries[i];
            int secStart = (int)e.Offset;
            int origSize = (int)e.Size;

            // gap between previous consumed position and this section (original padding bytes)
            int gap = secStart - origCursor;
            if (gap > 0)
            {
                if (i > firstChanged) e.Offset = nextEnd + (ulong)gap;
                ms.Write(src.Slice(origCursor, gap));
                nextEnd += (ulong)gap;
            }
            else if (i > firstChanged)
            {
                e.Offset = nextEnd;
            }

            byte[] content = _replacements.TryGetValue(e.Tag, out byte[]? rep)
                ? rep
                : src.Slice(secStart, origSize).ToArray();
            ms.Write(content);
            e.Size = (ulong)content.Length;
            nextEnd = e.Offset + e.Size;
            origCursor = secStart + origSize;
        }

        // trailing gap between last section and the directory
        if (dirOffset > origCursor)
            ms.Write(src.Slice(origCursor, dirOffset - origCursor));

        // rebuild directory: each entry = tag(4) + pad(4) + offset(8) + size(8) = 24 bytes
        int newDirOffset = (int)ms.Length;
        Span<byte> tmp = stackalloc byte[8];
        Span<byte> pad = stackalloc byte[4]; // zeros
        Span<byte> tag = stackalloc byte[4];
        tmp.Clear();
        foreach (Entry e in entries)
        {
            for (int k = 0; k < 4; k++) tag[k] = (byte)e.Tag[k];
            ms.Write(tag);
            ms.Write(pad);
            Le.P64(tmp, 0, e.Offset);
            ms.Write(tmp);
            Le.P64(tmp, 0, e.Size);
            ms.Write(tmp);
        }
        Le.P64(tmp, 0, (ulong)newDirOffset);
        ms.Write(tmp);
        Le.P32(tmp, 0, (uint)entries.Count);
        ms.Write(tmp.Slice(0, 4));
        tag[0] = (byte)'F'; tag[1] = (byte)'P'; tag[2] = (byte)'X'; tag[3] = (byte)'T';
        ms.Write(tag);

        byte[] result = ms.ToArray();
        Le.P64(result, 0x10, (ulong)result.Length); // header.fileSize
        return result;
    }

    /// <summary>Writes the rebuilt pack to <paramref name="path"/>.</summary>
    public void Write(string path) => File.WriteAllBytes(path, ToBytes());
}