using System.Collections.Specialized;
using System.Globalization;
using System.Text;
using Ferrite.Content;
using Ferrite.Content.Format;

namespace Ferrite.Export;

/// <summary>
/// Exports pack entries to ordinary files, by kind:
/// GpuTexture / Texture → .png · RenderMesh (incl. generated LODs) → .obj · Mesh → .server.obj ·
/// AudioClip → .ogg / .wav · VideoClip → .webm (as cooked) · Text → its own extension ·
/// RenderMaterial → .rendermaterial.json · Clip → .anim.json · TerrainData → .height&lt;res&gt;.r16 + .height.png + .terrain.json ·
/// ConvexMesh / TriangleMeshBvh33/34 → .collision.obj (the source mesh it was cooked from) + .collision.json ·
/// Prefab / Scene / Model / Data → .prefab/.scene/.model/.json trees · anything else → .&lt;kind&gt;.bin.
/// Files go under the entry's source path (sub-assets get .&lt;objectId&gt; in the name).
/// </summary>
public sealed class ContentExporter : IDisposable
{
    readonly FerriteStore _store;
    public CookedJson Cooked { get; }

    public ContentExporter(FerriteStore store)
    {
        _store = store;
        Cooked = new CookedJson(store);
    }

    public void Dispose() => Cooked.Dispose();

    /// <summary>Writes one entry; returns the files written (empty when the entry has no data).</summary>
    public List<string> Export(ContentPack pack, int entry, string outDir, bool raw = false)
    {
        var e = pack.Entries[entry];
        return ExportBlob(e.Kind, e.Id, _store.PathOf(pack, entry), _store.ReadBlob(pack, entry), outDir, raw);
    }

