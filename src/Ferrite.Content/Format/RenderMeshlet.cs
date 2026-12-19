using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RenderMeshlet
{
	public Vector3 Center;

	public float Radius;

	public Vector3 ConeApex;

	public float ConeCutoff;

	public Vector3 ConeAxis;

	public sbyte ConeAxisX8;

	public sbyte ConeAxisY8;

	public sbyte ConeAxisZ8;

	public sbyte ConeCutoff8;

	public uint VertexOffset;

	public uint TriangleOffset;

	public uint FirstIndex;

	public byte VertexCount;

	public byte TriangleCount;

	public ushort SubMesh;
}
