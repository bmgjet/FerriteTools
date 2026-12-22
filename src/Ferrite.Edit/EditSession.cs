using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Ferrite.Content;
using Ferrite.Content.Format;
using Ferrite.Core;
using Ferrite.Export;

namespace Ferrite.Edit;

/// <summary>Current metadata of one entry, including edits staged in this session.</summary>
public readonly record struct EntryState(
    string PackFile, int Index, string Path, AssetId Id, CookedKind Kind, PackEntryFlags Flags,
    byte[] BlobHash, long BlobOffset, long BlobLength, uint BlobFile)
{
    public bool IsTombstone => (Flags & PackEntryFlags.Tombstone) != 0;
    public bool IsBucket => BlobFile < PackFormat.MaxBuckets;
    public bool IsEmbedded => BlobFile == PackFormat.ThisPack;
    public bool IsOwnFile => BlobFile == PackFormat.OwnFile;
    public bool IsEdited { get; init; }
    public string BlobHashHex => Convert.ToHexString(BlobHash).ToLowerInvariant();
}

/// <summary>Result of <see cref="EditSession.Materialize"/>.</summary>
public sealed record OverlaySummary(int PacksWritten, int StoreFilesWritten, int FilesLinked, int FilesCopied);

/// <summary>
/// Overlay editor over a Ferrite content folder. Edits are staged in memory and written by
/// <see cref="Materialize"/> as a content folder with hardlinks/copies for untouched files.
/// Bucket edits handle shared containers (append before the FBKT footer) and exclusive containers
/// (in-place splice + offset shifts), and patch the bucket file table (Length + Stamp) in every pack
/// referencing that bucket (e.g. both client.fpack and server.fpack).
/// </summary>
public sealed class EditSession : IDisposable
{
    public const int EntrySize = 120;
    public const int BucketEntrySize = 24;

    readonly FerriteStore _store;
    readonly Dictionary<string, byte[]> _packBytes = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, byte[]> _storeFiles = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<(string Pack, int Entry), byte[]> _editedBlobs = new();

    EditSession(FerriteStore store)
    {
        _store = store;
        ContentDir = Path.GetFullPath(store.ContentDir);
        StorePath = Path.GetFullPath(store.StorePath);
    }

    public static EditSession Open(string contentDirOrGameDir)
        => new(FerriteStore.Open(ResolveContentDir(contentDirOrGameDir)));

    public static string ResolveContentDir(string dir)
    {
        foreach (var c in new[] { dir, Path.Combine(dir, "data", "content"), Path.Combine(dir, "content") })
            if (Directory.Exists(c) && Directory.EnumerateFiles(c, "*.fpack").Any()) return Path.GetFullPath(c);
        throw new ArgumentException($"no *.fpack content packs in '{dir}' (or its data\\content)");
    }

    public string ContentDir { get; }
    public string StorePath { get; }
    public FerriteStore Store => _store;
    public bool HasChanges => _packBytes.Count > 0 || _storeFiles.Count > 0;
    public int EditedEntryCount => _editedBlobs.Count;
    public IEnumerable<string> ModifiedPackFiles => _packBytes.Keys;
    public IEnumerable<string> ModifiedStoreFiles => _storeFiles.Keys;

    public static string PackFileName(ContentPack pack) => Path.GetFileName(pack.Path);

    public bool IsEntryEdited(ContentPack pack, int index)
        => _editedBlobs.ContainsKey((PackFileName(pack), index));

    public void Dispose() => _store.Dispose();

    static string Printable(string magic)
        => new(magic.Select(ch => ch is >= (char)32 and < (char)127 ? ch : '?').ToArray());

    static int EntryBase(ContentPack pack, int index)
        => checked((int)pack.Header.Entries.Offset + index * EntrySize);

    static byte[] SliceClone(byte[] src, long offset, long length)
    {
        if (src == null || offset < 0 || offset > src.Length) return null;
        if (length < 0) length = 0;
        long avail = src.Length - offset;
        if (length > avail) length = avail;
        if (length == 0) return Array.Empty<byte>();
        byte[] result = new byte[length];
        Buffer.BlockCopy(src, (int)offset, result, 0, (int)length);
        return result;
    }

