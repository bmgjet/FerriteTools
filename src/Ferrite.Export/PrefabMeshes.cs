using System.Globalization;
using System.Numerics;
using System.Text;
using Ferrite.Content;
using Ferrite.Content.Format;

namespace Ferrite.Export;

/// <summary>One renderer of a prefab: its decoded mesh, its world matrix and its material references.</summary>
public sealed class PrefabMeshPart
{
    /// <summary>The GameObject path inside the prefab ("root/child/renderer").</summary>
    public string Path = "";
    public MeshData Mesh;
    /// <summary>Local-to-prefab matrix in Unity space (left-handed, Y up), row-vector convention (System.Numerics).</summary>
    public Matrix4x4 World = Matrix4x4.Identity;
    /// <summary>The renderer's m_Materials, one per submesh (missing entries are default).</summary>
    public AssetId[] Materials = Array.Empty<AssetId>();
}

/// <summary>
/// Flattens a cooked Prefab, Model or Scene into its visible meshes: walks the GameObject tree from its root (all roots
/// for a scene), composes Transform TRS, and decodes each MeshFilter / SkinnedMeshRenderer mesh — the client
/// RenderMesh when there is one (normals, UVs), else the FMSH server mesh. Inactive objects, disabled renderers, shadow
/// proxies, rotor motion-blur discs and lower LOD levels (foo_LOD1… next to a foo_LOD0) are skipped, like the game shows the prefab up close.
/// Ported from RustBuild's prefab builder (scripts/FerriteAssets.cs FerriteRecurse).
/// </summary>
public static class PrefabMeshes
{
    const int ClTransform = 4, ClRectTransform = 224, ClMeshFilter = 33, ClMeshRenderer = 23, ClSkinnedMeshRenderer = 137;

    /// <summary>Build the mesh list of a cooked Prefab / Model / Scene blob.</summary>
    /// <param name="cache">optional mesh cache shared between calls (key: the mesh reference)</param>
    public static unsafe List<PrefabMeshPart> Build(FerriteStore store, byte[] blob, int maxParts = 4000, Dictionary<AssetId, MeshData> cache = null)
    {
        var parts = new List<PrefabMeshPart>();
        if (blob == null) return parts;
        fixed (byte* p = blob)
        {
            if (!CookedAsset.TryOpen(p, blob.Length, out CookedAsset ca)) return parts;
            cache ??= new Dictionary<AssetId, MeshData>();
            var roots = ca.Roots;
            bool allRoots = ca.Kind == CookedKind.Scene;
            for (int r = 0; r < roots.Length; r++)
            {
                if (!allRoots && r > 0) break;
                int go = roots[r];
                if ((ca.Object(go).Flags & CookedObjectFlags.GameObject) == 0) continue;
                Walk(store, ca, go, Matrix4x4.Identity, true, "", parts, maxParts, cache);
            }
        }
        return parts;
    }