    /// <summary>Writes an already-read / edited blob under the entry's source path; same rules as <see cref="Export(ContentPack,int,string,bool)"/>.</summary>
    public unsafe List<string> ExportBlob(CookedKind kind, AssetId id, string path, byte[] blob, string outDir, bool raw = false)
    {
        var written = new List<string>();
        string sub, stem;
        if (!string.IsNullOrEmpty(path))
        {
            var parts = path.Split('/');
            sub = Path.Combine(new[] { outDir }.Concat(parts.Take(parts.Length - 1).Select(Safe)).ToArray());
            stem = Safe(Path.GetFileNameWithoutExtension(parts[^1]));
        }
        else { sub = Path.Combine(outDir, kind.ToString()); stem = Safe(id.ToString().Replace(':', '_')); }
        bool subAsset = id.ObjectId != 0 && kind is CookedKind.Mesh or CookedKind.RenderMesh or CookedKind.Clip or CookedKind.ConvexMesh or CookedKind.TriangleMeshBvh33 or CookedKind.TriangleMeshBvh34;
        if (subAsset) stem += "." + id.ObjectId.ToString(CultureInfo.InvariantCulture);
        Directory.CreateDirectory(sub);
        string F(string ext)
        {
            var p = Path.Combine(sub, stem + ext);
            for (int k = 2; File.Exists(p); k++) p = Path.Combine(sub, $"{stem}_{k}{ext}");
            written.Add(p);
            return p;
        }
        if (blob == null) return written;
        if (raw) { File.WriteAllBytes(F($".{kind}.bin"), blob); return written; }
        fixed (byte* b = blob)
        {
            long n = blob.Length;
            switch (kind)
            {
                case CookedKind.GpuTexture:
                case CookedKind.Texture:
                {
                    var img = kind == CookedKind.GpuTexture ? TextureDecoder.DecodeGpuTexture(b, n) : TextureDecoder.DecodeTexture(b, n);
                    if (img == null) break;
                    PngWriter.WriteRgba(F(".png"), img);
                    return written;
                }
                case CookedKind.RenderMesh:
                case CookedKind.Mesh:
                {
                    var md = kind == CookedKind.RenderMesh ? MeshDecoder.DecodeAnyRenderMesh(_store, b, n) : MeshDecoder.DecodeMesh(b, n);
                    if (md == null) break;
                    File.WriteAllText(F(kind == CookedKind.Mesh ? ".server.obj" : ".obj"), ObjWriter.Write(md, stem));
                    return written;
                }
                case CookedKind.AudioClip:
                {
                    if (!CookedAudioClip.TryOpen(b, n, out CookedAudioClip ac)) break;
                    var h = ac.Header;
                    if (h.Encoding == AudioClipEncoding.Vorbis) { File.WriteAllBytes(F(".ogg"), ac.Data.ToArray()); return written; }
                    if (h.Encoding == AudioClipEncoding.Pcm16) { WavWriter.WritePcm16(F(".wav"), ac.Data.ToArray(), h.Frequency > 0 ? h.Frequency : 44100, Math.Max(1, (int)h.Channels)); return written; }
                    break;
                }
                case CookedKind.Text:
                {
                    if (!CookedText.TryOpen(b, n, out CookedText tx)) break;
                    string ext = Path.GetExtension(path);
                    File.WriteAllBytes(F(string.IsNullOrEmpty(ext) ? ".txt" : ext), tx.Data.ToArray());
                    return written;
                }
                case CookedKind.RenderMaterial:
                {
                    if (!CookedRenderMaterial.TryOpen(b, n, out CookedRenderMaterial rm)) break;
                    File.WriteAllText(F(".rendermaterial.json"), Json.Write(RenderMaterial(rm)));
                    return written;
                }
                case CookedKind.VideoClip:
                {
                    if (!Video(b, n, out var data, out _, out string orig)) break;
                    File.WriteAllBytes(F(VideoExtension(data, orig)), data);
                    return written;
                }
                case CookedKind.Clip:
                {
                    if (!CookedClip.TryOpen(b, n, out CookedClip clip)) break;
                    File.WriteAllText(F(".anim.json"), Json.Write(Clip(clip)));
                    return written;
                }
                case CookedKind.TerrainData:
                {
                    if (!CookedTerrainData.TryOpen(b, n, out CookedTerrainData td)) break;
                    var h = td.Header;
                    int res = h.HeightmapResolution;
                    var hs = td.Heights;
                    if (res > 0 && hs.Length >= res * res)
                    {
                        var r16 = new byte[res * res * 2];   // 16-bit little-endian, rows as stored (Unity: z rows, x columns, south first)
                        var g16 = new ushort[res * res];      // PNG: north up
                        for (int z = 0; z < res; z++)
                            for (int x = 0; x < res; x++)
                            {
                                int i = z * res + x;
                                ushort v = (ushort)Math.Clamp(hs[i] * 65535f + 0.5f, 0f, 65535f);
                                r16[i * 2] = (byte)v; r16[i * 2 + 1] = (byte)(v >> 8);
                                g16[(res - 1 - z) * res + x] = v;
                            }
                        File.WriteAllBytes(F($".height{res}.r16"), r16);
                        PngWriter.WriteGray16(F(".height.png"), res, res, g16);
                    }
                    File.WriteAllText(F(".terrain.json"), Json.Write(Terrain(td)));
                    return written;
                }
                case CookedKind.ConvexMesh:
                case CookedKind.TriangleMeshBvh33:
                case CookedKind.TriangleMeshBvh34:
                {
                    if (!CookedCollisionMesh.TryOpen(b, n, kind, out CookedCollisionMesh cm)) break;
                    var h = cm.Header;
                    var src = CollisionSource(in h);
                    if (src != null) File.WriteAllText(F(".collision.obj"), ObjWriter.Write(src, stem));
                    File.WriteAllText(F(".collision.json"), Json.Write(Collision(cm, kind)));
                    return written;
                }
                default:
                {
                    if (!CookedAsset.TryOpen(b, n, out CookedAsset ca)) break;
                    string ext = kind switch
                    {
                        CookedKind.Prefab => ".prefab.json", CookedKind.Scene => ".scene.json", CookedKind.Model => ".model.json",
                        _ => Path.GetExtension(path) is { Length: > 0 } x ? x + ".json" : ".json",
                    };
                    File.WriteAllText(F(ext), Json.Write(Cooked.AssetTree(ca, kind == CookedKind.Scene ? 1 : 2, 40)));
                    return written;
                }
            }
        }
        File.WriteAllBytes(F($".{kind}.bin"), blob);   // nothing readable: keep the cooked bytes
        return written;
    }

    /// <summary>One-line summary of an entry (kind, size and what it holds).</summary>
    public unsafe string Describe(ContentPack pack, int entry)
    {
        var e = pack.Entries[entry];
        return DescribeBlob(e.Kind, e.Id, e.BlobLength, _store.ReadBlob(pack, entry));
    }