    static byte[] ReadFileRange(string path, long offset, long length)
    {
        if (length <= 0 || offset < 0) return Array.Empty<byte>();
        if (length > Array.MaxLength) throw new IOException("blob is too large to read into memory");
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (offset >= fs.Length) return null;
            long avail = fs.Length - offset;
            if (length > avail) length = avail;
            byte[] buf = new byte[length];
            fs.Position = offset;
            int done = 0;
            while (done < buf.Length)
            {
                int n = fs.Read(buf, done, buf.Length - done);
                if (n <= 0) break;
                done += n;
            }
            if (done == buf.Length) return buf;
            return buf.AsSpan(0, done).ToArray();
        }
        catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Current metadata of an entry (reads staged pack bytes if the pack was edited).</summary>
    public EntryState GetEntry(ContentPack pack, int index)
    {
        ArgumentNullException.ThrowIfNull(pack);
        if ((uint)index >= (uint)pack.EntryCount) throw new ArgumentOutOfRangeException(nameof(index));
        string pf = PackFileName(pack);
        var orig = pack.Entries[index];
        string path = _store.PathOf(pack, index) ?? "";
        if (_packBytes.TryGetValue(pf, out var pb))
        {
            int b = EntryBase(pack, index);
            return new EntryState(pf, index, path, orig.Id, (CookedKind)Le.U16(pb, b + 0x68),
                (PackEntryFlags)Le.U16(pb, b + 0x6A), pb.AsSpan(b + 0x18, 32).ToArray(),
                Le.I64(pb, b + 0x58), Le.I64(pb, b + 0x60), Le.U32(pb, b + 0x70))
            { IsEdited = _editedBlobs.ContainsKey((pf, index)) };
        }
        byte[] hash = new byte[32];
        orig.Blob.CopyTo(hash);
        return new EntryState(pf, index, path, orig.Id, orig.Kind, orig.Flags, hash,
            orig.BlobOffset, orig.BlobLength, orig.BlobFile)
        { IsEdited = _editedBlobs.ContainsKey((pf, index)) };
    }

    byte[] ReadBlobRange(ContentPack pack, int index, long maxBytes)
    {
        string pf = PackFileName(pack);
        if (_editedBlobs.TryGetValue((pf, index), out var eb))
            return SliceClone(eb, 0, Math.Min(Math.Max(0, maxBytes), eb.Length));
        var st = GetEntry(pack, index);
        if (st.IsTombstone || st.BlobLength <= 0) return null;
        long len = Math.Min(st.BlobLength, Math.Max(0, maxBytes));
        if (len == 0) return Array.Empty<byte>();
        if (st.IsEmbedded)
        {
            if (_packBytes.TryGetValue(pf, out var pb))
                return SliceClone(pb, st.BlobOffset, len);
            byte[] full = _store.ReadBlob(pack, index);
            return full == null ? null : SliceClone(full, 0, Math.Min(len, full.Length));
        }
        if (st.IsBucket)
        {
            string rel = BucketStore.RelativePath(st.Kind, st.BlobFile);
            if (_storeFiles.TryGetValue(rel, out var fb))
                return SliceClone(fb, st.BlobOffset, len);
            string bp = Path.Combine(StorePath, BucketStore.KindFolder(st.Kind), BucketStore.FileName(st.BlobFile));
            return ReadFileRange(bp, st.BlobOffset, len);
        }
        string hex = st.BlobHashHex;
        string ownRel = "blobs/" + hex[..2] + "/" + hex;
        if (_storeFiles.TryGetValue(ownRel, out var ob))
            return SliceClone(ob, 0, Math.Min(len, ob.Length));
        string op = Path.Combine(StorePath, "blobs", hex[..2], hex);
        return ReadFileRange(op, 0, len);
    }

