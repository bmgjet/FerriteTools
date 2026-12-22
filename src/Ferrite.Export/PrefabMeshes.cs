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
    /// <summary>A rigged mesh moved by its bones: <see cref="Mesh"/> is a posed copy, already in prefab space.</summary>
    public bool Posed;
}

/// <summary>A renderer the game would show up close, as object indices of the cooked asset.</summary>
struct VisibleRenderer
{
    public int GameObject, Renderer;
    public bool Skinned;
    public AssetId Mesh;
    public AssetId[] Materials;
    public Matrix4x4 World;
    public string Path;
}

/// <summary>
/// Flattens a cooked Prefab, Model or Scene into its visible meshes: walks the GameObject tree from its root (all roots
/// for a scene), composes Transform TRS, and decodes each MeshFilter / SkinnedMeshRenderer mesh — the client
/// RenderMesh when there is one (normals, UVs), else the FMSH server mesh. Rigged meshes are posed by their bones as the
/// prefab places them. Inactive objects, disabled renderers, shadow proxies, rotor motion-blur discs and lower LOD levels are
/// skipped, like the game shows the prefab up close. The LOD levels are read from the prefab's own LOD components (RendererLOD, TreeLOD,
/// LODGroup); where it has none, from the names (foo_LOD1… next to a foo_LOD0).
/// Ported from RustBuild's prefab builder (scripts/FerriteAssets.cs FerriteRecurse).
/// </summary>
public static class PrefabMeshes
{
    const int ClTransform = 4, ClRectTransform = 224, ClMeshFilter = 33, ClMeshRenderer = 23, ClSkinnedMeshRenderer = 137, ClMonoBehaviour = 114, ClLodGroup = 205;

    /// <summary>The most parts <see cref="Build(FerriteStore, byte[], int, Dictionary{AssetId, MeshData})"/> returns by
    /// default. The largest monuments have under 10,000.</summary>
    public const int DefaultMaxParts = 50_000;

    /// <summary>Build the mesh list of a cooked Prefab / Model / Scene blob.</summary>
    /// <param name="cache">optional mesh cache shared between calls (key: the mesh reference)</param>
    public static List<PrefabMeshPart> Build(FerriteStore store, byte[] blob, int maxParts = DefaultMaxParts, Dictionary<AssetId, MeshData> cache = null)
        => Build(store, blob, out _, maxParts, cache);

