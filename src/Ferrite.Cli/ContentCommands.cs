using Ferrite.Content;
using Ferrite.Content.Format;
using Ferrite.Export;

namespace Ferrite.Cli;

/// <summary>
/// Commands over a whole content folder through Ferrite.Content (the engine's own pack reader, synced from RustBuild)
/// and Ferrite.Export: content / find / export.
/// </summary>
public static class ContentCommands
{
    public const string Help = """
          content <dir>                     open a client/server content folder (the game folder, or its
                                            data\content); per pack: entries by cooked kind
          find <dir> <text> [--kind K] [--limit N] [--describe]
                                            entries whose source path contains text (case-insensitive);
                                            --describe decodes each one (size, format, counts)
          export <dir> <text> <outdir> [--kind K] [--limit N] [--raw] [--exact]
                                            export matching entries to ordinary files under their source path:
                                            GpuTexture/Texture → png · RenderMesh (incl. generated LODs) → obj ·
                                            Mesh → server.obj · AudioClip → ogg/wav · VideoClip → webm ·
                                            Text → as is · RenderMaterial/Clip/TerrainData/collision/
                                            Prefab/Scene/Model/Data → json (+ heightmap r16/png, collision
                                            source obj) · else .<kind>.bin; --raw keeps the cooked bytes;
                                            --exact: text is a full path (all entries of that path)
              kinds: Prefab Scene Data Model Mesh RenderMesh GpuTexture Texture RenderMaterial AudioClip
                     Text Clip ConvexMesh TriangleMeshBvh33 TriangleMeshBvh34 VideoClip TerrainData …
""";

    static string ContentDir(string dir)
    {
        foreach (var c in new[] { dir, Path.Combine(dir, "data", "content"), Path.Combine(dir, "content") })
            if (Directory.Exists(c) && Directory.EnumerateFiles(c, "*.fpack").Any()) return c;
        throw new ArgumentException($"no *.fpack content packs in '{dir}' (or its data\\content)");
    }

    static CookedKind? Kind(string k)
    {
        if (k == null) return null;
        if (Enum.TryParse<CookedKind>(k, true, out var v)) return v;
        throw new ArgumentException($"unknown kind '{k}'");
    }

    public static int Content(List<string> args)
    {
        if (args.Count < 1) throw new ArgumentException("usage: content <dir>");
        using var store = FerriteStore.Open(ContentDir(args[0]));
        Console.WriteLine($"{store.ContentDir}: {store.Packs.Count} pack(s), {store.EntryCount:N0} entries");
        foreach (var p in store.Packs)
        {
            var kinds = new Dictionary<CookedKind, (int n, long bytes)>();
            int dead = 0;
            foreach (var e in p.Entries)
            {
                if (e.IsTombstone) { dead++; continue; }
                kinds.TryGetValue(e.Kind, out var t);
                kinds[e.Kind] = (t.n + 1, t.bytes + e.BlobLength);
            }
            Console.WriteLine($"\n{Path.GetFileName(p.Path)} ({p.Realm}, generation {p.Generation}): {p.EntryCount:N0} entries{(dead > 0 ? $", {dead} tombstones" : "")}");
            foreach (var kv in kinds.OrderByDescending(k => k.Value.n))
                Console.WriteLine($"  {kv.Key,-20} {kv.Value.n,9:N0}  {ContentExporter.Size(kv.Value.bytes),10}");
        }
        return 0;
    }

    static List<(ContentPack pack, int entry, string path)> Matches(FerriteStore store, string text, CookedKind? kind, bool exact)
    {
        var hits = new List<(ContentPack, int, string)>();
        foreach (var p in store.Packs)
        {
            var entries = p.Entries;
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].IsTombstone || (kind != null && entries[i].Kind != kind)) continue;
                string path = store.PathOf(p, i) ?? "";
                bool hit = exact ? path.Equals(text, StringComparison.OrdinalIgnoreCase) : path.Contains(text, StringComparison.OrdinalIgnoreCase);
                if (hit) hits.Add((p, i, path));
            }
        }
        return hits;
    }

    public static int Find(List<string> rest)
    {
        var (pos, opt) = Parse(rest);
        if (pos.Count < 2) throw new ArgumentException("usage: find <dir> <text> [--kind K] [--limit N] [--describe]");
        using var store = FerriteStore.Open(ContentDir(pos[0]));
        using var ex = new ContentExporter(store);
        int limit = opt.TryGetValue("limit", out var l) ? int.Parse(l) : 200, n = 0;
        bool describe = opt.ContainsKey("describe");
        foreach (var (p, i, path) in Matches(store, pos[1], Kind(opt.GetValueOrDefault("kind")), false))
        {
            if (limit > 0 && n >= limit) { Console.WriteLine($"… (--limit {limit})"); break; }
            var e = p.Entries[i];
            Console.WriteLine(describe ? $"{path}  {ex.Describe(p, i)}" : $"{path}  {e.Kind} {e.Id} {ContentExporter.Size(e.BlobLength)}");
            n++;
        }
        Console.WriteLine($"{n} match(es)");
        return 0;
    }

    public static int Export(List<string> rest)
    {
        var (pos, opt) = Parse(rest);
        if (pos.Count < 3) throw new ArgumentException("usage: export <dir> <text> <outdir> [--kind K] [--limit N] [--raw] [--exact]");
        using var store = FerriteStore.Open(ContentDir(pos[0]));
        using var ex = new ContentExporter(store);
        int limit = opt.TryGetValue("limit", out var l) ? int.Parse(l) : 500, n = 0, files = 0, failed = 0;
        bool raw = opt.ContainsKey("raw");
        foreach (var (p, i, path) in Matches(store, pos[1], Kind(opt.GetValueOrDefault("kind")), opt.ContainsKey("exact")))
        {
            if (limit > 0 && n >= limit) { Console.WriteLine($"… stopped at --limit {limit}"); break; }
            n++;
            try
            {
                var w = ex.Export(p, i, pos[2], raw);
                files += w.Count;
                foreach (var f in w) Console.WriteLine($"  {Path.GetRelativePath(pos[2], f)}");
                if (w.Count == 0) { failed++; Console.WriteLine($"  (no data) {path} {p.Entries[i].Kind}"); }
            }
            catch (Exception e) { failed++; Console.Error.WriteLine($"  failed {path} {p.Entries[i].Kind}: {e.Message}"); }
        }
        Console.WriteLine($"{n} entr{(n == 1 ? "y" : "ies")} → {files} file(s), {failed} failed");
        return failed > 0 && files == 0 ? 1 : 0;
    }

    static (List<string> pos, Dictionary<string, string> opt) Parse(List<string> args)
    {
        var pos = new List<string>();
        var opt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i].StartsWith("--"))
            {
                string k = args[i][2..];
                bool flag = k is "raw" or "exact" or "describe";
                opt[k] = !flag && i + 1 < args.Count ? args[++i] : "";
            }
            else pos.Add(args[i]);
        }
        return (pos, opt);
    }
}
