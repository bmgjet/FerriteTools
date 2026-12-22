using System.Numerics;
using System.Text;
using Ferrite.Content;
using Ferrite.Content.Format;

namespace Ferrite.Export;

/// <summary>Decoded mesh in Unity space (left-handed, Y up, as cooked). Submeshes index <see cref="Positions"/>.</summary>
public sealed class MeshData
{
    public string Name = "";
    public Vector3[] Positions;
    public Vector3[] Normals;      // null when the mesh has none
    public Vector4[] Tangents;     // null when none (render meshes carry none: the engine derives them)
    public Vector2[] Uv0;          // null when none
    public Vector2[] Uv1;          // second UV set (blend-layer masks), null when none
    public Vector4[] Colors;       // vertex colours (blend weights / masks), null when none
    /// <summary>Four bone indices and weights per vertex (weights add up to 1), null for a mesh without bones.</summary>
    public int[] BoneIndices;
    public float[] BoneWeights;
    /// <summary>Mesh space to bone space per bone (inverse bind pose; row-vector convention), null without bones.</summary>
    public Matrix4x4[] BindPoses;
    public List<int[]> Submeshes = new();
    public int LodLevel;           // generated LOD level for a shared-vertex render mesh, else 0

    public int TriangleCount => Submeshes.Sum(s => s.Length / 3);
}

/// <summary>Ferrite mesh decoders: FRMS render meshes (client geometry, incl. generated LODs) and FMSH meshes (server profile).</summary>
public static class MeshDecoder
{
    /// <summary>A render mesh with its own vertices. Returns null for a generated LOD (use <see cref="DecodeAnyRenderMesh"/>).</summary>
    public static unsafe MeshData DecodeRenderMesh(byte* data, long length)
    {
        if (!CookedRenderMesh.TryOpen(data, length, out CookedRenderMesh m) || m.SharesVertices) return null;
        int n = m.VertexCount;
        if (n <= 0 || m.TriangleCount <= 0 || !m.TryGetStream(MeshAttribute.Position, out var ps)) return null;
        var md = new MeshData { Name = Encoding.UTF8.GetString(m.Name) };
        var f = new float[n * 4];
        if (!ReadRenderStream(m, in ps, f, 3)) return null;
        md.Positions = new Vector3[n];
        for (int i = 0; i < n; i++) md.Positions[i] = new Vector3(f[i * 3], f[i * 3 + 1], f[i * 3 + 2]);
        if (m.TryGetStream(MeshAttribute.Normal, out var ns) && ReadRenderStream(m, in ns, f, 3))
        {
            md.Normals = new Vector3[n];
            for (int i = 0; i < n; i++) { var v = new Vector3(f[i * 3], f[i * 3 + 1], f[i * 3 + 2]); md.Normals[i] = v.LengthSquared() > 1e-12f ? Vector3.Normalize(v) : Vector3.UnitY; }
        }
        md.Uv0 = ReadUv(m, MeshAttribute.TexCoord0, f);
        md.Uv1 = ReadUv(m, MeshAttribute.TexCoord1, f);
        if (m.TryGetStream(MeshAttribute.Color, out var cs) && ReadRenderStream(m, in cs, f, 4))
        {
            md.Colors = new Vector4[n];
            for (int i = 0; i < n; i++) md.Colors[i] = new Vector4(f[i * 4], f[i * 4 + 1], f[i * 4 + 2], f[i * 4 + 3]);
        }
        ReadBones(m, md);
        MeshletSubmeshes(in m, n, md.Submeshes);
        return md.Submeshes.Count > 0 ? md : null;
    }

