#nullable disable
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Ferrite.Content;
using Ferrite.Content.Format;
using Ferrite.Edit;
using Ferrite.Export;
using GpuPixelFormat = Ferrite.Content.Format.GpuPixelFormat;
using GpuSwizzle = Ferrite.Content.Format.GpuSwizzle;
using GpuTextureFlags = Ferrite.Content.Format.GpuTextureFlags;
using GpuTextureHeader = Ferrite.Content.Format.GpuTextureHeader;
using TextureDecoder = Ferrite.Export.TextureDecoder;

namespace Ferrite.Tests;

/// <summary>Texture import (block encoder, mipmaps), and the JSON, prefab and glTF exports on real content.</summary>
public class ExportTests
{
    static bool ClientAvailable => File.Exists(Path.Combine(TestPaths.ContentRoot, "client.fpack"));

    // ---------- texture import ----------

    static byte[] Template(GpuPixelFormat format, GpuTextureFlags flags, bool mips, Action<GpuTextureHeader[]> edit = null)
    {
        var h = new[] { new GpuTextureHeader { Width = 8, Height = 8, SourceWidth = 8, SourceHeight = 8, Format = format, Flags = flags } };
        edit?.Invoke(h);
        int n = mips ? GpuTextureFormat.FullChain(8, 8) : 1;
        var levels = Enumerable.Range(0, n).Select(l => new byte[GpuTextureFormat.LevelBytes(format, GpuTextureFormat.MipSize(8, l), GpuTextureFormat.MipSize(8, l))]).ToArray();
        return GpuTextureFormat.Write(h[0], "tex"u8, levels);
    }

    static Rgba8Image Picture(int w, int h, Func<int, int, (int r, int g, int b, int a)> f)
    {
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { var c = f(x, y); int i = (y * w + x) * 4; px[i] = (byte)c.r; px[i + 1] = (byte)c.g; px[i + 2] = (byte)c.b; px[i + 3] = (byte)c.a; }
        return new Rgba8Image { Width = w, Height = h, Pixels = px };
    }

    static GpuTextureHeader Header(byte[] blob) => MemoryMarshal.Read<GpuTextureHeader>(blob);

    static unsafe Rgba8Image Decode(byte[] blob) { fixed (byte* p = blob) return TextureDecoder.DecodeGpuTexture(p, blob.Length, normalPicture: false); }

    static double Psnr(byte[] a, byte[] b, int channels)
    {
        double e = 0; long n = 0;
        for (int i = 0; i < a.Length; i++) if (i % 4 < channels) { double d = a[i] - b[i]; e += d * d; n++; }
        return e == 0 ? 99 : 10 * Math.Log10(255.0 * 255.0 / (e / n));
    }

    static (int, int, int, int) Smooth(int x, int y) => (40 + x * 2, 200 - y * 2, 60 + x + y, 255);

    [Fact]
    public void Import_OpaqueColourStaysBc1_WithEveryMip()
    {
        var img = Picture(64, 32, Smooth);
        byte[] blob = BlobBuilders.RebuildGpuTexture(Template(GpuPixelFormat.Bc1Rgb, GpuTextureFlags.Srgb, true), img);
        var h = Header(blob);
        Assert.Equal(GpuPixelFormat.Bc1Rgb, h.Format);
        Assert.Equal(7, h.MipCount);
        Assert.True(blob.Length < 64 * 32 * 4 / 4, $"{blob.Length} bytes");
        Assert.True(Psnr(img.Pixels, Decode(blob).Pixels, 4) > 38);
    }

    [Fact]
    public void Import_AlphaTurnsBc1IntoBc7()
    {
        var img = Picture(32, 32, (x, y) => (40 + x * 4, 200 - y * 3, 90, 60 + x * 5));
        byte[] blob = BlobBuilders.RebuildGpuTexture(Template(GpuPixelFormat.Bc1Rgb, GpuTextureFlags.Srgb, false), img);
        var h = Header(blob);
        Assert.Equal(GpuPixelFormat.Bc7, h.Format);
        Assert.Equal(1, h.MipCount);
        Assert.True((h.Flags & GpuTextureFlags.HasAlpha) != 0);
        Assert.True(Psnr(img.Pixels, Decode(blob).Pixels, 4) > 38);
    }

