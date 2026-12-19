using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Ferrite.Content.Format;

public static class GeneratedLodFormat
{
	public const int MaxLevels = 15;

	public static AssetId LevelMesh(in AssetId mesh, int level)
	{
		return Derived("glod"u8, in mesh, level);
	}

	internal static AssetId Derived(ReadOnlySpan<byte> tag, in AssetId mesh, int level)
	{
		Span<byte> span = stackalloc byte[16];
		tag.CopyTo(span);
		BinaryPrimitives.WriteInt64LittleEndian(span.Slice(4), mesh.ObjectId);
		BinaryPrimitives.WriteInt32LittleEndian(span.Slice(12), level);
		Span<byte> span2 = stackalloc byte[32];
		SHA256.HashData(span, span2);
		long num = BinaryPrimitives.ReadInt64LittleEndian(span2) & 0x7FFFFFFFFFFFFFFFL;
		return new AssetId(mesh.Guid, (num == 0L) ? 1 : num);
	}

	public static byte[] Write(ReadOnlySpan<GeneratedLodEntry> entries)
	{
		GeneratedLodHeader value = new GeneratedLodHeader
		{
			Magic = 1111573318u,
			Version = 1,
			Kind = CookedKind.GeneratedLods,
			HeaderSize = (uint)Unsafe.SizeOf<GeneratedLodHeader>()
		};
		value.Entries = new CookedSection
		{
			Offset = Unsafe.SizeOf<GeneratedLodHeader>(),
			Count = entries.Length
		};
		value.TotalSize = value.Entries.Offset + (long)entries.Length * (long)Unsafe.SizeOf<GeneratedLodEntry>();
		byte[] array = new byte[value.TotalSize];
		MemoryMarshal.Write(array, in value);
		MemoryMarshal.AsBytes(entries).CopyTo(array.AsSpan((int)value.Entries.Offset));
		return array;
	}

	public static float SwitchDistance(float error, float radius, float height, float pixels, float fieldOfView)
	{
		return error * height / (2f * pixels * MathF.Tan(fieldOfView * ((float)Math.PI / 360f))) + radius;
	}

	public static float CullDistance(float radius, float height, float pixels, float fieldOfView)
	{
		return radius * height / (pixels * MathF.Tan(fieldOfView * ((float)Math.PI / 360f)));
	}

	public static int Ends(in GeneratedLodEntry entry, float height, float pixels, float fieldOfView, float cull, Span<float> ends)
	{
		int num = entry.LevelCount + 1;
		float y = 0f;
		for (int i = 0; i < num; i++)
		{
			float x = ((i < entry.LevelCount) ? MathF.Min(SwitchDistance(entry.Errors[i], entry.Sphere.W, height, pixels, fieldOfView), cull) : cull);
			y = (ends[i] = MathF.Max(x, y));
		}
		return num;
	}
}
