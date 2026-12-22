using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ferrite.Content;
using Ferrite.Content.Format;

namespace Ferrite.Export;

/// <summary>How one animation clip went onto the exported skeleton.</summary>
/// <param name="Bones">nodes the clip moves</param>
/// <param name="MissingBones">bones the clip names that the asset doesn't have (their curves are left out); often just the animators' helper bones</param>
/// <param name="MovedBones">bones the clip holds still somewhere else than the asset does, relative to their parent</param>
/// <param name="OwnFile">the clip was made in the asset's own source file, on this skeleton</param>
public sealed record GltfClip(string Name, int Bones, int MissingBones, int MovedBones, bool OwnFile = false)
{
    /// <summary>The clip was made on a skeleton of other proportions: played on this one the body comes out distorted.
    /// Export the clip's own model file to see it on the skeleton it was made for.</summary>
    public bool OtherSkeleton => !OwnFile && Bones > 0 && (MovedBones > Bones * 0.25f || MissingBones > Bones * 4);
}

public sealed class GltfResult
{
    public byte[] Glb;
    public int Nodes, Meshes, Skins, Textures;
    public bool Truncated;
    public List<GltfClip> Clips = new();
}

/// <summary>
/// A Prefab, Model or Scene as binary glTF (.glb): its GameObject tree, the meshes the game shows up close, rigged meshes with
/// their skeleton, colour and normal textures, and animation clips. A model file (.fbx) brings the clips made in it, on the
/// skeleton they were made for; clips from elsewhere can be added and are matched by bone path. glTF is right-handed: X is mirrored, as in the OBJ export.
/// </summary>
public sealed class GltfExporter
{
    readonly FerriteStore _store;
    public int MaxTextureSize = 1024;

    public GltfExporter(FerriteStore store) => _store = store ?? throw new ArgumentNullException(nameof(store));

    /// <summary>The clips that were imported from the same source file as an entry (an .fbx's own animations).</summary>
    public List<(ContentPack pack, int entry)> OwnClips(AssetGuid guid)
    {
        var own = new List<(ContentPack, int)>();
        if (guid.IsEmpty) return own;
        foreach (var p in _store.Packs)
        {
            for (int i = 0; i < p.EntryCount; i++)
                if (p.Entries[i].Kind == CookedKind.Clip && !p.Entries[i].IsTombstone && p.Entries[i].Id.Guid == guid) own.Add((p, i));
            if (own.Count > 0) break;   // the client and server packs hold the same clips
        }
        return own;
    }

    /// <summary>Exports an entry with the clips of its own file and any others given.</summary>
    public GltfResult Export(ContentPack pack, int entry, IEnumerable<(ContentPack pack, int entry)> moreClips = null)
    {
        var clips = OwnClips(pack.Entries[entry].Id.Guid);
        int own = clips.Count;
        if (moreClips != null)
        {
            var have = clips.Select(c => c.pack.Entries[c.entry].Id).ToHashSet();
            foreach (var c in moreClips) if (have.Add(c.pack.Entries[c.entry].Id)) clips.Add(c);
        }
        return Export(_store.ReadBlob(pack, entry), clips.Select(c => _store.ReadBlob(c.pack, c.entry)), own);
    }

    /// <summary>Exports a cooked Prefab / Model / Scene blob with cooked Clip blobs; null when it isn't such an asset.</summary>
    /// <param name="ownClips">how many of the clips, from the first, come from the asset's own source file</param>
    public unsafe GltfResult Export(byte[] blob, IEnumerable<byte[]> clips = null, int ownClips = 0)
    {
        if (blob == null) return null;
        fixed (byte* p = blob)
        {
            if (!CookedAsset.TryOpen(p, blob.Length, out CookedAsset ca)) return null;
            var w = new Writer(_store, MaxTextureSize);
            if (!w.Tree(ca)) return null;
            w.Renderers(ca);
            int at = 0;
            foreach (var cb in clips ?? Array.Empty<byte[]>())
            {
                bool own = at++ < ownClips;
                if (cb != null) fixed (byte* c = cb) if (CookedClip.TryOpen(c, cb.Length, out CookedClip clip)) w.Animation(clip, own);
            }
            return w.Finish();
        }
    }

