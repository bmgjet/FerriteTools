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
          export-gltf <dir> <path> <out.glb> [--clips <text>] [--limit N] [--texture-size N]
                                            a Prefab, Model (.fbx) or Scene as one .glb: object tree, meshes,
                                            skeletons, textures and the animation clips of its own file.
                                            <path>: a full path, or text that only one such asset contains.
                                            --clips adds clips whose file path or name contains the text
                                            (at most --limit, default 50) and tells when one was made on
                                            another skeleton
          save-script-index <dir> [file]    save the content's script index as a spare for Ferrite builds that
                                            ship without one (default: ferrite_scriptindex.bin beside ferrite.exe)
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

    public static int ExportGltf(List<string> rest)
    {
        var (pos, opt) = Parse(rest);
        if (pos.Count < 3) throw new ArgumentException("usage: export-gltf <dir> <path> <out.glb> [--clips <text>] [--limit N] [--texture-size N]");
        using var store = FerriteStore.Open(ContentDir(pos[0]));
        static bool Has3D(CookedKind k) => k is CookedKind.Prefab or CookedKind.Model or CookedKind.Scene;
        var hits = Matches(store, pos[1], null, true).Where(h => Has3D(h.pack.Entries[h.entry].Kind)).ToList();
        if (hits.Count == 0) hits = Matches(store, pos[1], null, false).Where(h => Has3D(h.pack.Entries[h.entry].Kind)).ToList();
        if (hits.Count == 0) throw new ArgumentException($"no Prefab, Model or Scene matches '{pos[1]}'");
        if (hits.Select(h => h.path).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            throw new ArgumentException($"{hits.Count} assets match '{pos[1]}'; give the full path of one:\n" + string.Join("\n", hits.Select(h => "  " + h.path).Distinct().Take(10)));

        var clips = new List<(ContentPack, int)>();
        if (opt.TryGetValue("clips", out var text) && text.Length > 0)
        {
            int limit = opt.TryGetValue("limit", out var l) ? int.Parse(l) : 50;
            var seen = new HashSet<AssetId>();
            foreach (var p in store.Packs)
                for (int i = 0; i < p.EntryCount && clips.Count < limit; i++)
                {
                    if (p.Entries[i].IsTombstone || p.Entries[i].Kind != CookedKind.Clip) continue;
                    if (!(store.PathOf(p, i) ?? "").Contains(text, StringComparison.OrdinalIgnoreCase) && !ClipName(store.ReadBlob(p, i)).Contains(text, StringComparison.OrdinalIgnoreCase)) continue;
                    if (seen.Add(p.Entries[i].Id)) clips.Add((p, i));
                }
            if (clips.Count == 0) Console.WriteLine($"no clip's path or name contains '{text}'");
            else if (clips.Count >= limit) Console.WriteLine($"… stopped at {limit} clips (--limit)");
        }
        var ex = new GltfExporter(store);
        if (opt.TryGetValue("texture-size", out var ts)) ex.MaxTextureSize = int.Parse(ts);
        var r = ex.Export(hits[0].pack, hits[0].entry, clips) ?? throw new InvalidDataException($"{hits[0].path} couldn't be read");
        string file = Path.GetFullPath(pos[2]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, r.Glb);
        Console.WriteLine($"{hits[0].path}: {r.Nodes:N0} objects, {r.Meshes:N0} meshes, {r.Skins} skeletons, {r.Textures} textures, {r.Clips.Count} clips → {file} ({ContentExporter.Size(r.Glb.Length)})");
        if (r.Truncated) Console.WriteLine($"  more than {PrefabMeshes.DefaultMaxParts:N0} meshes: the rest were left out");
        foreach (var c in r.Clips)
            Console.WriteLine($"  clip {c.Name}: {c.Bones} bones{(c.MissingBones > 0 ? $", {c.MissingBones} not in this asset" : "")}{(c.OtherSkeleton ? "  — made on another skeleton: it will look distorted here (export its own .fbx instead)" : "")}");
        return 0;
    }

    static unsafe string ClipName(byte[] blob)
    {
        if (blob == null) return "";
        fixed (byte* p = blob) return CookedClip.TryOpen(p, blob.Length, out var c) ? System.Text.Encoding.UTF8.GetString(c.Name) : "";
    }

    public static int SaveScriptIndex(List<string> args)
    {
        if (args.Count < 1) throw new ArgumentException("usage: save-script-index <dir> [file]");
        using var store = FerriteStore.Open(ContentDir(args[0]));
        string file = Path.GetFullPath(args.Count > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, ScriptIndexTable.FileName));
        ScriptIndexTable.Save(store, file);
        Console.WriteLine($"saved {file} ({ContentExporter.Size(new FileInfo(file).Length)}); used when a content folder has no script index");
        return 0;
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
