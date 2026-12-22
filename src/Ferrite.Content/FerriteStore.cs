using System.Runtime.InteropServices;
using System.Text;
using Ferrite.Content.Format;

namespace Ferrite.Content;

/// <summary>
/// Read-side facade over a Ferrite install's content folder (data\content): discovers the content packs
/// (client.fpack first, then any others such as server.fpack), resolves assets by path or AssetId, reads
/// their blobs (embedded in the pack, in store\&lt;kind&gt;\&lt;bucket&gt;.fblk buckets, or in
/// store\blobs\&lt;hash&gt; files) and opens the meta tables (StringPool, ScriptIndex, AssetIndex,
/// PrefabAttributes, LodMeshes). This is the engine's ContentSystem reading side, minus overlays,
/// prefetch and threads — the editor only reads.
/// </summary>
public sealed class FerriteStore : IDisposable
{
    readonly List<ContentPack> _packs = new();
    readonly string _store;
    bool _disposed;

    public string ContentDir { get; }

    FerriteStore(string contentDir)
    {
        ContentDir = contentDir;
        _store = Path.Combine(contentDir, "store");
    }

    /// <summary>The bucket-store folder next to the packs (data\content\store).</summary>
    public string StorePath => _store;

    public IReadOnlyList<ContentPack> Packs => _packs;

    public int EntryCount
    {
        get
        {
            int n = 0;
            foreach (var p in _packs) n += p.EntryCount;
            return n;
        }
    }