    static void ReadBones(CookedRenderMesh m, MeshData md)
    {
        var bones = m.Bones;
        int n = m.VertexCount;
        if (bones.Length == 0 || !m.TryGetStream(MeshAttribute.BlendIndices, out var bis)) return;
        int di = Math.Min(4, (int)bis.Dimension), dw = 0;
        var bi = new float[n * 4];
        var bw = new float[n * 4];
        if (di < 1 || !ReadRenderStream(m, in bis, bi, di)) return;
        if (m.TryGetStream(MeshAttribute.BlendWeight, out var bws))
        {
            dw = Math.Min(4, (int)bws.Dimension);
            if (dw > 0 && !ReadRenderStream(m, in bws, bw, dw)) dw = 0;
        }
        md.BoneIndices = new int[n * 4];
        md.BoneWeights = new float[n * 4];
        for (int v = 0; v < n; v++)
        {
            float sum = 0f;
            for (int k = 0; k < di; k++)
            {
                int bone = (int)bi[v * di + k];
                float w = k < dw ? bw[v * dw + k] : 0f;
                if (bone < 0 || bone >= bones.Length || !(w > 0f)) continue;
                md.BoneIndices[v * 4 + k] = bone; md.BoneWeights[v * 4 + k] = w; sum += w;
            }
            if (sum > 0f) for (int k = 0; k < 4; k++) md.BoneWeights[v * 4 + k] /= sum;
            else { md.BoneIndices[v * 4] = Math.Clamp((int)bi[v * di], 0, bones.Length - 1); md.BoneWeights[v * 4] = 1f; }   // no weights: rigid to its first bone
        }
        md.BindPoses = new Matrix4x4[bones.Length];
        for (int b = 0; b < bones.Length; b++)
        {
            var r0 = bones[b].BindRow0; var r1 = bones[b].BindRow1; var r2 = bones[b].BindRow2;
            md.BindPoses[b] = new Matrix4x4(r0.X, r1.X, r2.X, 0f, r0.Y, r1.Y, r2.Y, 0f, r0.Z, r1.Z, r2.Z, 0f, r0.W, r1.W, r2.W, 1f);
        }
    }

    /// <summary>Any render mesh: a generated LOD (SharedVertices) is rebuilt over its base mesh's vertex buffer
    /// (Header.Mesh -> RenderMeshFormat.Id), read through <paramref name="store"/>.</summary>
    public static unsafe MeshData DecodeAnyRenderMesh(FerriteStore store, byte* data, long length)
    {
        if (!CookedRenderMesh.TryOpen(data, length, out CookedRenderMesh m)) return null;
        if (!m.SharesVertices) return DecodeRenderMesh(data, length);
        if (store == null || !store.TryFindById(RenderMeshFormat.Id(m.Header.Mesh), out var bp, out int be)) return null;
        var bb = store.ReadBlob(bp, be);
        if (bb == null) return null;
        MeshData md;
        fixed (byte* b = bb) md = DecodeRenderMesh(b, bb.Length);
        if (md == null) return null;
        md.Submeshes = new List<int[]>();
        MeshletSubmeshes(in m, md.Positions.Length, md.Submeshes);
        md.LodLevel = m.Header.LodLevel;
        if (m.Name.Length > 0) md.Name = Encoding.UTF8.GetString(m.Name);
        return md.Submeshes.Count > 0 ? md : null;
    }

