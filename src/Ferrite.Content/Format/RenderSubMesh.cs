using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RenderSubMesh
{
	public int FirstIndex;

	public int IndexCount;

	public int FirstMeshlet;

	public int MeshletCount;

	public Vector3 BoundsCenter;

	public Vector3 BoundsExtents;

	public Vector4 UvDensity;
}