    /// <summary>One-line summary of an already-read / edited blob.</summary>
    public unsafe string DescribeBlob(CookedKind kind, AssetId id, long blobLength, byte[] blob)
    {
        var sb = new StringBuilder($"{kind} {id} {Size(blob?.Length ?? blobLength)}");
        if (blob == null) return sb + " (no data)";
        fixed (byte* b = blob)
        {
            long n = blob.Length;
            switch (kind)
            {
                case CookedKind.GpuTexture when CookedGpuTexture.TryOpen(b, n, out CookedGpuTexture t):
                    sb.Append($" {t.Width}x{t.Height} {t.Format} {t.MipCount} mips{(t.Srgb ? " sRGB" : "")} swizzle {t.Header.SwizzleR}{t.Header.SwizzleG}{t.Header.SwizzleB}{t.Header.SwizzleA}");
                    break;
                case CookedKind.RenderMesh when CookedRenderMesh.TryOpen(b, n, out CookedRenderMesh rm):
                    sb.Append($" {rm.VertexCount} vertices {rm.Header.TriangleCount} triangles{(rm.SharesVertices ? $" generated LOD {rm.Header.LodLevel} of {Cooked.RefPath(rm.Header.Mesh)}" : "")}");
                    break;
                case CookedKind.AudioClip when CookedAudioClip.TryOpen(b, n, out CookedAudioClip ac):
                    sb.Append($" {ac.Header.Encoding} {ac.Header.Channels}ch {ac.Header.Frequency}Hz {(ac.Header.Frequency > 0 ? (double)ac.Header.Frames / ac.Header.Frequency : 0):F1}s");
                    break;
                case CookedKind.Clip when CookedClip.TryOpen(b, n, out CookedClip c):
                    sb.Append($" '{Encoding.UTF8.GetString(c.Name)}' {c.Length:0.###}s {c.FrameRate:0.##}fps {c.Curves.Length} curves {c.Events.Length} events");
                    break;
                case CookedKind.TerrainData when CookedTerrainData.TryOpen(b, n, out CookedTerrainData td):
                    sb.Append($" '{Encoding.UTF8.GetString(td.Name)}' {td.Header.SizeX}x{td.Header.SizeZ}m heightmap {td.Header.HeightmapResolution}");
                    break;
                case CookedKind.ConvexMesh or CookedKind.TriangleMeshBvh33 or CookedKind.TriangleMeshBvh34 when CookedCollisionMesh.TryOpen(b, n, kind, out CookedCollisionMesh cm):
                    sb.Append($" {cm.Header.Shape} {cm.Header.VertexCount} vertices {cm.Header.TriangleCount} triangles from {Cooked.RefPath(cm.Header.Mesh)}");
                    break;
                default:
                    if (CookedAsset.TryOpen(b, n, out CookedAsset ca)) sb.Append($" {ca.ObjectCount} objects");
                    break;
            }
        }
        return sb.ToString();
    }

    // ---- per-kind JSON ----

    public object RenderMaterial(CookedRenderMaterial m)
    {
        var d = new OrderedDictionary
        {
            ["name"] = Encoding.UTF8.GetString(m.Name), ["shader"] = Encoding.UTF8.GetString(m.String(m.Header.ShaderPath)),
            ["family"] = m.Family.ToString(), ["flags"] = m.Flags.ToString(),
        };
        var tex = new OrderedDictionary();
        foreach (var t in m.Textures)
        {
            var id = t.Texture.Guid.IsEmpty ? t.Reference : t.Texture;
            tex[Encoding.UTF8.GetString(m.String(t.Name))] = new OrderedDictionary
            {
                ["texture"] = id.Guid.IsEmpty ? null : Cooked.RefPath(id) ?? id.ToString(), ["source"] = t.Source.ToString(), ["scaleOffset"] = t.ScaleOffset,
            };
        }
        d["textures"] = tex;
        var cs = new OrderedDictionary();
        foreach (var c in m.Constants) cs[Encoding.UTF8.GetString(m.String(c.Name))] = new OrderedDictionary { ["value"] = c.Value, ["kind"] = c.Kind.ToString() };
        d["constants"] = cs;
        var kw = new List<object>();
        foreach (int k in m.Keywords) kw.Add(Encoding.UTF8.GetString(m.String(k)));
        d["keywords"] = kw;
        return d;
    }