    [Fact]
    public void Import_Bc7KeepsOpaquePixelsOpaque()
    {
        var img = Picture(32, 32, (x, y) => (x * 8, y * 8, (x * 31 + y * 17) & 255, 255));
        var dec = Decode(BlobBuilders.RebuildGpuTexture(Template(GpuPixelFormat.Bc7, GpuTextureFlags.Srgb, true), img));
        for (int i = 3; i < dec.Pixels.Length; i += 4) Assert.Equal(255, dec.Pixels[i]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Import_Bc7HandlesHardEdges(bool alpha)
    {
        // a flag: three colours meet inside blocks; or an icon whose alpha has nothing to do with its colours
        var img = Picture(64, 64, (x, y) => (x + y / 3) % 22 < 9 ? (200, 16, 46, alpha ? 255 - y * 3 : 255) : y % 26 < 13 ? (250, 250, 250, alpha && x > 40 ? 0 : 255) : (0, 122, 61, 255));
        var dec = Decode(BlobBuilders.RebuildGpuTexture(Template(GpuPixelFormat.Bc7, GpuTextureFlags.Srgb, false), img));
        double q = Psnr(img.Pixels, dec.Pixels, 4);
        Assert.True(q > (alpha ? 25 : 30), $"{q:0.0} dB");
    }

    [Fact]
    public void Import_OneChannelMapKeepsItsSwizzle_UnlessTheImageIsColoured()
    {
        byte[] template = Template(GpuPixelFormat.Bc4, GpuTextureFlags.SingleChannel, true, h => { h[0].SwizzleR = h[0].SwizzleG = h[0].SwizzleB = GpuSwizzle.R; h[0].SwizzleA = GpuSwizzle.One; });
        var grey = Picture(16, 16, (x, y) => (x * 10 + y, x * 10 + y, x * 10 + y, 255));
        byte[] blob = BlobBuilders.RebuildGpuTexture(template, grey);
        Assert.Equal(GpuPixelFormat.Bc4, Header(blob).Format);
        Assert.Equal(GpuSwizzle.R, Header(blob).SwizzleB);
        Assert.True(Psnr(grey.Pixels, Decode(blob).Pixels, 4) > 40);

        byte[] coloured = BlobBuilders.RebuildGpuTexture(template, Picture(16, 16, Smooth));
        Assert.Equal(GpuPixelFormat.Bc7, Header(coloured).Format);
        Assert.Equal(GpuSwizzle.Identity, Header(coloured).SwizzleB);
        Assert.True((Header(coloured).Flags & GpuTextureFlags.SingleChannel) == 0);
    }

    [Fact]
    public void Import_NormalMapStaysBc5()
    {
        var img = Picture(32, 32, (x, y) => { var n = Vector3.Normalize(new Vector3(MathF.Sin(x * .3f) * .5f, MathF.Cos(y * .3f) * .5f, 1f)); return ((int)((n.X + 1) * 127.5f), (int)((n.Y + 1) * 127.5f), (int)((n.Z + 1) * 127.5f), 255); });
        byte[] blob = BlobBuilders.RebuildGpuTexture(Template(GpuPixelFormat.Bc5, GpuTextureFlags.NormalMap, true), img);
        Assert.Equal(GpuPixelFormat.Bc5, Header(blob).Format);
        Assert.Equal(6, Header(blob).MipCount);
        Assert.True(Psnr(img.Pixels, Decode(blob).Pixels, 2) > 38);
    }

    [Fact]
    public void Import_UncompressedKeepsExactPixels_WithMips()
    {
        var img = Picture(16, 8, Smooth);
        byte[] blob = BlobBuilders.RebuildGpuTexture(Template(GpuPixelFormat.Bc7, GpuTextureFlags.Srgb, true), img, uncompressed: true);
        Assert.Equal(GpuPixelFormat.Rgba8, Header(blob).Format);
        Assert.Equal(5, Header(blob).MipCount);
        Assert.Equal(img.Pixels, Decode(blob).Pixels);
    }

    [Fact]
    public void Mips_AverageLight_AndIgnoreTheColourOfTransparentPixels()
    {
        // black and white average to the grey that gives off half the light (188), not to 128
        var bw = Picture(2, 2, (x, y) => ((x + y) % 2 * 255, (x + y) % 2 * 255, (x + y) % 2 * 255, 255));
        Assert.InRange(MipChain.Build(bw.Pixels, 2, 2, GpuTextureFlags.Srgb)[1][0], 187, 189);
        Assert.InRange(MipChain.Build(bw.Pixels, 2, 2, GpuTextureFlags.None)[1][0], 127, 128);
        // a red pixel beside invisible green ones stays red
        var cut = Picture(2, 2, (x, y) => x == 0 && y == 0 ? (255, 0, 0, 255) : (0, 255, 0, 0));
        var small = MipChain.Build(cut.Pixels, 2, 2, GpuTextureFlags.AlphaIsTransparency)[1];
        Assert.True(small[0] > 240 && small[1] < 15, $"{small[0]},{small[1]}");
        // cutout textures keep their solid area
        var leaf = Picture(64, 64, (x, y) => (0, 90, 0, (x + y) % 3 == 0 ? 255 : 0));
        var kept = MipChain.Build(leaf.Pixels, 64, 64, GpuTextureFlags.PreservedCoverage)[2];
        int solid = 0; for (int i = 3; i < kept.Length; i += 4) if (kept[i] >= 128) solid++;
        Assert.InRange(solid / 256.0, 0.2, 0.7);
    }

    // ---------- real content ----------

    static (ContentPack pack, int entry) Find(FerriteStore store, string end, CookedKind kind)
    {
        foreach (var p in store.Packs)
            for (int i = 0; i < p.EntryCount; i++)
                if (p.Entries[i].Kind == kind && !p.Entries[i].IsTombstone && (store.PathOf(p, i) ?? "").EndsWith(end, StringComparison.OrdinalIgnoreCase)) return (p, i);
        throw new InvalidDataException("not in this client: " + end);
    }

    static unsafe JsonDocument Tree(FerriteStore store, string end)
    {
        var (p, e) = Find(store, end, CookedKind.Prefab);
        byte[] blob = store.ReadBlob(p, e);
        using var cj = new CookedJson(store);
        fixed (byte* b = blob) { Assert.True(CookedAsset.TryOpen(b, blob.Length, out var ca)); return JsonDocument.Parse(Json.Write(cj.AssetTree(ca))); }
    }

    static IEnumerable<JsonProperty> Properties(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().SelectMany(p => Properties(p.Value).Prepend(p)),
        JsonValueKind.Array => e.EnumerateArray().SelectMany(Properties),
        _ => Enumerable.Empty<JsonProperty>(),
    };

    static IEnumerable<string> Strings(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => new[] { e.GetString() },
        JsonValueKind.Object => e.EnumerateObject().SelectMany(p => Strings(p.Value)),
        JsonValueKind.Array => e.EnumerateArray().SelectMany(Strings),
        _ => Enumerable.Empty<string>(),
    };

    [Fact]
    public void RealJson_WholeNumbersAreExact_AndReferencesLeadSomewhere()
    {
        if (!ClientAvailable) return;
        using var store = FerriteStore.Open(TestPaths.ContentRoot);
        using (var item = Tree(store, "metal_plate_torso.item.prefab"))
            Assert.Contains(Properties(item.RootElement), p => p.Name == "itemid" && p.Value.ToString() == "1110385766");
        using var engine = Tree(store, "small_engine.prefab");
        var ids = Properties(engine.RootElement).Where(p => p.Name == "id" && p.Value.ValueKind == JsonValueKind.String).Select(p => p.Value.GetString()).ToList();
        Assert.True(ids.Count > 10);
        Assert.Equal(ids.Count, ids.Distinct().Count());
        var known = ids.ToHashSet();
        var refs = Strings(engine.RootElement).Where(s => s.StartsWith('#') && long.TryParse(s.AsSpan(1), out _)).ToList();
        Assert.True(refs.Count > ids.Count, "no references besides the ids");
        Assert.All(refs, r => Assert.Contains(r, known));
    }

    [Fact]
    public void RealScriptIndex_SavedCopyIsUsedWhenTheContentHasNone()
    {
        if (!ClientAvailable) return;
        string file = Path.Combine(Path.GetTempPath(), "ferrite-si-" + Guid.NewGuid().ToString("N") + ".bin");
        string before = Environment.GetEnvironmentVariable(ScriptIndexTable.EnvironmentVariable);
        try
        {
            using var store = FerriteStore.Open(TestPaths.ContentRoot);
            ScriptIndexTable.Save(store, file);
            Environment.SetEnvironmentVariable(ScriptIndexTable.EnvironmentVariable, file);
            Assert.Equal(store.ReadTable(AssetId.ScriptIndex), ScriptIndexTable.Read(null, out string from));
            Assert.Equal(file, from);
            Assert.NotNull(ScriptIndexTable.Read(store, out from));
            Assert.Null(from);
        }
        finally { Environment.SetEnvironmentVariable(ScriptIndexTable.EnvironmentVariable, before); File.Delete(file); }
    }

    [Fact]
    public void RealPrefab_LargestMonumentIsWhole_AndACutIsReported()
    {
        if (!ClientAvailable) return;
        using var store = FerriteStore.Open(TestPaths.ContentRoot);
        var (p, e) = Find(store, "/launch_site_1.prefab", CookedKind.Prefab);
        byte[] blob = store.ReadBlob(p, e);
        var all = PrefabMeshes.Build(store, blob, out bool cut);
        Assert.False(cut);
        Assert.True(all.Count > 9000, $"{all.Count} parts");
        var few = PrefabMeshes.Build(store, blob, out cut, 100);
        Assert.True(cut);
        Assert.True(few.Count is > 0 and <= 100);
    }

    [Theory]
    [InlineData("/Mannequin.prefab")]
    [InlineData("/bear.prefab")]
    public void RealGltf_SkeletonGivesThePosedMeshes(string prefab)
    {
        if (!ClientAvailable) return;
        using var store = FerriteStore.Open(TestPaths.ContentRoot);
        var (p, e) = Find(store, prefab, CookedKind.Prefab);
        byte[] blob = store.ReadBlob(p, e);
        var parts = PrefabMeshes.Build(store, blob);
        Assert.Contains(parts, x => x.Posed);
        var g = new Glb(new GltfExporter(store) { MaxTextureSize = 64 }.Export(blob).Glb);
        var drawn = g.Draw();
        Assert.Equal(parts.Count, drawn.Count);
        var want = parts.Select(x => Box(x.Mesh.Positions.Select(v => Vector3.Transform(v, x.World)).Select(v => new Vector3(-v.X, v.Y, v.Z)))).ToList();
        foreach (var d in drawn)
        {
            var have = Box(d);
            Assert.Contains(want, w => Vector3.Distance(w.min, have.min) < 0.002f && Vector3.Distance(w.max, have.max) < 0.002f);
        }
    }

    [Fact]
    public void RealGltf_ModelBringsItsOwnClips()
    {
        if (!ClientAvailable) return;
        using var store = FerriteStore.Open(TestPaths.ContentRoot);
        var (p, e) = Find(store, "RustPlayer@downed.fbx", CookedKind.Model);
        var r = new GltfExporter(store).Export(p, e);
        var clip = Assert.Single(r.Clips, c => c.Name == "downed_N");
        Assert.True(clip.Bones > 50, $"{clip.Bones} bones");
        Assert.False(clip.OtherSkeleton);
        Assert.Equal(0, clip.MissingBones);
        Assert.True(new Glb(r.Glb).Json.RootElement.GetProperty("animations").GetArrayLength() == r.Clips.Count);
    }

    static (Vector3 min, Vector3 max) Box(IEnumerable<Vector3> v)
    {
        Vector3 a = new(float.MaxValue), b = new(float.MinValue);
        foreach (var p in v) { a = Vector3.Min(a, p); b = Vector3.Max(b, p); }
        return (a, b);
    }

    /// <summary>A small independent .glb reader: every mesh node's vertices where glTF's rules put them.</summary>
    sealed class Glb
    {
        public readonly JsonDocument Json;
        readonly byte[] _bin;
        readonly JsonElement _r;

        public Glb(byte[] d)
        {
            Assert.Equal(0x46546C67u, BitConverter.ToUInt32(d, 0));
            Assert.Equal((uint)d.Length, BitConverter.ToUInt32(d, 8));
            int n = (int)BitConverter.ToUInt32(d, 12);
            Json = JsonDocument.Parse(Encoding.UTF8.GetString(d, 20, n));
            _r = Json.RootElement;
            int len = (int)BitConverter.ToUInt32(d, 20 + n);
            _bin = d.AsSpan(28 + n, len).ToArray();
            Assert.Equal(d.Length, 28 + n + len);
        }

        float[] Read(int accessor)
        {
            var a = _r.GetProperty("accessors")[accessor];
            var v = _r.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
            int width = a.GetProperty("type").GetString() switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, _ => 16 };
            int count = a.GetProperty("count").GetInt32() * width, at = v.GetProperty("byteOffset").GetInt32(), ct = a.GetProperty("componentType").GetInt32();
            Assert.Equal(0, at % 4);
            Assert.Equal(count * (ct == 5123 ? 2 : 4), v.GetProperty("byteLength").GetInt32());
            var o = new float[count];
            for (int i = 0; i < count; i++) o[i] = ct switch { 5126 => BitConverter.ToSingle(_bin, at + i * 4), 5123 => BitConverter.ToUInt16(_bin, at + i * 2), _ => BitConverter.ToUInt32(_bin, at + i * 4) };
            return o;
        }

        static float[] Arr(JsonElement n, string k) => n.TryGetProperty(k, out var a) ? a.EnumerateArray().Select(x => x.GetSingle()).ToArray() : null;

        public List<List<Vector3>> Draw()
        {
            var nodes = _r.GetProperty("nodes");
            var world = new Matrix4x4[nodes.GetArrayLength()];
            void Go(int i, Matrix4x4 up)
            {
                var n = nodes[i]; var m = Matrix4x4.Identity;
                if (Arr(n, "scale") is { } s) m *= Matrix4x4.CreateScale(s[0], s[1], s[2]);
                if (Arr(n, "rotation") is { } q) m *= Matrix4x4.CreateFromQuaternion(new Quaternion(q[0], q[1], q[2], q[3]));
                if (Arr(n, "translation") is { } t) m *= Matrix4x4.CreateTranslation(t[0], t[1], t[2]);
                world[i] = m * up;
                if (n.TryGetProperty("children", out var kids)) foreach (var k in kids.EnumerateArray()) Go(k.GetInt32(), world[i]);
            }
            foreach (var r in _r.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray()) Go(r.GetInt32(), Matrix4x4.Identity);

            var drawn = new List<List<Vector3>>();
            for (int i = 0; i < world.Length; i++)
            {
                if (!nodes[i].TryGetProperty("mesh", out var mi)) continue;
                var at = _r.GetProperty("meshes")[mi.GetInt32()].GetProperty("primitives")[0].GetProperty("attributes");
                float[] pos = Read(at.GetProperty("POSITION").GetInt32());
                var o = new List<Vector3>();
                if (nodes[i].TryGetProperty("skin", out var si))
                {
                    var skin = _r.GetProperty("skins")[si.GetInt32()];
                    float[] ib = Read(skin.GetProperty("inverseBindMatrices").GetInt32()), jo = Read(at.GetProperty("JOINTS_0").GetInt32()), we = Read(at.GetProperty("WEIGHTS_0").GetInt32());
                    var mats = skin.GetProperty("joints").EnumerateArray().Select((j, b) => MemoryMarshal.Read<Matrix4x4>(MemoryMarshal.AsBytes(ib.AsSpan(b * 16, 16))) * world[j.GetInt32()]).ToArray();
                    for (int v = 0; v < pos.Length / 3; v++)
                    {
                        var p = new Vector3(pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2]); var sum = Vector3.Zero;
                        for (int k = 0; k < 4; k++) sum += Vector3.Transform(p, mats[(int)jo[v * 4 + k]]) * we[v * 4 + k];
                        o.Add(sum);
                    }
                }
                else for (int v = 0; v < pos.Length / 3; v++) o.Add(Vector3.Transform(new Vector3(pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2]), world[i]));
                drawn.Add(o);
            }
            return drawn;
        }
    }
}
