using System.Collections.Specialized;
using System.Globalization;
using System.Text;
using Ferrite.Content;
using Ferrite.Content.Format;

namespace Ferrite.Export;

/// <summary>
/// Cooked assets (prefabs, scenes, models, .asset / .mat data) as JSON-able trees: root GameObjects with their
/// components (MonoBehaviours named from the ScriptIndex) and children, or a non-GameObject asset's objects with
/// their fields. References resolve to source paths through the store; a reference inside the asset is "#id", and every
/// GameObject, component and object carries its "id" in the same form. One to
/// something the cooker left out (Unity's m_PrefabInstance records, stripped LOD renderers) says "#id (not in this file)".
/// </summary>
public sealed class CookedJson : IDisposable
{
    readonly FerriteStore _store;
    readonly PinnedBlob _si;   // ScriptIndex table (MonoBehaviour script paths), optional

    public CookedJson(FerriteStore store)
    {
        _store = store;
        var si = ScriptIndexTable.Read(store);
        if (si != null) _si = store.Pin(si);
    }

    public void Dispose() => _si?.Dispose();

    /// <summary>fieldDepth 0: component types only; 1: fields of non-Transform components; 2: all fields.</summary>
    public unsafe object AssetTree(CookedAsset ca, int fieldDepth = 2, int maxDepth = 40, int maxObjects = 200)
    {
        var roots = new List<object>();
        bool anyGo = false;
        foreach (int r in ca.Roots)
            if ((ca.Object(r).Flags & CookedObjectFlags.GameObject) != 0) { anyGo = true; roots.Add(Go(ca, r, 0, fieldDepth, maxDepth)); }
        if (anyGo) return roots.Count == 1 ? roots[0] : roots;
        var objs = new List<object>();
        for (int o = 0; o < ca.ObjectCount && o < maxObjects; o++)
        {
            var d = new OrderedDictionary { ["type"] = TypeName(ca, o), ["id"] = Id(ca, o) };
            if (fieldDepth > 0) d["fields"] = Block(ca, ca.FieldsOf(o), 0);
            objs.Add(d);
        }
        return objs.Count == 1 ? objs[0] : objs;
    }

    public unsafe string TypeName(CookedAsset ca, int o)
    {
        var ob = ca.Object(o);
        if (ob.ClassId == 114)   // MonoBehaviour: the script's class
        {
            if (_si != null && ob.Script >= 0 && ca.TryGetScript(o, out var sg)
                && ScriptIndexView.TryOpen(_si.Pointer, _si.Length, out var si) && si.TryGetScript(sg, out var sp, out _))
            {
                string cls = Path.GetFileNameWithoutExtension(Encoding.UTF8.GetString(sp));
                if (!string.IsNullOrEmpty(cls)) return cls;
            }
            var gf = ca.FieldsOf(o);
            if (gf.TryGet("m_EditorClassIdentifier"u8, out var ec) && ec.Kind == CookedValueKind.String)
            {
                string id = Encoding.UTF8.GetString(ec.Text);
                int cc = id.IndexOf("::", StringComparison.Ordinal);
                if (cc >= 0) id = id[(cc + 2)..];
                if (id.Length > 0) return id;
            }
        }
        var tn = ca.TypeNameOf(o);
        if (!tn.IsEmpty) return Encoding.UTF8.GetString(tn);
        return UnityClassName(ob.ClassId) ?? $"class {ob.ClassId}";
    }

    static string Id(CookedAsset ca, int o) => $"#{ca.Object(o).FileId}";

    object Go(CookedAsset ca, int go, int depth, int fieldDepth, int maxDepth)
    {
        var gf = ca.FieldsOf(go);
        var d = new OrderedDictionary
        {
            ["name"] = gf.TryGet("m_Name"u8, out var nv) ? Value(ca, nv, 0) : "",
            ["id"] = Id(ca, go),
            ["active"] = gf.TryGet("m_IsActive"u8, out var av) ? Value(ca, av, 0) : null,
        };
        var comps = new List<object>();
        foreach (int c in ca.ComponentsOf(go))
        {
            var cd = new OrderedDictionary { ["type"] = TypeName(ca, c), ["id"] = Id(ca, c) };
            if (fieldDepth > 1 || (fieldDepth == 1 && ca.Object(c).ClassId != 4)) cd["fields"] = Block(ca, ca.FieldsOf(c), 0);
            comps.Add(cd);
        }
        d["components"] = comps;
        var kidsIdx = ca.ChildrenOf(go);
        if (depth < maxDepth)
        {
            var kids = new List<object>();
            foreach (int k in kidsIdx) kids.Add(Go(ca, k, depth + 1, fieldDepth, maxDepth));
            if (kids.Count > 0) d["children"] = kids;
        }
        else if (kidsIdx.Length > 0) d["children"] = $"({kidsIdx.Length} more)";
        return d;
    }