    /// <summary>Reads the current (possibly edited) blob; null for tombstones or missing data.</summary>
    public byte[] ReadBlob(ContentPack pack, int index)
    {
        string pf = PackFileName(pack);
        if (_editedBlobs.TryGetValue((pf, index), out var eb)) return (byte[])eb.Clone();
        var st = GetEntry(pack, index);
        if (st.IsTombstone || st.BlobLength <= 0 || st.BlobLength > int.MaxValue) return null;
        return ReadBlobRange(pack, index, st.BlobLength);
    }

    /// <summary>First <paramref name="maxBytes"/> bytes of the current blob (cheap header reads).</summary>
    public byte[] ReadBlobPrefix(ContentPack pack, int index, int maxBytes)
        => ReadBlobRange(pack, index, Math.Max(0, maxBytes));

    byte[] PackBytes(ContentPack pack)
    {
        string pf = PackFileName(pack);
        if (!_packBytes.TryGetValue(pf, out var pb))
        {
            pb = File.ReadAllBytes(pack.Path);
            _packBytes[pf] = pb;
        }
        return pb;
    }

    static void PatchEntry(byte[] pb, ContentPack pack, int index, byte[] hash, long offset, long length)
    {
        int b = EntryBase(pack, index);
        hash.CopyTo(pb, b + 0x18);
        Le.P64(pb, b + 0x58, (ulong)offset);
        Le.P64(pb, b + 0x60, (ulong)length);
    }