    sealed class Writer
    {
        readonly FerriteStore _store;
        readonly int _maxTexture;
        readonly GltfResult _result = new();
        readonly MemoryStream _bin = new();
        readonly JsonArray _nodes = new(), _meshes = new(), _skins = new(), _materials = new(), _textures = new(), _images = new(), _accessors = new(), _views = new(), _animations = new(), _roots = new();
        readonly Dictionary<int, int> _nodeOf = new();                       // GameObject -> node
        readonly List<(string name, int parent, Vector3 pos, bool hasAnimator)> _info = new();   // per node, Unity space
        readonly List<Dictionary<string, int>> _kids = new();                // per node: child name -> node (the first of a name, as Unity binds)
        readonly Dictionary<AssetId, MeshData> _meshCache = new();
        readonly Dictionary<AssetId, Attributes> _attributes = new();
        readonly Dictionary<string, int> _meshOf = new();
        readonly Dictionary<AssetId, int> _materialOf = new(), _textureOf = new();

        sealed class Attributes { public JsonObject Json; public int[] Indices; }

        public Writer(FerriteStore store, int maxTexture) { _store = store; _maxTexture = maxTexture; }

        // ---- the GameObject tree ----

        public bool Tree(CookedAsset ca)
        {
            bool scene = ca.Kind == CookedKind.Scene;
            foreach (int r in ca.Roots)
            {
                if ((ca.Object(r).Flags & CookedObjectFlags.GameObject) == 0) continue;
                _roots.Add(Node(ca, r, -1, !scene, 0));
                if (!scene) break;
            }
            return _nodes.Count > 0;
        }

        int Node(CookedAsset ca, int go, int parent, bool isPrefabRoot, int depth)
        {
            int me = _nodes.Count;
            string name = PrefabMeshes.Text(ca, ca.FieldsOf(go), "m_Name"u8) ?? "";
            var node = new JsonObject { ["name"] = name };
            _nodes.Add(node);
            _nodeOf[go] = me;
            var pos = Vector3.Zero;
            if (!isPrefabRoot && PrefabMeshes.TransformOf(ca, go) is >= 0 and var t)
            {
                PrefabMeshes.LocalTrs(ca.FieldsOf(t), out pos, out var rot, out var scl);
                if (pos != Vector3.Zero) node["translation"] = Floats(-pos.X, pos.Y, pos.Z);
                if (rot != Quaternion.Identity) node["rotation"] = Floats(rot.X, -rot.Y, -rot.Z, rot.W);
                if (scl != Vector3.One) node["scale"] = Floats(scl.X, scl.Y, scl.Z);
            }
            bool animator = false;
            foreach (int c in ca.ComponentsOf(go)) animator |= ca.Object(c).ClassId is 95 or 111;
            _info.Add((name, parent, pos, animator));
            _kids.Add(new Dictionary<string, int>());
            if (depth > 512) return me;
            var children = new JsonArray();
            foreach (int k in ca.ChildrenOf(go))
            {
                if ((ca.Object(k).Flags & CookedObjectFlags.GameObject) == 0) continue;
                int kid = Node(ca, k, me, false, depth + 1);
                children.Add(kid);
                _kids[me].TryAdd(_info[kid].name, kid);
            }
            if (children.Count > 0) node["children"] = children;
            return me;
        }

        // ---- meshes, skeletons, materials ----

