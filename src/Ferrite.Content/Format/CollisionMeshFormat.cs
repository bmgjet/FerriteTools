using System;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Ferrite.Content.Format;

public static class CollisionMeshFormat
{
	public const uint Magic = 1280262982u;

	public const ushort Version = 2;

	public static AssetId Id(in AssetId mesh, bool convex, int cookingOptions)
	{
		Span<byte> destination = stackalloc byte[32];
		"fcol"u8.CopyTo(destination);
		BinaryPrimitives.WriteInt64LittleEndian(destination.Slice(4), mesh.ObjectId);
		destination[12] = (convex ? ((byte)1) : ((byte)0));
		BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(13), cookingOptions);
		Span<byte> span = stackalloc byte[32];
		SHA256.HashData(destination.Slice(0, 17), span);
		long num = BinaryPrimitives.ReadInt64LittleEndian(span) & 0x7FFFFFFFFFFFFFFFL;
		return new AssetId(mesh.Guid, (num == 0L) ? 1 : num);
	}
}
