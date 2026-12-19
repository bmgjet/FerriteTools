using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct MeshSummaryEntry
{
	public AssetId Mesh;

	public Vector3 BoundsCenter;

	public Vector3 BoundsExtents;

	public int VertexCount;

	public int SubMeshCount;

	public MeshFlags Flags;

	public uint Reserved;
}