        public void Renderers(CookedAsset ca)
        {
            foreach (var v in PrefabMeshes.Visible(ca, PrefabMeshes.DefaultMaxParts, out _result.Truncated))
            {
                var mesh = PrefabMeshes.MeshFor(_store, v.Mesh, _meshCache);
                if (mesh == null) continue;
                int[] bones = v.Skinned && mesh.BoneIndices != null ? PrefabMeshes.Bones(ca, v.Renderer) : Array.Empty<int>();
                bool rigged = bones.Any(b => b >= 0);
                var node = (JsonObject)_nodes[_nodeOf[v.GameObject]];
                node["mesh"] = Mesh(v.Mesh, mesh, v.Materials, rigged);
                if (rigged) node["skin"] = Skin(mesh, bones, _nodeOf[v.GameObject]);
            }
        }

        int Mesh(AssetId id, MeshData m, AssetId[] materials, bool rigged)
        {
            string key = id + "|" + rigged + "|" + string.Join(",", materials);
            if (_meshOf.TryGetValue(key, out int have)) return have;
            if (!_attributes.TryGetValue(id, out var at))
            {
                var a = new JsonObject { ["POSITION"] = Accessor(Mirror(m.Positions), 34962, bounds: true) };
                if (m.Normals != null) a["NORMAL"] = Accessor(Mirror(m.Normals), 34962);
                if (m.Uv0 != null) a["TEXCOORD_0"] = Accessor(Array.ConvertAll(m.Uv0, t => new Vector2(t.X, 1f - t.Y)), 34962);
                if (m.Uv1 != null) a["TEXCOORD_1"] = Accessor(Array.ConvertAll(m.Uv1, t => new Vector2(t.X, 1f - t.Y)), 34962);
                if (m.BoneIndices != null)
                {
                    a["JOINTS_0"] = Accessor(Array.ConvertAll(m.BoneIndices, b => (ushort)b), "VEC4", 4, 5123, 34962);
                    a["WEIGHTS_0"] = Accessor(m.BoneWeights, "VEC4", 4, 5126, 34962);
                }
                at = _attributes[id] = new Attributes { Json = a, Indices = new int[m.Submeshes.Count] };
                for (int s = 0; s < m.Submeshes.Count; s++)
                {
                    var src = m.Submeshes[s];
                    var idx = new uint[src.Length];
                    for (int i = 0; i + 2 < src.Length; i += 3) { idx[i] = (uint)src[i]; idx[i + 1] = (uint)src[i + 2]; idx[i + 2] = (uint)src[i + 1]; }   // mirrored: turn the winding round
                    at.Indices[s] = Accessor(idx, "SCALAR", 1, 5125, 34963);
                }
            }
            var attributes = (JsonObject)at.Json.DeepClone();
            if (!rigged) { attributes.Remove("JOINTS_0"); attributes.Remove("WEIGHTS_0"); }
            var primitives = new JsonArray();
            for (int s = 0; s < at.Indices.Length; s++)
            {
                var pr = new JsonObject { ["attributes"] = attributes.DeepClone(), ["indices"] = at.Indices[s] };
                int mat = Material(s < materials.Length ? materials[s] : materials.Length > 0 ? materials[^1] : default);
                if (mat >= 0) pr["material"] = mat;
                primitives.Add(pr);
            }
            _meshes.Add(new JsonObject { ["name"] = m.Name, ["primitives"] = primitives });
            return _meshOf[key] = _meshes.Count - 1;
        }

        int Skin(MeshData m, int[] bones, int rendererNode)
        {
            var joints = new JsonArray();
            var inverse = new Matrix4x4[m.BindPoses.Length];
            for (int b = 0; b < inverse.Length; b++)
            {
                bool known = b < bones.Length && bones[b] >= 0 && _nodeOf.ContainsKey(bones[b]);
                joints.Add(known ? _nodeOf[bones[b]] : rendererNode);   // a bone the asset doesn't name: where the renderer is
                var x = known ? m.BindPoses[b] : Matrix4x4.Identity;
                x.M12 = -x.M12; x.M13 = -x.M13; x.M21 = -x.M21; x.M31 = -x.M31; x.M41 = -x.M41;   // mirrored in X on both sides
                x.M14 = x.M24 = x.M34 = 0f; x.M44 = 1f;
                inverse[b] = x;   // rows of a row-vector matrix = columns of glTF's
            }
            _skins.Add(new JsonObject
            {
                ["joints"] = joints,
                ["inverseBindMatrices"] = Accessor(MemoryMarshal.Cast<Matrix4x4, float>(inverse).ToArray(), "MAT4", 16, 5126, 0),
            });
            return _skins.Count - 1;
        }