    /// <summary>Build the mesh list of a cooked Prefab / Model / Scene blob.</summary>
    /// <param name="truncated">true when the asset has more than <paramref name="maxParts"/> renderers and the rest were left out</param>
    public static unsafe List<PrefabMeshPart> Build(FerriteStore store, byte[] blob, out bool truncated, int maxParts = DefaultMaxParts, Dictionary<AssetId, MeshData> cache = null)
    {
        truncated = false;
        var parts = new List<PrefabMeshPart>();
        if (blob == null) return parts;
        fixed (byte* p = blob)
        {
            if (!CookedAsset.TryOpen(p, blob.Length, out CookedAsset ca)) return parts;
            cache ??= new Dictionary<AssetId, MeshData>();
            foreach (var v in Visible(ca, maxParts, out truncated))
            {
                var mesh = MeshFor(store, v.Mesh, cache);
                if (mesh == null) continue;
                var part = new PrefabMeshPart { Path = v.Path, Mesh = mesh, World = v.World, Materials = v.Materials };
                if (v.Skinned && Pose(ca, in v, mesh) is { } posed) { part.Mesh = posed; part.World = Matrix4x4.Identity; part.Posed = true; }
                parts.Add(part);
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

    // ---- which renderers ----

    // LOD components: the renderers of the first level that has any (Full) and those only in later ones (Lower)
    sealed class Lods { public readonly HashSet<int> Full = new(), Lower = new(), OnFullPath = new(); }

    internal static List<VisibleRenderer> Visible(CookedAsset ca, int maxParts, out bool truncated)
    {
        var found = new List<VisibleRenderer>();
        truncated = false;
        var lods = ReadLods(ca);
        bool scene = ca.Kind == CookedKind.Scene;
        var roots = ca.Roots;
        for (int r = 0; r < roots.Length; r++)
        {
            if (!scene && r > 0) break;
            if ((ca.Object(roots[r]).Flags & CookedObjectFlags.GameObject) == 0) continue;
            // a prefab's own root transform is where it is placed, not part of it; a scene's roots stand where they are
            Walk(ca, roots[r], Matrix4x4.Identity, !scene, "", false, lods, found, maxParts, ref truncated);
        }
        return found;
    }

    static Lods ReadLods(CookedAsset ca)
    {
        var lods = new Lods();
        for (int o = 0; o < ca.ObjectCount; o++)
        {
            int cls = ca.Object(o).ClassId;
            if (cls != ClMonoBehaviour && cls != ClLodGroup) continue;
            // RendererLOD / TreeLOD: States[] { distance, renderer }; LODGroup: m_LODs[] { renderers[] { renderer } }
            if (!ca.FieldsOf(o).TryGet(cls == ClLodGroup ? "m_LODs"u8 : "States"u8, out var lv) || lv.Kind != CookedValueKind.List || !lv.TryGetBlock(out var levels)) continue;
            bool haveFull = false;
            for (int i = 0; i < levels.Count; i++)
            {
                if (!levels[i].TryGetBlock(out var level)) break;
                var into = haveFull ? lods.Lower : lods.Full;
                bool any = false;
                if (cls != ClLodGroup)
                {
                    if (!level.TryGet("distance"u8, out _)) break;   // some other script's States
                    if (level.TryGet("renderer"u8, out var rv) && ObjectOf(ca, rv) is >= 0 and var one) { into.Add(one); any = true; }
                }
                else if (level.TryGet("renderers"u8, out var rl) && rl.TryGetBlock(out var rs))
                    for (int k = 0; k < rs.Count; k++)
                        if (rs[k].TryGetBlock(out var rf) && rf.TryGet("renderer"u8, out var rr) && ObjectOf(ca, rr) is >= 0 and var many) { into.Add(many); any = true; }
                haveFull |= any;
            }
        }
        lods.Lower.ExceptWith(lods.Full);
        foreach (int r in lods.Full)
            for (int g = ca.Object(r).Owner, guard = 0; g >= 0 && guard < 1024 && lods.OnFullPath.Add(g); g = ca.Object(g).Parent, guard++) { }
        return lods;
    }

    static void Walk(CookedAsset ca, int go, Matrix4x4 parent, bool isPrefabRoot, string path, bool lowName, Lods lods,
        List<VisibleRenderer> found, int maxParts, ref bool truncated)
    {
        if (truncated) return;
        var goFields = ca.FieldsOf(go);
        string name = Text(ca, goFields, "m_Name"u8) ?? "";
        if (!isPrefabRoot && !Bool(goFields, "m_IsActive"u8, true)) return;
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

        var world = parent;
        if (!isPrefabRoot && transformObj >= 0) world = LocalMatrix(ca.FieldsOf(transformObj)) * parent;

        if (rendererObj >= 0 && !lods.Lower.Contains(rendererObj) && (!lowName || lods.Full.Contains(rendererObj))
            && Bool(ca.FieldsOf(rendererObj), "m_Enabled"u8, true)
            && !name.Replace("_", "").Contains("shadowproxy", StringComparison.OrdinalIgnoreCase))
        {
            var rf = ca.FieldsOf(rendererObj);
            AssetId meshRef = default;
            bool have = false;
            if (filterObj >= 0 && ca.FieldsOf(filterObj).TryGet("m_Mesh"u8, out var mv) && TryRef(mv, out meshRef)) have = true;
            else if (skinned && rf.TryGet("m_Mesh"u8, out mv) && TryRef(mv, out meshRef)) have = true;
            if (have)
            {
                if (found.Count >= maxParts) { truncated = true; return; }
                var mats = new List<AssetId>();
                if (rf.TryGet("m_Materials"u8, out var ml) && ml.TryGetBlock(out var mb))
                    for (int i = 0; i < mb.Count; i++) mats.Add(TryRef(mb[i], out var m) ? m : default);
                found.Add(new VisibleRenderer { GameObject = go, Renderer = rendererObj, Skinned = skinned, Mesh = meshRef, Materials = mats.ToArray(), World = world, Path = path });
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
            // a name that says "lower LOD" is believed unless a LOD component shows something under it at full detail
            bool low = lowName || IsLowerLod(names[k], names);
            if (low && !lods.OnFullPath.Contains(child)) continue;
            if (IsMotionBlurProxy(names[k])) continue;
            Walk(ca, child, world, false, path, low, lods, found, maxParts, ref truncated);
        }
    }

    // ---- rigged meshes ----

    /// <summary>A rigged mesh is stored in its bind space; the game draws bind pose * bone for every vertex, whatever the
    /// renderer's own transform says. Null when the bones can't be read (then the mesh is drawn as stored).</summary>
    static MeshData Pose(CookedAsset ca, in VisibleRenderer v, MeshData mesh)
    {
        if (mesh.BoneIndices == null || mesh.BindPoses == null) return null;
        var bones = Bones(ca, v.Renderer);
        if (bones.Length == 0) return null;
        var mats = new Matrix4x4[mesh.BindPoses.Length];
        bool any = false;
        for (int b = 0; b < mats.Length; b++)
        {
            mats[b] = v.World;   // a bone the prefab doesn't name: where the renderer is
            if (b >= bones.Length || bones[b] < 0) continue;
            mats[b] = mesh.BindPoses[b] * WorldOf(ca, bones[b]);
            any = true;
        }
        if (!any) return null;
        int n = mesh.Positions.Length;
        var pos = new Vector3[n];
        var nrm = mesh.Normals != null ? new Vector3[n] : null;
        for (int i = 0; i < n; i++)
        {
            Vector3 p = Vector3.Zero, q = Vector3.Zero;
            for (int k = 0; k < 4; k++)
            {
                float w = mesh.BoneWeights[i * 4 + k];
                if (w <= 0f) continue;
                ref readonly var m = ref mats[mesh.BoneIndices[i * 4 + k]];
                p += Vector3.Transform(mesh.Positions[i], m) * w;
                if (nrm != null) q += Vector3.TransformNormal(mesh.Normals[i], m) * w;
            }
            pos[i] = p;
            if (nrm != null) nrm[i] = q.LengthSquared() > 1e-12f ? Vector3.Normalize(q) : Vector3.UnitY;
        }
        return new MeshData
        {
            Name = mesh.Name, Positions = pos, Normals = nrm, Uv0 = mesh.Uv0, Uv1 = mesh.Uv1, Colors = mesh.Colors, Submeshes = mesh.Submeshes, LodLevel = mesh.LodLevel,
        };
    }

    /// <summary>The GameObject of each of a SkinnedMeshRenderer's bones (-1: none).</summary>
    internal static int[] Bones(CookedAsset ca, int renderer)
    {
        if (!ca.FieldsOf(renderer).TryGet("m_Bones"u8, out var bl) || !bl.TryGetBlock(out var bb)) return Array.Empty<int>();
        var bones = new int[bb.Count];
        for (int b = 0; b < bones.Length; b++) bones[b] = ObjectOf(ca, bb[b]) is >= 0 and var t ? ca.Object(t).Owner : -1;
        return bones;
    }

    /// <summary>A GameObject's local-to-prefab matrix (the prefab's own root transform left out, as in the walk).</summary>
    static Matrix4x4 WorldOf(CookedAsset ca, int go)
    {
        var m = Matrix4x4.Identity;
        bool scene = ca.Kind == CookedKind.Scene;
        for (int g = go, guard = 0; g >= 0 && guard < 1024; guard++)
        {
            int up = ca.Object(g).Parent;
            if (up < 0 && !scene) break;
            if (TransformOf(ca, g) is >= 0 and var t) m *= LocalMatrix(ca.FieldsOf(t));
            g = up;
        }
        return m;
    }

    internal static int TransformOf(CookedAsset ca, int go)
    {
        foreach (int c in ca.ComponentsOf(go)) if ((ca.Object(c).Flags & CookedObjectFlags.Transform) != 0) return c;
        return -1;
    }

    /// <summary>The object a reference points at inside the same asset, or -1.</summary>
    internal static int ObjectOf(CookedAsset ca, CookedValueRef v)
    {
        if (v.Kind == CookedValueKind.LocalRef) return v.LocalObject;
        return v.Kind == CookedValueKind.Ref && v.TryGetReference(out long id, out AssetGuid guid, out _) && guid.IsEmpty && ca.TryFindObject(id, out int o) ? o : -1;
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
        LocalTrs(tf, out var pos, out var rot, out var scl);
        return Matrix4x4.CreateScale(scl) * Matrix4x4.CreateFromQuaternion(rot) * Matrix4x4.CreateTranslation(pos);
    }

    internal static void LocalTrs(CookedBlock tf, out Vector3 pos, out Quaternion rot, out Vector3 scl)
    {
        pos = Vector3.Zero; scl = Vector3.One; rot = Quaternion.Identity;
        if (tf.TryGet("m_LocalPosition"u8, out var pv) && Vec(pv, 3, out var p)) pos = new Vector3(p.X, p.Y, p.Z);
        if (tf.TryGet("m_LocalRotation"u8, out var rv) && Vec(rv, 4, out var q)) rot = Quaternion.Normalize(new Quaternion(q.X, q.Y, q.Z, q.W));
        if (tf.TryGet("m_LocalScale"u8, out var sv) && Vec(sv, 3, out var s)) scl = new Vector3(s.X, s.Y, s.Z);
        if (float.IsNaN(rot.X) || rot.LengthSquared() < 1e-8f) rot = Quaternion.Identity;
    }

    // ---- cooked-value helpers (Unity-shaped fields; numbers may be numeric forms or text) ----

    internal static string Text(CookedAsset ca, CookedBlock block, ReadOnlySpan<byte> key)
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