    /// <summary>Axis-aligned bounds of the parts in prefab space (Unity), or false when there is no geometry.</summary>
    public static bool Bounds(List<PrefabMeshPart> parts, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue); max = new Vector3(float.MinValue);
        bool any = false;
        foreach (var part in parts)
            foreach (var v in part.Mesh.Positions)
            {
                var w = Vector3.Transform(v, part.World);
                min = Vector3.Min(min, w); max = Vector3.Max(max, w); any = true;
            }
        return any;
    }

    static void Walk(FerriteStore store, CookedAsset ca, int go, Matrix4x4 parent, bool isRoot, string path,
        List<PrefabMeshPart> parts, int maxParts, Dictionary<AssetId, MeshData> cache)
    {
        if (parts.Count >= maxParts) return;
        var goFields = ca.FieldsOf(go);
        string name = Text(ca, goFields, "m_Name"u8) ?? "";
        if (!isRoot && !Bool(goFields, "m_IsActive"u8, true)) return;
        path = path.Length == 0 ? name : path + "/" + name;

        int transformObj = -1, filterObj = -1, rendererObj = -1;
        bool skinned = false;
        var comps = ca.ComponentsOf(go);
        for (int c = 0; c < comps.Length; c++)
        {
            int co = comps[c];
            var ob = ca.Object(co);
            if ((ob.Flags & CookedObjectFlags.Transform) != 0 && ob.ClassId is ClTransform or ClRectTransform) { if (transformObj < 0) transformObj = co; }
            else if (ob.ClassId == ClMeshFilter && filterObj < 0) filterObj = co;
            else if (ob.ClassId == ClMeshRenderer && rendererObj < 0) rendererObj = co;
            else if (ob.ClassId == ClSkinnedMeshRenderer && rendererObj < 0) { rendererObj = co; skinned = true; }
        }

        // the root's own transform is where the prefab is placed: not part of the prefab
        var world = parent;
        if (!isRoot && transformObj >= 0) world = LocalMatrix(ca.FieldsOf(transformObj)) * parent;

        if (rendererObj >= 0 && Bool(ca.FieldsOf(rendererObj), "m_Enabled"u8, true)
            && !name.Replace("_", "").Contains("shadowproxy", StringComparison.OrdinalIgnoreCase))
        {
            var rf = ca.FieldsOf(rendererObj);
            AssetId meshRef = default;
            bool have = false;
            if (filterObj >= 0 && ca.FieldsOf(filterObj).TryGet("m_Mesh"u8, out var mv) && TryRef(mv, out meshRef)) have = true;
            else if (skinned && rf.TryGet("m_Mesh"u8, out mv) && TryRef(mv, out meshRef)) have = true;
            var mesh = have ? MeshFor(store, meshRef, cache) : null;
            if (mesh != null)
            {
                var mats = new List<AssetId>();
                if (rf.TryGet("m_Materials"u8, out var ml) && ml.TryGetBlock(out var mb))
                    for (int i = 0; i < mb.Count; i++) mats.Add(TryRef(mb[i], out var m) ? m : default);
                parts.Add(new PrefabMeshPart { Path = path, Mesh = mesh, World = world, Materials = mats.ToArray() });
            }
        }

        var kids = ca.ChildrenOf(go);
        if (kids.Length == 0) return;
        var names = new string[kids.Length];
        for (int k = 0; k < kids.Length; k++) names[k] = Text(ca, ca.FieldsOf(kids[k]), "m_Name"u8) ?? "";
        for (int k = 0; k < kids.Length; k++)
        {
            int child = kids[k];
            if ((ca.Object(child).Flags & CookedObjectFlags.GameObject) == 0) continue;
            if (IsLowerLod(names[k], names)) continue;
            if (IsMotionBlurProxy(names[k])) continue;
            Walk(store, ca, child, world, false, path, parts, maxParts, cache);
        }
    }

    /// <summary>A mesh reference (as a MeshFilter holds it) decoded: RenderMesh first, FMSH as the fallback.</summary>
    public static unsafe MeshData MeshFor(FerriteStore store, AssetId mesh, Dictionary<AssetId, MeshData> cache = null)
    {
        if (mesh.Guid.IsEmpty || store == null) return null;
        if (cache != null && cache.TryGetValue(mesh, out var have)) return have;
        MeshData md = null;
        try
        {
            if (store.TryFindById(RenderMeshFormat.Id(mesh), out var rp, out int re) && store.ReadBlob(rp, re) is byte[] rb)
                fixed (byte* b = rb) md = MeshDecoder.DecodeAnyRenderMesh(store, b, rb.Length);
            if (md == null && (store.TryFindById(mesh, out var mp, out int me) || store.TryFindById(new AssetId(mesh.Guid, 0L), out mp, out me))
                && store.KindOf(mp, me) == CookedKind.Mesh && store.ReadBlob(mp, me) is byte[] mb)
                fixed (byte* b = mb) md = MeshDecoder.DecodeMesh(b, mb.Length);
        }
        catch { md = null; }
        if (cache != null) cache[mesh] = md;
        return md;
    }

    // foo_LOD1, foo_LOD2 … are skipped when a sibling is LOD0 (or has the same base without a LOD suffix);
    // a set with no LOD0 keeps its lowest level.
    static bool IsLowerLod(string name, string[] siblings)
    {
        int lvl = LodLevel(name, out string bas);
        if (lvl <= 0) return false;
        int best = lvl;
        foreach (var s in siblings)
        {
            if (ReferenceEquals(s, name)) continue;
            int l = LodLevel(s, out string b);
            if (l < 0) { if (bas.Length > 0 && s.StartsWith(bas, StringComparison.OrdinalIgnoreCase)) return true; continue; }
            if (b == bas && l < best) best = l;
        }
        return lvl != best;
    }

    // spinning-rotor stand-ins ("rotor_blur", "blade blur"…): a see-through disc the game only shows at speed
    static bool IsMotionBlurProxy(string n) => n.Contains("blur", StringComparison.OrdinalIgnoreCase)
        && (n.Contains("rotor", StringComparison.OrdinalIgnoreCase) || n.Contains("propel", StringComparison.OrdinalIgnoreCase) || n.Contains("blade", StringComparison.OrdinalIgnoreCase));

    static int LodLevel(string n, out string bas)
    {
        bas = "";
        int at = n.LastIndexOf("lod", StringComparison.OrdinalIgnoreCase);
        if (at < 0 || at + 3 >= n.Length || !char.IsDigit(n[at + 3])) return -1;
        bas = n[..at].TrimEnd('_', ' ', '-', '.').ToLowerInvariant();
        return n[at + 3] - '0';
    }

    static Matrix4x4 LocalMatrix(CookedBlock tf)
    {
        var pos = Vector3.Zero; var scl = Vector3.One; var rot = Quaternion.Identity;
        if (tf.TryGet("m_LocalPosition"u8, out var pv) && Vec(pv, 3, out var p)) pos = new Vector3(p.X, p.Y, p.Z);
        if (tf.TryGet("m_LocalRotation"u8, out var rv) && Vec(rv, 4, out var q)) rot = Quaternion.Normalize(new Quaternion(q.X, q.Y, q.Z, q.W));
        if (tf.TryGet("m_LocalScale"u8, out var sv) && Vec(sv, 3, out var s)) scl = new Vector3(s.X, s.Y, s.Z);
        if (float.IsNaN(rot.X) || rot.LengthSquared() < 1e-8f) rot = Quaternion.Identity;
        return Matrix4x4.CreateScale(scl) * Matrix4x4.CreateFromQuaternion(rot) * Matrix4x4.CreateTranslation(pos);
    }

    // ---- cooked-value helpers (Unity-shaped fields; numbers may be numeric forms or text) ----

    static string Text(CookedAsset ca, CookedBlock block, ReadOnlySpan<byte> key)
    {
        if (!block.TryGet(key, out var v) || v.Kind != CookedValueKind.String) return null;
        int si = v.StringIndex;
        return si >= 0 ? Encoding.UTF8.GetString(ca.String(si)) : null;
    }

    static bool Single(CookedValueRef v, out float f)
    {
        f = 0f;
        if (CookedNumbers.IsNumber(v.Form)) { f = CookedNumbers.Single(in v.Record); return true; }
        if (v.Kind == CookedValueKind.String && !v.Text.IsEmpty)
            return float.TryParse(Encoding.UTF8.GetString(v.Text), NumberStyles.Float, CultureInfo.InvariantCulture, out f);
        return false;
    }

    static bool Bool(CookedBlock block, ReadOnlySpan<byte> key, bool whenMissing)
    {
        if (!block.TryGet(key, out var v)) return whenMissing;
        if (v.Form == CookedValueForm.Int32 || v.Form == CookedValueForm.UInt32) return v.Record.B != 0;
        if (v.Kind == CookedValueKind.String && !v.Text.IsEmpty)
        {
            string t = Encoding.UTF8.GetString(v.Text);
            if (t == "true") return true;
            if (t == "false") return false;
            if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i)) return i != 0;
        }
        return whenMissing;
    }

    static bool TryRef(CookedValueRef v, out AssetId id)
    {
        id = default;
        if (v.Kind != CookedValueKind.Ref && v.Kind != CookedValueKind.LocalRef) return false;
        if (!v.TryGetReference(out long fileId, out AssetGuid guid, out _) || guid.IsEmpty) return false;
        id = new AssetId(guid, fileId);
        return true;
    }

    static bool Vec(CookedValueRef v, int dim, out Vector4 r)
    {
        r = Vector4.Zero;
        if (v.Form is CookedValueForm.Vector2 or CookedValueForm.Vector3 or CookedValueForm.Vector4 or CookedValueForm.Color)
        {
            if (v.TryGetBlock(out var b) && b.Count >= dim)
            {
                r = new Vector4(CookedNumbers.Single(in b.ValueAt(0)), b.Count > 1 ? CookedNumbers.Single(in b.ValueAt(1)) : 0f,
                    b.Count > 2 ? CookedNumbers.Single(in b.ValueAt(2)) : 0f, b.Count > 3 ? CookedNumbers.Single(in b.ValueAt(3)) : 0f);
                return true;
            }
        }
        if (v.Kind == CookedValueKind.Map && v.TryGetBlock(out var mb))
        {
            bool got = false;
            for (int i = 0; i < mb.Count; i++)
            {
                var k = mb.KeyAt(i);
                if (k.Length != 1 || !Single(mb[i], out float c)) continue;
                switch ((char)k[0]) { case 'x': r.X = c; got = true; break; case 'y': r.Y = c; got = true; break; case 'z': r.Z = c; got = true; break; case 'w': r.W = c; got = true; break; }
            }
            return got;
        }
        return false;
    }
}