    public object Block(CookedAsset ca, CookedBlock b, int depth)
    {
        var d = new OrderedDictionary();
        for (int i = 0; i < b.Count; i++) d[Encoding.UTF8.GetString(b.KeyAt(i))] = Value(ca, b[i], depth + 1);
        return d;
    }

    public object Value(CookedAsset ca, CookedValueRef v, int depth)
    {
        if (depth > 16) return "…";
        switch (v.Kind)
        {
            case CookedValueKind.Map:
                if (!v.TryGetBlock(out var mb)) return null;
                if (IsVector(v.Form)) return Vec(v);
                return Block(ca, mb, depth);
            case CookedValueKind.List:
            {
                if (!v.TryGetBlock(out var lb)) return null;
                var l = new List<object>(Math.Min(lb.Count, 4096));
                for (int i = 0; i < lb.Count && i < 4096; i++) l.Add(Value(ca, lb[i], depth + 1));
                if (lb.Count > 4096) l.Add($"… {lb.Count - 4096} more");
                return l;
            }
            case CookedValueKind.Ref:
            case CookedValueKind.LocalRef:
            {
                if (!v.TryGetReference(out long fileId, out var guid, out _)) return null;
                if (v.Kind == CookedValueKind.LocalRef || guid.IsEmpty)
                    return fileId == 0 ? null : ca.TryFindObject(fileId, out _) ? $"#{fileId}" : $"#{fileId} (not in this file)";   // editor records and stripped renderers aren't cooked
                string p = RefPath(new AssetId(guid, fileId));
                return p != null ? (fileId != 0 ? $"{p} #{fileId}" : p) : $"{guid}:{fileId}";
            }
            case CookedValueKind.String:
                return v.Text.IsEmpty ? "" : Encoding.UTF8.GetString(v.Text);
            default:
                if (IsVector(v.Form)) return Vec(v);
                if (CookedNumbers.IsNumber(v.Form)) return (double)CookedNumbers.Single(in v.Record);
                return null;
        }
    }

    static bool IsVector(CookedValueForm f) => f is CookedValueForm.Vector2 or CookedValueForm.Vector3 or CookedValueForm.Vector4 or CookedValueForm.Color;

    static object Vec(CookedValueRef v)
    {
        if (!v.TryGetBlock(out var b)) return null;
        var l = new List<object>(b.Count);
        for (int i = 0; i < b.Count; i++) l.Add((double)CookedNumbers.Single(in b.ValueAt(i)));
        return l;
    }

    /// <summary>An asset id -> its source path (the exact sub-asset entry first, then the guid's main asset).</summary>
    public string RefPath(AssetId id)
    {
        if (_store == null) return null;
        if (_store.TryFindById(id, out var p, out int e) || _store.TryFindById(new AssetId(id.Guid, 0L), out p, out e) || _store.TryFindByGuidOnly(id.Guid, out p, out e))
        {
            var s = _store.PathOf(p, e);
            if (!string.IsNullOrEmpty(s)) return s;
        }
        return null;
    }

    /// <summary>Common Unity class ids (the ones cooked assets use).</summary>
    public static string UnityClassName(int id) => id switch
    {
        1 => "GameObject", 4 => "Transform", 20 => "Camera", 21 => "Material", 23 => "MeshRenderer", 25 => "Renderer",
        28 => "Texture2D", 33 => "MeshFilter", 43 => "Mesh", 48 => "Shader", 49 => "TextAsset", 54 => "Rigidbody",
        56 => "Collider", 64 => "MeshCollider", 65 => "BoxCollider", 74 => "AnimationClip", 82 => "AudioSource",
        83 => "AudioClip", 90 => "Avatar", 95 => "Animator", 108 => "Light", 111 => "Animation", 114 => "MonoBehaviour",
        115 => "MonoScript", 135 => "SphereCollider", 136 => "CapsuleCollider", 137 => "SkinnedMeshRenderer",
        156 => "TerrainData", 198 => "ParticleSystem", 199 => "ParticleSystemRenderer", 205 => "LODGroup",
        212 => "SpriteRenderer", 213 => "Sprite", 218 => "Terrain", 220 => "LightProbeGroup", 222 => "CanvasRenderer",
        223 => "Canvas", 224 => "RectTransform", 225 => "CanvasGroup", 1001 => "PrefabInstance", _ => null,
    };
}