    public static FerriteStore Open(string contentDir)
    {
        if (string.IsNullOrWhiteSpace(contentDir) || !Directory.Exists(contentDir))
            throw new DirectoryNotFoundException(contentDir + ": no Ferrite content folder");
        var files = Directory.GetFiles(contentDir, "*.fpack", SearchOption.TopDirectoryOnly)
            .OrderByDescending(f => Path.GetFileName(f).StartsWith("client", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (files.Length == 0) throw new InvalidDataException(contentDir + ": no content packs (*.fpack)");
        var store = new FerriteStore(contentDir);
        try
        {
            foreach (var f in files)
            {
                try { store._packs.Add(ContentPack.Open(f, map: true)); }
                catch (InvalidDataException) { /* a pack this build does not read (version/overlay) — skip it */ }
            }
            if (store._packs.Count == 0) throw new InvalidDataException(contentDir + ": no readable content packs (version 6?)");
            return store;
        }
        catch
        {
            store.Dispose();
            throw;
        }
    }

    /// <summary>Find an asset by its content path ("assets/..."), case-insensitive, client pack first.</summary>
    public bool TryFindPath(string path, out ContentPack pack, out int entry)
    {
        pack = null; entry = -1;
        if (_disposed || string.IsNullOrEmpty(path)) return false;
        foreach (var p in _packs)
        {
            int e = p.FindPath(path);
            if (e >= 0 && !p.Entries[e].IsTombstone) { pack = p; entry = e; return true; }
        }
        return false;
    }

    public bool TryFindById(AssetId id, out ContentPack pack, out int entry)
    {
        pack = null; entry = -1;
        if (_disposed) return false;
        foreach (var p in _packs)
        {
            int e = p.Find(in id);
            if (e >= 0 && !p.Entries[e].IsTombstone) { pack = p; entry = e; return true; }
        }
        return false;
    }

    /// <summary>Find an asset by GUID (the source-asset form references use: objectId 0).</summary>
    public bool TryFindByGuid(AssetGuid guid, out ContentPack pack, out int entry)
        => TryFindById(new AssetId(guid, 0L), out pack, out entry);

    // guid -> first entry index (entries are guid-sorted, so the lowest objectId / main entry wins).
    // Textures and sub-assets carry HASHED objectIds, so (guid, 0) exact matching misses them; content
    // references address those by guid alone — hence the index.
    Dictionary<(ulong Hi, ulong Lo), (ContentPack Pack, int Entry)>? _guidIndex;

    void EnsureGuidIndex()
    {
        if (_guidIndex != null) return;
        var d = new Dictionary<(ulong, ulong), (ContentPack, int)>(1 << 17);
        foreach (var p in _packs)
        {
            var entries = p.Entries;
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].IsTombstone) continue;
                var g = entries[i].Id.Guid;
                if (g.IsEmpty) continue;
                var key = (g.Hi, g.Lo);
                if (!d.ContainsKey(key)) d[key] = (p, i);
            }
        }
        _guidIndex = d;
    }

    /// <summary>Find an asset by GUID alone (any object id) — for references whose target entry carries a
    /// hashed objectId (gpu-textures, sub-assets) that (guid, 0) exact matching would miss.</summary>
    public bool TryFindByGuidOnly(AssetGuid guid, out ContentPack pack, out int entry)
    {
        pack = null; entry = -1;
        if (_disposed || guid.IsEmpty) return false;
        EnsureGuidIndex();
        if (_guidIndex.TryGetValue((guid.Hi, guid.Lo), out var hit)) { pack = hit.Pack; entry = hit.Entry; return true; }
        return false;
    }

    // Lazy index of texture assets by their file basename ("soil_bc", "grass_nrm", …): GpuTexture/Texture
    // entries carry paths but are NOT in the pack's path index (derived types), so name lookups (terrain
    // splat layers, UI icons) scan the entries once. Canonical locations win over stray duplicates.
    Dictionary<string, (ContentPack Pack, int Entry)>? _texPathIndex;

    void EnsureTexPathIndex()
    {
        if (_texPathIndex != null) return;
        var d = new Dictionary<string, (ContentPack Pack, int Entry)>(1 << 14, StringComparer.OrdinalIgnoreCase);
        foreach (var p in _packs)
        {
            var entries = p.Entries;
            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                if (e.IsTombstone) continue;
                if (e.Kind != CookedKind.GpuTexture && e.Kind != CookedKind.Texture) continue;
                string path = PathOf(p, i);
                if (string.IsNullOrEmpty(path)) continue;
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                if (name.Length == 0) continue;
                bool canonical = path.Contains("Nature/Terrain/TextureSource", StringComparison.OrdinalIgnoreCase);
                if (!d.TryGetValue(name, out var cur)) d[name] = (p, i);
                else if (canonical && !PathOf(cur.Pack, cur.Entry).Contains("Nature/Terrain/TextureSource", StringComparison.OrdinalIgnoreCase)) d[name] = (p, i);
            }
        }
        _texPathIndex = d;
    }

    /// <summary>Find a texture asset by its Unity-style name (basename without extension), e.g. "soil_bc".</summary>
    public bool TryFindTextureByName(string name, out ContentPack pack, out int entry)
    {
        pack = null; entry = -1;
        if (_disposed || string.IsNullOrEmpty(name)) return false;
        EnsureTexPathIndex();
        if (_texPathIndex.TryGetValue(name, out var hit)) { pack = hit.Pack; entry = hit.Entry; return true; }
        return false;
    }

    public string PathOf(ContentPack pack, int entry)
        => Encoding.UTF8.GetString(pack.PathOf(entry));

    public CookedKind KindOf(ContentPack pack, int entry) => pack.Entries[entry].Kind;

    /// <summary>Read an asset's blob (embedded / bucket / hash-named file); null for tombstones or misses.</summary>
    public byte[] ReadBlob(ContentPack pack, int entry)
    {
        if (_disposed) return null;
        var e = pack.Entries[entry];
        if (e.IsTombstone) return null;
        return pack.ReadBlob(entry, new[] { _store }, 0L);
    }

    /// <summary>Read a meta table by its fixed AssetId (StringPool, ScriptIndex, AssetIndex, ...).</summary>
    public byte[] ReadTable(AssetId id)
        => TryFindById(id, out var pack, out var entry) ? ReadBlob(pack, entry) : null;

    /// <summary>Pin a blob so ref-struct views (StringPoolView, CookedAsset, ...) can point into it safely.</summary>
    public PinnedBlob Pin(byte[] data) => data == null ? null : new PinnedBlob(data);

    /// <summary>Walk every live entry of every pack (client first).</summary>
    public void ForEachEntry(Action<ContentPack, int, string, CookedKind> action)
    {
        foreach (var p in _packs)
        {
            var entries = p.Entries;
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].IsTombstone) continue;
                action(p, i, PathOf(p, i), entries[i].Kind);
            }
        }
    }

    /// <summary>All live entry paths of one kind (e.g. every Prefab), client pack first.</summary>
    public List<string> ListPaths(CookedKind kind)
    {
        var paths = new List<string>();
        ForEachEntry((p, i, path, k) => { if (k == kind) paths.Add(path); });
        return paths;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var p in _packs) p.Dispose();
        _packs.Clear();
    }
}

/// <summary>A blob pinned for the lifetime of its ref-struct views (StringPoolView &amp; co. hold raw pointers).</summary>
public sealed class PinnedBlob : IDisposable
{
    GCHandle _handle;   // not readonly: Free() must clear this field, not a defensive copy (double Dispose threw)

    public byte[] Data { get; }

    public long Length => Data.Length;

    // A disposed blob that is still referenced (lazy readers such as sound / particle markers kept by placed prefabs)
    // pins itself again on first use instead of throwing "Handle is not initialized"; the finalizer unpins it later.
    public unsafe byte* Pointer
    {
        get
        {
            if (!_handle.IsAllocated)
                lock (_lock)
                    if (!_handle.IsAllocated) { _handle = GCHandle.Alloc(Data, GCHandleType.Pinned); GC.ReRegisterForFinalize(this); }
            return (byte*)_handle.AddrOfPinnedObject();
        }
    }
    readonly object _lock = new();

    internal PinnedBlob(byte[] data)
    {
        Data = data;
        _handle = GCHandle.Alloc(data, GCHandleType.Pinned);
    }

    public void Dispose()
    {
        lock (_lock) if (_handle.IsAllocated) _handle.Free();
        GC.SuppressFinalize(this);
    }

    // Safety net: a pin that was never disposed is unpinned when collected (a pinned array can never move or be freed).
    ~PinnedBlob()
    {
        if (_handle.IsAllocated) _handle.Free();
    }
}