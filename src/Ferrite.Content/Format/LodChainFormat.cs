using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Ferrite.Content.Format;

public static class LodChainFormat
{
	public const ushort Version = 1;

	public const int MaxLevels = 15;

	public const uint DefinitionTag = 826559558u;

	public static AssetId Id(ReadOnlySpan<byte> definition)
	{
		Span<byte> span = stackalloc byte[32];
		SHA256.HashData(definition, span);
		long num = BinaryPrimitives.ReadInt64LittleEndian(span) & 0x7FFFFFFFFFFFFFFFL;
		return new AssetId(AssetId.LodChains, (num == 0L) ? 1 : num);
	}

	public static byte[] WriteDefinition(ReadOnlySpan<LodChainAuthoredLevel> levels)
	{
		int length = levels.Length;
		if (length < 1 || length > 15)
		{
			throw new ArgumentException($"{levels.Length} levels");
		}
		int num = 5;
		ReadOnlySpan<LodChainAuthoredLevel> readOnlySpan = levels;
		for (length = 0; length < readOnlySpan.Length; length++)
		{
			num += 27 + readOnlySpan[length].Materials.Length * 24;
		}
		byte[] array = new byte[num];
		BinaryPrimitives.WriteUInt32LittleEndian(array, 826559558u);
		array[4] = (byte)levels.Length;
		int num2 = 5;
		ReadOnlySpan<LodChainAuthoredLevel> readOnlySpan2 = levels;
		for (length = 0; length < readOnlySpan2.Length; length++)
		{
			ref readonly LodChainAuthoredLevel reference = ref readOnlySpan2[length];
			WriteId(array.AsSpan(num2), reference.Mesh);
			array[num2 + 24] = (byte)reference.Flags;
			BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(num2 + 25), checked((ushort)reference.Materials.Length));
			num2 += 27;
			AssetId[] materials = reference.Materials;
			for (int i = 0; i < materials.Length; i++)
			{
				AssetId id = materials[i];
				WriteId(array.AsSpan(num2), in id);
				num2 += 24;
			}
		}
		return array;
	}

	public static bool TryReadDefinition(ReadOnlySpan<byte> definition, out LodChainAuthoredLevel[] levels)
	{
		levels = null;
		if (definition.Length >= 5 && BinaryPrimitives.ReadUInt32LittleEndian(definition) == 826559558)
		{
			byte b = definition[4];
			if (b >= 1 && b <= 15)
			{
				LodChainAuthoredLevel[] array = new LodChainAuthoredLevel[definition[4]];
				int num = 5;
				for (int i = 0; i < array.Length; i++)
				{
					if (definition.Length - num < 27)
					{
						return false;
					}
					ushort num2 = BinaryPrimitives.ReadUInt16LittleEndian(definition.Slice(num + 25));
					if (definition.Length - num - 27 < num2 * 24)
					{
						return false;
					}
					AssetId[] array2 = new AssetId[num2];
					for (int j = 0; j < num2; j++)
					{
						array2[j] = ReadId(definition.Slice(num + 27 + j * 24));
					}
					array[i] = new LodChainAuthoredLevel(ReadId(definition.Slice(num)), (LodChainLevelFlags)definition[num + 24], array2);
					num += 27 + num2 * 24;
				}
				if (num != definition.Length)
				{
					return false;
				}
				levels = array;
				return true;
			}
		}
		return false;
	}

	private static void WriteId(Span<byte> to, in AssetId id)
	{
		BinaryPrimitives.WriteUInt64LittleEndian(to, id.Guid.Hi);
		BinaryPrimitives.WriteUInt64LittleEndian(to.Slice(8), id.Guid.Lo);
		BinaryPrimitives.WriteInt64LittleEndian(to.Slice(16), id.ObjectId);
	}

	private static AssetId ReadId(ReadOnlySpan<byte> from)
	{
		return new AssetId(new AssetGuid(BinaryPrimitives.ReadUInt64LittleEndian(from), BinaryPrimitives.ReadUInt64LittleEndian(from.Slice(8))), BinaryPrimitives.ReadInt64LittleEndian(from.Slice(16)));
	}

	public static byte[] Write(LodChainEntryFlags flags, Vector4 sphere, Vector4 bounds, ReadOnlySpan<LodChainLevel> levels, ReadOnlySpan<AssetId> materials, ReadOnlySpan<byte> definition)
	{
		int length = levels.Length;
		if (length < 1 || length > 15)
		{
			throw new ArgumentException($"{levels.Length} levels");
		}
		LodChainHeader value = new LodChainHeader
		{
			Magic = 1111573318u,
			Version = 1,
			Kind = CookedKind.LodChain,
			Flags = flags,
			HeaderSize = (uint)Unsafe.SizeOf<LodChainHeader>(),
			Sphere = sphere,
			Bounds = bounds
		};
		value.Levels = new CookedSection
		{
			Offset = Unsafe.SizeOf<LodChainHeader>(),
			Count = levels.Length
		};
		value.Materials = new CookedSection
		{
			Offset = value.Levels.Offset + (long)levels.Length * (long)Unsafe.SizeOf<LodChainLevel>(),
			Count = materials.Length
		};
		value.Definition = new CookedSection
		{
			Offset = value.Materials.Offset + (long)materials.Length * (long)Unsafe.SizeOf<AssetId>(),
			Count = definition.Length
		};
		value.TotalSize = value.Definition.Offset + definition.Length;
		byte[] array = new byte[value.TotalSize];
		MemoryMarshal.Write(array, in value);
		MemoryMarshal.AsBytes(levels).CopyTo(array.AsSpan((int)value.Levels.Offset));
		MemoryMarshal.AsBytes(materials).CopyTo(array.AsSpan((int)value.Materials.Offset));
		definition.CopyTo(array.AsSpan((int)value.Definition.Offset));
		return array;
	}
}