    byte[] LoadBucketForEdit(string rel)
    {
        if (_storeFiles.TryGetValue(rel, out var bytes)) return bytes;
        string path = Path.Combine(StorePath, rel.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path)) throw new FileNotFoundException($"bucket file '{rel}' not found in the store", path);
        return File.ReadAllBytes(path);
    }

    static void PatchBucketFooter(byte[] bucketBytes)
    {
        if (!FerriteHash.PatchFooterHash(bucketBytes))
            throw new InvalidDataException("bucket file has no FBKT footer");
    }

    bool IsContainerReferencedByOther(string editedPackFile, int editedIndex, CookedKind kind, uint bucket, long start, long end)
    {
        foreach (var p in _store.Packs)
        {
            string pf = PackFileName(p);
            bool samePack = string.Equals(pf, editedPackFile, StringComparison.OrdinalIgnoreCase);
            if (!_packBytes.TryGetValue(pf, out var pb))
            {
                var entries = p.Entries;
                for (int i = 0; i < entries.Length; i++)
                {
                    if (samePack && i == editedIndex) continue;
                    var e = entries[i];
                    if (e.IsTombstone || e.Kind != kind || !e.InBucket || e.BlobFile != bucket) continue;
                    if (e.BlobOffset >= start && e.BlobOffset < end) return true;
                }
            }
            else
            {
                int count = p.EntryCount;
                for (int i = 0; i < count; i++)
                {
                    if (samePack && i == editedIndex) continue;
                    int b = EntryBase(p, i);
                    if ((Le.U16(pb, b + 0x6A) & (ushort)PackEntryFlags.Tombstone) != 0) continue;
                    if (Le.U16(pb, b + 0x68) != (ushort)kind) continue;
                    if (Le.U32(pb, b + 0x70) != bucket) continue;
                    long off = Le.I64(pb, b + 0x58);
                    if (off >= start && off < end) return true;
                }
            }
        }
        return false;
    }

    int FindBucketIndex(ContentPack p, CookedKind kind, uint bucket)
    {
        string pf = PackFileName(p);
        if (!_packBytes.TryGetValue(pf, out var pb))
        {
            var t = p.BucketFileTable;
            int lo = 0, hi = t.Length - 1;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                var b = t[mid];
                int cmp = b.Kind == kind ? b.Bucket.CompareTo(bucket) : ((ushort)b.Kind).CompareTo((ushort)kind);
                if (cmp == 0) return mid;
                if (cmp < 0) lo = mid + 1; else hi = mid - 1;
            }
            return -1;
        }
        long off = p.Header.BucketFiles.Offset;
        int count = (int)p.Header.BucketFiles.Count;
        int lo2 = 0, hi2 = count - 1;
        while (lo2 <= hi2)
        {
            int mid = lo2 + ((hi2 - lo2) >> 1);
            int b = checked((int)off + mid * BucketEntrySize);
            ushort k = Le.U16(pb, b);
            uint bu = Le.U32(pb, b + 4);
            int cmp = k == (ushort)kind ? bu.CompareTo(bucket) : k.CompareTo((ushort)kind);
            if (cmp == 0) return mid;
            if (cmp < 0) lo2 = mid + 1; else hi2 = mid - 1;
        }
        return -1;
    }

    static void ShiftBucketEntryOffsets(byte[] pb, ContentPack p, CookedKind kind, uint bucket, long fromOffset, long delta)
    {
        long off = p.Header.Entries.Offset;
        int count = p.EntryCount;
        for (int i = 0; i < count; i++)
        {
            int b = checked((int)off + i * EntrySize);
            if ((Le.U16(pb, b + 0x6A) & (ushort)PackEntryFlags.Tombstone) != 0) continue;
            if (Le.U16(pb, b + 0x68) != (ushort)kind) continue;
            if (Le.U32(pb, b + 0x70) != bucket) continue;
            long blobOffset = Le.I64(pb, b + 0x58);
            if (blobOffset >= fromOffset) Le.P64(pb, b + 0x58, (ulong)(blobOffset + delta));
        }
    }

    void UpdateBucketReferences(CookedKind kind, uint bucket, bool shift, long fromOffset, long delta, long length, ulong stamp)
    {
        foreach (var p in _store.Packs)
        {
            int bi = FindBucketIndex(p, kind, bucket);
            if (bi < 0) continue;
            byte[] pb = PackBytes(p);
            if (shift && delta != 0) ShiftBucketEntryOffsets(pb, p, kind, bucket, fromOffset, delta);
            int tableAbs = checked((int)p.Header.BucketFiles.Offset + bi * BucketEntrySize);
            Le.P64(pb, tableAbs + 8, (ulong)length);
            Le.P64(pb, tableAbs + 16, stamp);
        }
    }

    /// <summary>
    /// Replaces one entry's blob. Validates the 4-byte container magic against the old blob unless
    /// <paramref name="validateMagic"/> is false. Supports bucket entries and hash-addressed own-file
    /// entries; throws for embedded (ThisPack) entries.
    /// </summary>
    public void ReplaceBlob(ContentPack pack, int index, byte[] newBlob, bool validateMagic = true)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(newBlob);
        var st = GetEntry(pack, index);
        if (st.IsTombstone) throw new InvalidOperationException("entry is a tombstone");
        if (st.BlobLength <= 0) throw new InvalidOperationException("entry has no blob");
        if (st.IsEmbedded) throw new NotSupportedException("embedded pack blobs (BlobFile = ThisPack) aren't supported by the editor");
        if (newBlob.Length < 16) throw new InvalidDataException("a blob must be at least 16 bytes (container header)");
        if (validateMagic)
        {
            byte[] prefix = ReadBlobRange(pack, index, 4);
            if (prefix == null || prefix.Length < 4)
                throw new InvalidDataException($"couldn't read the current blob of '{st.Path}' to validate its magic; pass validateMagic:false to override");
            string oldMagic = Encoding.ASCII.GetString(prefix);
            string newMagic = Encoding.ASCII.GetString(newBlob, 0, 4);
            if (!string.Equals(oldMagic, newMagic, StringComparison.Ordinal))
                throw new InvalidDataException($"new blob magic '{Printable(newMagic)}' != the entry's container magic '{Printable(oldMagic)}'");
        }

        byte[] finalBlob = (byte[])newBlob.Clone();
        Le.P64(finalBlob, 0x10, (ulong)finalBlob.Length); // container size field = stored blob length
        byte[] hash = SHA256.HashData(finalBlob);
        string hashHex = Convert.ToHexString(hash).ToLowerInvariant();
        string pf = st.PackFile;
        if (st.IsBucket)
        {
            uint bucket = st.BlobFile;
            string rel = BucketStore.RelativePath(st.Kind, bucket);
            byte[] bucketBytes = LoadBucketForEdit(rel);
            var fblk = FblkFile.Load(bucketBytes);
            if (!fblk.HasFooter) throw new InvalidDataException($"bucket file {rel} has no FBKT footer");
            FblkContainer? found = null;
            foreach (var c in fblk.Containers)
                if (c.Offset == st.BlobOffset) { found = c; break; }
            if (found == null)
                throw new InvalidDataException($"bucket file {rel} has no container at offset 0x{st.BlobOffset:X} (entry '{st.Path}')");
            var oldC = found.Value;
            long oldStart = oldC.Offset, oldSize = oldC.Size;
            bool shared = IsContainerReferencedByOther(pf, index, st.Kind, bucket, oldStart, oldStart + oldSize);

            byte[] newBucket;
            long newOffset, delta = 0;
            bool inPlace = !shared;
            if (inPlace)
            {
                newOffset = oldStart;
                delta = finalBlob.Length - oldSize;
                newBucket = ContainerWriter.ReplaceRegion(bucketBytes, oldStart, oldSize, finalBlob);
                PatchBucketFooter(newBucket);
            }
            else
            {
                long footerOffset = bucketBytes.Length - PackFormat.BucketTrailerSize;
                newOffset = footerOffset;
                newBucket = ContainerWriter.ReplaceRegion(bucketBytes, footerOffset, 0, finalBlob);
                PatchBucketFooter(newBucket);
            }
            ulong stamp = FerriteHash.FileHash(newBucket);
            UpdateBucketReferences(st.Kind, bucket, inPlace, oldStart + oldSize, delta, newBucket.Length, stamp);
            byte[] packBytes = PackBytes(pack);
            PatchEntry(packBytes, pack, index, hash, newOffset, finalBlob.Length);
            _storeFiles[rel] = newBucket;
        }
        else
        {
            string ownRel = "blobs/" + hashHex[..2] + "/" + hashHex;
            _storeFiles[ownRel] = finalBlob;
            byte[] packBytes = PackBytes(pack);
            PatchEntry(packBytes, pack, index, hash, 0, finalBlob.Length);
        }
        _editedBlobs[(pf, index)] = finalBlob;
    }

    /// <summary>Rebuilds the entry's FTXT container with new UTF-8 text.</summary>
    public void ReplaceText(ContentPack pack, int index, byte[] utf8Text)
    {
        byte[] old = ReadBlob(pack, index)
            ?? throw new InvalidOperationException($"couldn't read the current blob of '{GetEntry(pack, index).Path}'");
        ReplaceBlob(pack, index, BlobBuilders.RebuildText(old, utf8Text));
    }

    /// <summary>Rebuilds the entry's FACL container from an Ogg Vorbis or 16-bit PCM WAV file.</summary>
    public void ReplaceAudio(ContentPack pack, int index, byte[] audioFile)
    {
        byte[] old = ReadBlob(pack, index)
            ?? throw new InvalidOperationException($"couldn't read the current blob of '{GetEntry(pack, index).Path}'");
        ReplaceBlob(pack, index, BlobBuilders.RebuildAudio(old, audioFile));
    }

    /// <summary>Rebuilds the entry's FGTX container from PNG bytes, compressed and with mipmaps like the texture it replaces
    /// (<see cref="BlobBuilders.RebuildGpuTexture(byte[], Ferrite.Export.Rgba8Image, bool)"/>); <paramref name="uncompressed"/>: exact RGBA8 pixels.</summary>
    public void ReplaceTexture(ContentPack pack, int index, byte[] pngFile, bool uncompressed = false)
    {
        byte[] old = ReadBlob(pack, index)
            ?? throw new InvalidOperationException($"couldn't read the current blob of '{GetEntry(pack, index).Path}'");
        ReplaceBlob(pack, index, BlobBuilders.RebuildGpuTexture(old, pngFile, uncompressed));
    }

    static bool IsSameOrUnder(string path, string dir)
    {
        string p = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string d = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(p, d, StringComparison.OrdinalIgnoreCase)) return true;
        return p.StartsWith(d + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

    static void LinkOrCopy(string src, string dest, bool allowCopy, ref int linked, ref int copied)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        if (File.Exists(dest)) File.Delete(dest);
        if (OperatingSystem.IsWindows() && CreateHardLinkW(dest, src, IntPtr.Zero)) { linked++; return; }
        if (!allowCopy)
            throw new IOException($"couldn't hardlink '{src}' to '{dest}'. The overlay folder must be on the same volume as the content folder; pass allowCopy/--copy to copy untouched files instead.");
        File.Copy(src, dest, overwrite: true);
        copied++;
    }

    /// <summary>
    /// Writes a ready-to-use overlay content folder: modified packs and store files are written as
    /// real files; untouched content/store files are hardlinked. Hardlinks only work on the same volume;
    /// pass <paramref name="allowCopy"/> = true to copy untouched files when hardlinking isn't possible.
    /// <paramref name="outDir"/> must be a new or empty folder that is neither inside the source content
    /// folder nor one of its parents.
    /// </summary>
    public OverlaySummary Materialize(string outDir, bool allowCopy = false)
    {
        if (string.IsNullOrWhiteSpace(outDir)) throw new ArgumentException("output folder is required", nameof(outDir));
        string outFull = Path.GetFullPath(outDir);
        if (IsSameOrUnder(outFull, ContentDir) || IsSameOrUnder(ContentDir, outFull))
            throw new IOException($"output folder '{outFull}' must be outside the source content folder '{ContentDir}'");
        if (File.Exists(outFull)) throw new IOException($"output path '{outFull}' is a file");
        if (Directory.Exists(outFull) && Directory.EnumerateFileSystemEntries(outFull).Any())
            throw new IOException($"output folder '{outFull}' already exists and is not empty; choose a new folder");
        Directory.CreateDirectory(outFull);
        try
        {
            return MaterializeInto(outFull, allowCopy);
        }
        catch
        {
            try { Directory.Delete(outFull, recursive: true); } catch { }
            throw;
        }
    }

    OverlaySummary MaterializeInto(string outFull, bool allowCopy)
    {
        int linked = 0, copied = 0, packsWritten = 0, storeWritten = 0;

        foreach (var src in Directory.EnumerateFiles(ContentDir, "*", SearchOption.AllDirectories))
        {
            if (IsSameOrUnder(src, StorePath)) continue;
            string rel = Path.GetRelativePath(ContentDir, src);
            bool rootFile = !rel.Contains(Path.DirectorySeparatorChar) && !rel.Contains(Path.AltDirectorySeparatorChar);
            if (rootFile && _packBytes.ContainsKey(rel)) continue;
            LinkOrCopy(src, Path.Combine(outFull, rel), allowCopy, ref linked, ref copied);
        }

        foreach (var kv in _packBytes)
        {
            File.WriteAllBytes(Path.Combine(outFull, kv.Key), kv.Value);
            packsWritten++;
        }

        string outStore = Path.Combine(outFull, "store");
        if (Directory.Exists(StorePath))
        {
            foreach (var src in Directory.EnumerateFiles(StorePath, "*", SearchOption.AllDirectories))
            {
                string relSep = Path.GetRelativePath(StorePath, src);
                string rel = relSep.Replace('\\', '/');
                if (_storeFiles.ContainsKey(rel)) continue;
                LinkOrCopy(src, Path.Combine(outStore, relSep), allowCopy, ref linked, ref copied);
            }
        }

        foreach (var kv in _storeFiles)
        {
            string dest = Path.Combine(outStore, kv.Key.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.WriteAllBytes(dest, kv.Value);
            storeWritten++;
        }

        return new OverlaySummary(packsWritten, storeWritten, linked, copied);
    }
}
