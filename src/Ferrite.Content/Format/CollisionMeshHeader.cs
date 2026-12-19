using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct CollisionMeshHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public uint Flags;

	public uint HeaderSize;

	public long TotalSize;

	public CollisionShape Shape;

	public ContentArch CookedBy;

	public CollisionMidphase Midphase;

	public ushort Reserved;

	public int CookingOptions;

	public uint PhysXVersion;

	public AssetId Mesh;

	public int VertexCount;

	public int TriangleCount;

	public Vector3 BoundsCenter;

	public Vector3 BoundsExtents;

	public CookedSection Data;
}