        unsafe int Material(AssetId id)
        {
            if (id.Guid.IsEmpty) return -1;
            if (_materialOf.TryGetValue(id, out int have)) return have;
            var pbr = new JsonObject { ["metallicFactor"] = 0, ["roughnessFactor"] = 0.9 };
            var mat = new JsonObject { ["pbrMetallicRoughness"] = pbr };
            if (_store.TryFindById(RenderMaterialFormat.Id(id), out var mp, out int me) && _store.ReadBlob(mp, me) is { } mb)
                fixed (byte* p = mb)
                    if (CookedRenderMaterial.TryOpen(p, mb.Length, out var rm))
                    {
                        mat["name"] = Encoding.UTF8.GetString(rm.Name);
                        if ((rm.Flags & RenderMaterialFlags.AlphaTest) != 0) mat["alphaMode"] = "MASK";
                        else if ((rm.Flags & RenderMaterialFlags.Transparent) != 0) mat["alphaMode"] = "BLEND";
                        if ((rm.Flags & RenderMaterialFlags.DoubleSided) != 0) mat["doubleSided"] = true;
                        bool alpha = mat.ContainsKey("alphaMode");
                        if (Texture(MaterialTextures.AlbedoId(rm), alpha ? 0 : 1) is >= 0 and var colour) pbr["baseColorTexture"] = new JsonObject { ["index"] = colour };
                        if (Texture(MaterialTextures.NormalId(rm), 2) is >= 0 and var normal) mat["normalTexture"] = new JsonObject { ["index"] = normal };
                    }
            _materials.Add(mat);
            return _materialOf[id] = _materials.Count - 1;
        }

        /// <param name="use">0 colour with alpha, 1 opaque colour (the alpha holds something else: smoothness, a mask), 2 normal map</param>
        int Texture(RenderMaterialTexture? slot, int use)
        {
            if (slot is not { } t) return -1;
            var key = t.Texture.Guid.IsEmpty ? t.Reference : t.Texture;
            key = new AssetId(key.Guid, unchecked(key.ObjectId * 4 + use));
            if (_textureOf.TryGetValue(key, out int have)) return have;
            var img = MaterialTextures.Decode(_store, t, _maxTexture, normalPicture: use == 2);
            if (img == null) return _textureOf[key] = -1;
            if (use == 1) for (int i = 3; i < img.Pixels.Length; i += 4) img.Pixels[i] = 255;
            int view = View(PngWriter.EncodeRgba(img), 0);
            _images.Add(new JsonObject { ["bufferView"] = view, ["mimeType"] = "image/png" });
            _textures.Add(new JsonObject { ["source"] = _images.Count - 1 });
            return _textureOf[key] = _textures.Count - 1;
        }

        // ---- animation ----

