using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct RenderMeshHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public RenderMeshFlags Flags;

	public uint HeaderSize;

	public long TotalSize;

	public AssetId Mesh;

	public int VertexCount;

	public int TriangleCount;

	public int MeshletCount;

	public int SourceVertexCount;

	public int DroppedTriangles;

	public sbyte LodLevel;

	public byte UvSets;

	public ushort Reserved0;

	public float PositionError;

	public int Reserved1;

	public Vector3 BoundsCenter;

	public Vector3 BoundsExtents;

	public Vector4 UvDensity;

	public CookedSection Streams;

	public CookedSection SubMeshes;

	public CookedSection Meshlets;

	public CookedSection MeshletVertices;

	public CookedSection MeshletTriangles;

	public CookedSection Indices;

	public CookedSection VertexData;

	public CookedSection Name;

	public CookedSection Bones;
}