    /// <summary>FMSH mesh (server / physics profile: often positions only).</summary>
    public static unsafe MeshData DecodeMesh(byte* data, long length)
    {
        if (!CookedMesh.TryOpen(data, length, out CookedMesh m)) return null;
        int n = m.VertexCount;
        if (n <= 0 || m.IndexCount <= 0) return null;
        var md = new MeshData { Name = Encoding.UTF8.GetString(m.Name) };
        var f = new float[n * 4];
        if (!ReadMeshStream(m, MeshAttribute.Position, f, 3)) return null;
        md.Positions = new Vector3[n];
        for (int i = 0; i < n; i++) md.Positions[i] = new Vector3(f[i * 3], f[i * 3 + 1], f[i * 3 + 2]);
        if (ReadMeshStream(m, MeshAttribute.Normal, f, 3))
        {
            md.Normals = new Vector3[n];
            for (int i = 0; i < n; i++) { var v = new Vector3(f[i * 3], f[i * 3 + 1], f[i * 3 + 2]); md.Normals[i] = v.LengthSquared() > 1e-12f ? Vector3.Normalize(v) : Vector3.UnitY; }
        }
        if (ReadMeshStream(m, MeshAttribute.Tangent, f, 4))
        {
            md.Tangents = new Vector4[n];
            for (int i = 0; i < n; i++) md.Tangents[i] = new Vector4(f[i * 4], f[i * 4 + 1], f[i * 4 + 2], f[i * 4 + 3]);
        }
        if (ReadMeshStream(m, MeshAttribute.TexCoord0, f, 2)) { md.Uv0 = new Vector2[n]; for (int i = 0; i < n; i++) md.Uv0[i] = new Vector2(f[i * 2], f[i * 2 + 1]); }
        if (ReadMeshStream(m, MeshAttribute.TexCoord1, f, 2)) { md.Uv1 = new Vector2[n]; for (int i = 0; i < n; i++) md.Uv1[i] = new Vector2(f[i * 2], f[i * 2 + 1]); }
        if (ReadMeshStream(m, MeshAttribute.Color, f, 4)) { md.Colors = new Vector4[n]; for (int i = 0; i < n; i++) md.Colors[i] = new Vector4(f[i * 4], f[i * 4 + 1], f[i * 4 + 2], f[i * 4 + 3]); }
        var i16 = m.Indices16; var i32 = m.Indices32; bool wide = m.Index32;
        int len = wide ? i32.Length : i16.Length;
        foreach (var sm in m.SubMeshes)
        {
            if (sm.Topology != MeshTopology.Triangles) continue;
            int count = sm.IndexCount - sm.IndexCount % 3;
            if (count < 3 || sm.IndexStart < 0 || sm.IndexStart + count > len) continue;
            var idx = new int[count];
            bool bad = false;
            for (int i = 0; i < count && !bad; i++)
            {
                int v = wide ? (int)i32[sm.IndexStart + i] : i16[sm.IndexStart + i];
                if ((uint)v >= (uint)n) bad = true; else idx[i] = v;
            }
            if (!bad) md.Submeshes.Add(idx);
        }
        return md.Submeshes.Count > 0 ? md : null;
    }

    static Vector2[] ReadUv(CookedRenderMesh m, MeshAttribute a, float[] f)
    {
        if (!m.TryGetStream(a, out var s) || !ReadRenderStream(m, in s, f, 2)) return null;
        int n = m.VertexCount;
        var uv = new Vector2[n];
        for (int i = 0; i < n; i++) uv[i] = new Vector2(f[i * 2], f[i * 2 + 1]);
        return uv;
    }

    /// <summary>Per submesh, its meshlets' local triangles through the meshlet vertex remap (vertex ids &lt; n).</summary>
    public static void MeshletSubmeshes(in CookedRenderMesh m, int n, List<int[]> subs)
    {
        var meshlets = m.Meshlets;
        var tris = m.MeshletTriangles;
        foreach (var sm in m.SubMeshes)
        {
            int count = 0;
            for (int k = sm.FirstMeshlet; k < sm.FirstMeshlet + sm.MeshletCount; k++) count += meshlets[k].TriangleCount * 3;
            if (count < 3) continue;
            var idx = new int[count];
            int o = 0;
            bool bad = false;
            for (int k = sm.FirstMeshlet; k < sm.FirstMeshlet + sm.MeshletCount && !bad; k++)
            {
                ref readonly var ml = ref meshlets[k];
                int tc = ml.TriangleCount * 3;
                for (int t = 0; t < tc; t++)
                {
                    uint v = m.MeshletVertex(in ml, tris[(int)(ml.TriangleOffset + t)]);
                    if (v >= (uint)n) { bad = true; break; }
                    idx[o++] = (int)v;
                }
            }
            if (!bad) subs.Add(idx);
        }
    }