    /// <summary>Animation clip: curves (bone path, target, channels, sample/key values) and events.</summary>
    public static object Clip(CookedClip clip, int maxCurves = int.MaxValue)
    {
        var vals = clip.Values;
        var curves = new List<object>();
        foreach (var c in clip.Curves)
        {
            if (curves.Count >= maxCurves) { curves.Add($"… {clip.Curves.Length - maxCurves} more"); break; }
            int per = c.Form == ClipCurveForm.Keys ? c.Channels + 1 : c.Channels;   // keys carry their time first
            int count = c.Samples * Math.Max(1, per);
            var v = new List<object>(Math.Min(count, 1 << 16));
            for (int i = 0; i < count && c.ValueIndex + i < vals.Length; i++) v.Add(vals[c.ValueIndex + i]);
            curves.Add(new OrderedDictionary
            {
                ["path"] = Encoding.UTF8.GetString(clip.String(c.PathOffset, c.PathLength)), ["target"] = c.Target.ToString(),
                ["channels"] = (int)c.Channels, ["form"] = c.Form.ToString(), ["flags"] = c.Flags.ToString(), ["samples"] = c.Samples, ["values"] = v,
            });
        }
        var events = new List<object>();
        foreach (var ev in clip.Events)
            events.Add(new OrderedDictionary
            {
                ["time"] = ev.Time, ["function"] = Encoding.UTF8.GetString(clip.String(ev.FunctionOffset, ev.FunctionLength)),
                ["string"] = Encoding.UTF8.GetString(clip.String(ev.StringOffset, ev.StringLength)), ["float"] = ev.FloatParameter, ["int"] = ev.IntParameter,
            });
        var d = new OrderedDictionary
        {
            ["name"] = Encoding.UTF8.GetString(clip.Name), ["length"] = clip.Length, ["frameRate"] = clip.FrameRate, ["frames"] = clip.Frames,
            ["loop"] = clip.LoopTime, ["wrapMode"] = clip.WrapMode, ["legacy"] = clip.Legacy, ["curves"] = curves, ["events"] = events,
        };
        if (clip.TryGetSourceFrames(out double s0, out double s1)) { d["sourceStart"] = s0; d["sourceEnd"] = s1; }
        return d;
    }

    public object Terrain(CookedTerrainData td, int maxTrees = int.MaxValue)
    {
        var h = td.Header;
        var refIds = new List<AssetId>();
        foreach (var r in td.Refs) refIds.Add(new AssetId(r.Guid, r.FileId));
        string Ref(int i) => i < 0 || i >= refIds.Count ? null : Cooked.RefPath(refIds[i]) ?? refIds[i].ToString();
        var layers = new List<object>();
        foreach (var l in td.Layers)
            layers.Add(new OrderedDictionary
            {
                ["name"] = Encoding.UTF8.GetString(td.String(l.NameOffset, l.NameLength)), ["asset"] = Ref(l.Asset),
                ["diffuse"] = Ref(l.DiffuseTexture), ["normal"] = Ref(l.NormalMapTexture), ["mask"] = Ref(l.MaskMapTexture),
                ["tileSize"] = new List<object> { l.TileSizeX, l.TileSizeY }, ["tileOffset"] = new List<object> { l.TileOffsetX, l.TileOffsetY },
                ["metallic"] = l.Metallic, ["smoothness"] = l.Smoothness, ["normalScale"] = l.NormalScale,
            });
        var protos = new List<object>();
        foreach (var p in td.TreePrototypes) protos.Add(new OrderedDictionary { ["prefab"] = Ref(p.Prefab), ["bendFactor"] = p.BendFactor });
        var details = new List<object>();
        foreach (var p in td.DetailPrototypes)
            details.Add(new OrderedDictionary
            {
                ["prototype"] = Ref(p.Prototype), ["texture"] = Ref(p.PrototypeTexture), ["useMesh"] = p.UsePrototypeMesh != 0,
                ["width"] = new List<object> { p.MinWidth, p.MaxWidth }, ["height"] = new List<object> { p.MinHeight, p.MaxHeight }, ["density"] = p.Density,
            });
        var trees = new List<object>();
        foreach (var t in td.Trees)
        {
            if (trees.Count >= maxTrees) { trees.Add($"… {td.Trees.Length - maxTrees} more"); break; }
            trees.Add(new List<object> { t.PrototypeIndex, t.X * h.SizeX, t.Y * h.SizeY, t.Z * h.SizeZ, t.WidthScale, t.HeightScale, t.Rotation });
        }
        return new OrderedDictionary
        {
            ["name"] = Encoding.UTF8.GetString(td.Name), ["size"] = new List<object> { h.SizeX, h.SizeY, h.SizeZ },
            ["heightmapResolution"] = h.HeightmapResolution, ["holesResolution"] = h.HolesResolution,
            ["alphamapResolution"] = h.AlphamapResolution, ["alphamapLayers"] = h.AlphamapLayers, ["detailResolution"] = h.DetailResolution,
            ["layers"] = layers, ["treePrototypes"] = protos, ["detailPrototypes"] = details,
            ["trees (prototype, x, y, z m, width, height, rotation)"] = trees,
        };
    }

