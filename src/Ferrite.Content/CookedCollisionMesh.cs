using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedCollisionMesh
{
	private unsafe readonly byte* _base;

	public unsafe ref readonly CollisionMeshHeader Header => ref *(CollisionMeshHeader*)_base;

	public unsafe bool IsValid => _base != null;

	public CollisionShape Shape => Header.Shape;

	public CookedKind Kind => Header.Kind;

	public ContentArch CookedBy => Header.CookedBy;

	public unsafe ReadOnlySpan<byte> Data => new ReadOnlySpan<byte>(_base + Header.Data.Offset, (int)Header.Data.Count);

	private unsafe CookedCollisionMesh(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out CookedCollisionMesh mesh)
	{
		mesh = default;
		if (data == null || length < sizeof(CollisionMeshHeader))
		{
			return false;
		}
		ref CollisionMeshHeader reference = ref *(CollisionMeshHeader*)data;
		if (reference.Magic != 1280262982 || reference.Version != 2 || reference.HeaderSize != sizeof(CollisionMeshHeader) || !ContentArchs.IsCollisionKind(reference.Kind) || ContentArchs.CollisionKind(reference.Shape, reference.Midphase) != reference.Kind || (reference.Shape == CollisionShape.Convex && reference.Midphase != CollisionMidphase.None) || (reference.Shape == CollisionShape.Triangle && reference.Midphase == CollisionMidphase.None) || reference.TotalSize > length || !CookedAsset.InBounds(in reference.Data, 1, reference.TotalSize))
		{
			return false;
		}
		mesh = new CookedCollisionMesh(data);
		return true;
	}

	public unsafe static bool TryOpen(byte* data, long length, CookedKind kind, out CookedCollisionMesh mesh)
	{
		if (!TryOpen(data, length, out mesh) || mesh.Header.Kind != kind)
		{
			CookedCollisionMesh cookedCollisionMesh = (mesh = default);
			return cookedCollisionMesh.IsValid;
		}
		return true;
	}
}