        public void Animation(CookedClip clip, bool own)
        {
            // a clip's paths start at the object with the Animator, which isn't always the root: take the node that fits most of them
            var paths = new HashSet<string>();
            var curves = clip.Curves;
            foreach (var c in curves) if (Bone(c)) paths.Add(Encoding.UTF8.GetString(clip.String(c.PathOffset, c.PathLength)));
            if (paths.Count == 0) return;
            int start = 0, fits = -1;
            for (int n = 0; n < _info.Count; n++)
            {
                if (n > 0 && _kids[n].Count == 0) continue;
                int f = 0;
                foreach (string p in paths) if (Find(n, p) >= 0) f++;
                if (_info[n].hasAnimator) f++;   // between equals the Animator's own object
                if (f > fits) { fits = f; start = n; }
            }

            var samplers = new JsonArray();
            var channels = new JsonArray();
            var times = new Dictionary<int, int>();
            var done = new HashSet<(int, ClipCurveTarget)>();
            var moved = new HashSet<int>(); var bones = new HashSet<int>(); var missing = new HashSet<string>();
            var values = clip.Values;
            foreach (var c in curves)
            {
                if (!Bone(c)) continue;
                string path = Encoding.UTF8.GetString(clip.String(c.PathOffset, c.PathLength));
                int node = Find(start, path);
                if (node < 0) { missing.Add(path); continue; }
                if (!done.Add((node, c.Target))) continue;
                bones.Add(node);
                int n = c.Samples;
                int output;
                if (c.Target == ClipCurveTarget.Rotation)
                {
                    var q = new Quaternion[n];
                    for (int i = 0; i < n; i++)
                    {
                        int o = c.ValueIndex + i * 4;
                        var r = new Quaternion(values[o], -values[o + 1], -values[o + 2], values[o + 3]);
                        r = r.LengthSquared() > 1e-8f ? Quaternion.Normalize(r) : Quaternion.Identity;
                        if (i > 0 && Quaternion.Dot(q[i - 1], r) < 0f) r = -r;   // the short way round
                        q[i] = r;
                    }
                    output = Accessor(MemoryMarshal.Cast<Quaternion, float>(q).ToArray(), "VEC4", 4, 5126, 0);
                }
                else
                {
                    bool position = c.Target == ClipCurveTarget.Position;
                    var v = new Vector3[n];
                    for (int i = 0; i < n; i++)
                    {
                        int o = c.ValueIndex + i * 3;
                        v[i] = new Vector3(position ? -values[o] : values[o], values[o + 1], values[o + 2]);
                    }
                    // a bone that stays put in the clip but sits elsewhere in the asset: another skeleton
                    if (position && node != start && n == 1 && _info[node].parent != start && Vector3.Distance(new Vector3(-v[0].X, v[0].Y, v[0].Z), _info[node].pos) > 0.01f) moved.Add(node);
                    output = Accessor(v, 0);
                }
                if (!times.TryGetValue(n, out int input))
                {
                    var t = new float[n];
                    for (int i = 1; i < n; i++) t[i] = Math.Max(clip.Length, 1e-3f) * i / (n - 1);
                    times[n] = input = Accessor(t, "SCALAR", 1, 5126, 0, new JsonArray(0f), new JsonArray(t[^1]));
                }
                samplers.Add(new JsonObject { ["input"] = input, ["output"] = output, ["interpolation"] = "LINEAR" });
                channels.Add(new JsonObject
                {
                    ["sampler"] = samplers.Count - 1,
                    ["target"] = new JsonObject { ["node"] = node, ["path"] = c.Target switch { ClipCurveTarget.Position => "translation", ClipCurveTarget.Rotation => "rotation", _ => "scale" } },
                });
            }
            string name = Encoding.UTF8.GetString(clip.Name);
            _result.Clips.Add(new GltfClip(name, bones.Count, missing.Count, moved.Count, own));
            if (channels.Count > 0) _animations.Add(new JsonObject { ["name"] = name, ["samplers"] = samplers, ["channels"] = channels });
        }

        // sampled bone curves; the others are script and material parameters, which glTF has no place for
        static bool Bone(in ClipCurveRecord c) => c.Form == ClipCurveForm.Samples && c.Samples > 0 && (c.Flags & ClipCurveFlags.Reference) == 0
            && c.Target switch { ClipCurveTarget.Rotation => c.Channels == 4, ClipCurveTarget.Position or ClipCurveTarget.Scale => c.Channels == 3, _ => false };