    public object Collision(CookedCollisionMesh cm, CookedKind kind)
    {
        var h = cm.Header;
        return new OrderedDictionary
        {
            ["kind"] = kind.ToString(), ["shape"] = h.Shape.ToString(), ["midphase"] = h.Midphase.ToString(),
            ["vertices"] = h.VertexCount, ["triangles"] = h.TriangleCount, ["cookingOptions"] = h.CookingOptions,
            ["physxVersion"] = $"{h.PhysXVersion >> 24}.{(h.PhysXVersion >> 16) & 0xff}.{(h.PhysXVersion >> 8) & 0xff}",
            ["sourceMesh"] = Cooked.RefPath(h.Mesh), ["sourceMeshId"] = h.Mesh.ToString(),
            ["boundsCenter"] = h.BoundsCenter, ["boundsExtents"] = h.BoundsExtents, ["cookedBytes"] = cm.Data.Length,
        };
    }

    /// <summary>The mesh a collision shape was cooked from (its render mesh, else the server profile). The PhysX
    /// bytes are an opaque PhysX serialization; the cooked hull / BVH triangles derive from this source.</summary>
    public unsafe MeshData CollisionSource(in CollisionMeshHeader h)
    {
        if (h.Mesh.Guid.IsEmpty) return null;
        if (_store.TryFindById(RenderMeshFormat.Id(h.Mesh), out var rp, out int re) && _store.ReadBlob(rp, re) is { } rb)
            fixed (byte* p = rb) { var md = MeshDecoder.DecodeRenderMesh(p, rb.Length); if (md != null) return md; }
        if (_store.TryFindById(h.Mesh, out var mp, out int me) && _store.KindOf(mp, me) == CookedKind.Mesh && _store.ReadBlob(mp, me) is { } mb)
            fixed (byte* p = mb) return MeshDecoder.DecodeMesh(p, mb.Length);
        return null;
    }

    /// <summary>VideoClip: the encoded file (webm / mp4 …) as cooked, its name and original path.</summary>
    public static unsafe bool Video(byte* p, long length, out byte[] data, out string name, out string orig)
    {
        data = null; name = orig = "";
        if (length < sizeof(VideoClipFormatHeader)) return false;
        var h = *(VideoClipFormatHeader*)p;
        if (h.Magic != VideoClipFormatInfo.Magic) return false;
        bool In(in CookedSection c) => c.Offset >= 0 && c.Count >= 0 && c.Offset + c.Count <= length;
        if (!In(h.Data) || !In(h.Name) || !In(h.OriginalPath)) return false;
        data = new ReadOnlySpan<byte>(p + h.Data.Offset, (int)h.Data.Count).ToArray();
        name = Encoding.UTF8.GetString(new ReadOnlySpan<byte>(p + h.Name.Offset, (int)h.Name.Count));
        orig = Encoding.UTF8.GetString(new ReadOnlySpan<byte>(p + h.OriginalPath.Offset, (int)h.OriginalPath.Count));
        return true;
    }

    public static string VideoExtension(byte[] d, string orig)
    {
        if (d.Length >= 4 && d[0] == 0x1A && d[1] == 0x45 && d[2] == 0xDF && d[3] == 0xA3) return ".webm";   // EBML (webm / mkv)
        if (d.Length >= 8 && d[4] == (byte)'f' && d[5] == (byte)'t' && d[6] == (byte)'y' && d[7] == (byte)'p') return ".mp4";
        if (d.Length >= 4 && d[0] == (byte)'O' && d[1] == (byte)'g' && d[2] == (byte)'g' && d[3] == (byte)'S') return ".ogv";
        string e = Path.GetExtension(orig);
        return string.IsNullOrEmpty(e) ? ".video.bin" : e;
    }

    public static string Size(long b) => b < 1024 ? $"{b} B" : b < 1 << 20 ? $"{b / 1024.0:0.#} KB" : $"{b / 1048576.0:0.#} MB";

    static string Safe(string s)
    {
        var bad = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(s.Length);
        foreach (char c in s) sb.Append(Array.IndexOf(bad, c) >= 0 ? '_' : c);
        return sb.Length == 0 ? "_" : sb.ToString();
    }
}
