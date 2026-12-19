using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace Ferrite.Content.Format;

public static class RenderMeshFormat
{
	public const uint Magic = 1397576262u;

	public const ushort Version = 5;

	public const int MaxMeshletVertices = 64;

	public const int MaxMeshletTriangles = 124;

	public static AssetId Id(in AssetId mesh)
	{
		Span<byte> span = stackalloc byte[12];
		"frms"u8.CopyTo(span);
		BinaryPrimitives.WriteInt64LittleEndian(span.Slice(4), mesh.ObjectId);
		Span<byte> span2 = stackalloc byte[32];
		SHA256.HashData(span, span2);
		long num = BinaryPrimitives.ReadInt64LittleEndian(span2) & 0x7FFFFFFFFFFFFFFFL;
		return new AssetId(mesh.Guid, (num == 0L) ? 1 : num);
	}

	public static Vector3 DecodeOctahedral(short qx, short qy)
	{
		float num = MathF.Max((float)qx / 32767f, -1f);
		float num2 = MathF.Max((float)qy / 32767f, -1f);
		float num3 = 1f - MathF.Abs(num) - MathF.Abs(num2);
		float num4 = MathF.Max(0f - num3, 0f);
		num += ((num >= 0f) ? (0f - num4) : num4);
		num2 += ((num2 >= 0f) ? (0f - num4) : num4);
		float num5 = MathF.Sqrt(num * num + num2 * num2 + num3 * num3);
		return new Vector3(num / num5, num2 / num5, num3 / num5);
	}
}
