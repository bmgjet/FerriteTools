using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MeshSubMesh
{
	public int IndexStart;

	public int IndexCount;

	public int BaseVertex;

	public MeshTopology Topology;

	public int FirstVertex;

	public int VertexCount;

	public Vector3 BoundsCenter;

	public Vector3 BoundsExtents;
}
