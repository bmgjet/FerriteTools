using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct MeshHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public MeshFlags Flags;

	public uint HeaderSize;

	public long TotalSize;

	public int VertexCount;

	public int IndexCount;

	public Vector3 BoundsCenter;

	public Vector3 BoundsExtents;

	public CookedSection Streams;

	public CookedSection SubMeshes;

	public CookedSection Indices;

	public CookedSection VertexData;

	public CookedSection Name;

	public CookedSection Layout;
}