        int Find(int from, string path)
        {
            if (path.Length == 0) return from;
            foreach (string part in path.Split('/')) if (!_kids[from].TryGetValue(part, out from)) return -1;
            return from;
        }

        // ---- buffers ----

        static Vector3[] Mirror(Vector3[] v) => Array.ConvertAll(v, p => new Vector3(-p.X, p.Y, p.Z));

        static JsonArray Floats(params float[] v) { var a = new JsonArray(); foreach (float f in v) a.Add(float.IsFinite(f) ? f : 0f); return a; }

        int View(ReadOnlySpan<byte> data, int target)
        {
            while (_bin.Length % 4 != 0) _bin.WriteByte(0);
            var v = new JsonObject { ["buffer"] = 0, ["byteOffset"] = _bin.Length, ["byteLength"] = data.Length };
            if (target != 0) v["target"] = target;
            _bin.Write(data);
            _views.Add(v);
            return _views.Count - 1;
        }

        int Accessor(Vector2[] v, int target) => Accessor(MemoryMarshal.Cast<Vector2, float>(v).ToArray(), "VEC2", 2, 5126, target);

        int Accessor(Vector3[] v, int target, bool bounds = false)
        {
            JsonArray min = null, max = null;
            if (bounds)
            {
                Vector3 a = new(float.MaxValue), b = new(float.MinValue);
                foreach (var p in v) { a = Vector3.Min(a, p); b = Vector3.Max(b, p); }
                min = Floats(a.X, a.Y, a.Z); max = Floats(b.X, b.Y, b.Z);
            }
            return Accessor(MemoryMarshal.Cast<Vector3, float>(v).ToArray(), "VEC3", 3, 5126, target, min, max);
        }

        int Accessor<T>(T[] data, string type, int width, int component, int target, JsonArray min = null, JsonArray max = null) where T : unmanaged
        {
            var a = new JsonObject { ["bufferView"] = View(MemoryMarshal.AsBytes<T>(data), target), ["componentType"] = component, ["count"] = data.Length / width, ["type"] = type };
            if (min != null) { a["min"] = min; a["max"] = max; }
            _accessors.Add(a);
            return _accessors.Count - 1;
        }

        public GltfResult Finish()
        {
            while (_bin.Length % 4 != 0) _bin.WriteByte(0);
            var g = new JsonObject
            {
                ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "FerriteTools by bmgjet" },
                ["scene"] = 0, ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = _roots }), ["nodes"] = _nodes,
            };
            foreach (var (key, list) in new[] { ("meshes", _meshes), ("skins", _skins), ("materials", _materials), ("textures", _textures), ("images", _images), ("animations", _animations), ("accessors", _accessors), ("bufferViews", _views) })
                if (list.Count > 0) g[key] = list;
            if (_bin.Length > 0) g["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _bin.Length });
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(g);
            int pad = (4 - json.Length % 4) % 4;
            long total = 12 + 8 + json.Length + pad + (_bin.Length > 0 ? 8 + _bin.Length : 0);
            if (total > int.MaxValue) throw new InvalidDataException("the asset is too large for one .glb file");
            using var ms = new MemoryStream((int)total);
            using (var bw = new BinaryWriter(ms, Encoding.UTF8, true))
            {
                bw.Write(0x46546C67u); bw.Write(2u); bw.Write((uint)total);
                bw.Write((uint)(json.Length + pad)); bw.Write(0x4E4F534Au); bw.Write(json);
                for (int i = 0; i < pad; i++) bw.Write((byte)' ');
                if (_bin.Length > 0) { bw.Write((uint)_bin.Length); bw.Write(0x004E4942u); bw.Write(_bin.GetBuffer(), 0, (int)_bin.Length); }
            }
            _result.Glb = ms.ToArray();
            _result.Nodes = _nodes.Count; _result.Meshes = _meshes.Count; _result.Skins = _skins.Count; _result.Textures = _textures.Count;
            return _result;
        }
    }
}