    /// <summary>One render stream -> dim floats per vertex: Grid (u16 * scale + offset), Octahedral (2 x s16 unit vector), Plain.</summary>
    public static bool ReadRenderStream(CookedRenderMesh m, in RenderStream s, float[] dst, int dim)
    {
        int n = m.VertexCount;
        var bytes = m.StreamBytes(in s);
        if (bytes.Length < (long)s.Stride * n || dst.Length < n * dim) return false;
        switch (s.Encoding)
        {
            case RenderStreamEncoding.Grid:
                if (s.Format != MeshComponentFormat.UInt16 || s.Dimension < dim) return false;
                for (int i = 0; i < n; i++)
                {
                    int b = i * s.Stride;
                    dst[i * dim] = s.DecodeOffset.X + (bytes[b] | (bytes[b + 1] << 8)) * s.DecodeScale.X;
                    if (dim > 1) dst[i * dim + 1] = s.DecodeOffset.Y + (bytes[b + 2] | (bytes[b + 3] << 8)) * s.DecodeScale.Y;
                    if (dim > 2) dst[i * dim + 2] = s.DecodeOffset.Z + (bytes[b + 4] | (bytes[b + 5] << 8)) * s.DecodeScale.Z;
                }
                return true;
            case RenderStreamEncoding.Octahedral:
                if (dim != 3 || s.Format != MeshComponentFormat.SInt16) return false;
                for (int i = 0; i < n; i++)
                {
                    int b = i * s.Stride;
                    var v = RenderMeshFormat.DecodeOctahedral((short)(bytes[b] | (bytes[b + 1] << 8)), (short)(bytes[b + 2] | (bytes[b + 3] << 8)));
                    dst[i * 3] = v.X; dst[i * 3 + 1] = v.Y; dst[i * 3 + 2] = v.Z;
                }
                return true;
            case RenderStreamEncoding.Plain:
            {
                int es = ComponentBytes(s.Format);
                if (es <= 0 || s.Dimension < dim) return false;
                for (int i = 0; i < n; i++)
                    for (int c = 0; c < dim; c++) dst[i * dim + c] = ComponentValue(bytes, i * s.Stride + c * es, s.Format);
                return true;
            }
            default: return false;
        }
    }

    static bool ReadMeshStream(CookedMesh m, MeshAttribute attr, float[] dst, int dim)
    {
        if (!m.TryGetStream(attr, out var s)) return false;
        int es = ComponentBytes(s.Format);
        if (es <= 0 || s.Dimension < dim || s.Stride < es * s.Dimension) return false;
        var bytes = m.StreamBytes(in s);
        int n = m.VertexCount;
        if (bytes.Length < s.Stride * (long)n || dst.Length < n * dim) return false;
        for (int i = 0; i < n; i++)
            for (int c = 0; c < dim; c++) dst[i * dim + c] = ComponentValue(bytes, i * s.Stride + c * es, s.Format);
        return true;
    }

    public static int ComponentBytes(MeshComponentFormat f) => f switch
    {
        MeshComponentFormat.Float32 or MeshComponentFormat.UInt32 or MeshComponentFormat.SInt32 => 4,
        MeshComponentFormat.Float16 or MeshComponentFormat.UNorm16 or MeshComponentFormat.SNorm16 or MeshComponentFormat.UInt16 or MeshComponentFormat.SInt16 => 2,
        MeshComponentFormat.UNorm8 or MeshComponentFormat.SNorm8 or MeshComponentFormat.UInt8 or MeshComponentFormat.SInt8 => 1,
        _ => 0,
    };

    public static float ComponentValue(ReadOnlySpan<byte> b, int o, MeshComponentFormat f) => f switch
    {
        MeshComponentFormat.Float32 => BitConverter.ToSingle(b.Slice(o, 4)),
        MeshComponentFormat.Float16 => (float)BitConverter.UInt16BitsToHalf((ushort)(b[o] | (b[o + 1] << 8))),
        MeshComponentFormat.UNorm8 => b[o] / 255f,
        MeshComponentFormat.SNorm8 => Math.Max(-1f, (sbyte)b[o] / 127f),
        MeshComponentFormat.UNorm16 => (ushort)(b[o] | (b[o + 1] << 8)) / 65535f,
        MeshComponentFormat.SNorm16 => Math.Max(-1f, (short)(b[o] | (b[o + 1] << 8)) / 32767f),
        MeshComponentFormat.UInt8 => b[o],
        MeshComponentFormat.SInt8 => (sbyte)b[o],
        MeshComponentFormat.UInt16 => b[o] | (b[o + 1] << 8),
        MeshComponentFormat.SInt16 => (short)(b[o] | (b[o + 1] << 8)),
        MeshComponentFormat.UInt32 => BitConverter.ToUInt32(b.Slice(o, 4)),
        MeshComponentFormat.SInt32 => BitConverter.ToInt32(b.Slice(o, 4)),
        _ => 0f,
    };
}
