using System;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Ferrite.Content.Format;

public static class RenderMaterialFormat
{
	public const uint Magic = 1280593222u;

	public const ushort Version = 2;

	public const long MaterialFileId = 2100000L;

	public static AssetId Id(in AssetId material)
	{
		Span<byte> span = stackalloc byte[12];
		"fmtl"u8.CopyTo(span);
		BinaryPrimitives.WriteInt64LittleEndian(span.Slice(4), material.ObjectId);
		Span<byte> span2 = stackalloc byte[32];
		SHA256.HashData(span, span2);
		long num = BinaryPrimitives.ReadInt64LittleEndian(span2) & 0x7FFFFFFFFFFFFFFFL;
		return new AssetId(material.Guid, (num == 0L) ? 1 : num);
	}
}
