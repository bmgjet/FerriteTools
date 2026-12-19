using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Ferrite.Content.Format;

public static class GpuTextureFormat
{
	public const uint Magic = 1481918278u;

	public const ushort Version = 1;

	public const ushort PackedVersion = 2;

	public const int TailBytes = 65536;

	public const long MainTextureFileId = 2800000L;

	public const int HeaderReadBytes = 1024;

	public const long TextureArrayFileId = 18700000L;

	public const long CubemapFileId = 8900000L;

	public const int CubeFaces = 6;

	public const long Texture3DFileId = 11700000L;

	public static bool Reads(ushort version)
	{
		if (version != 1)
		{
			return version == 2;
		}
		return true;
	}

	public static AssetId Id(in AssetId texture)
	{
		Span<byte> span = stackalloc byte[12];
		"fgtx"u8.CopyTo(span);
		BinaryPrimitives.WriteInt64LittleEndian(span.Slice(4), texture.ObjectId);
		Span<byte> span2 = stackalloc byte[32];
		SHA256.HashData(span, span2);
		long num = BinaryPrimitives.ReadInt64LittleEndian(span2) & 0x7FFFFFFFFFFFFFFFL;
		return new AssetId(texture.Guid, (num == 0L) ? 1 : num);
	}

	public static int UnitBytes(GpuPixelFormat format)
	{
		switch (format)
		{
		case GpuPixelFormat.Bc1Rgb:
		case GpuPixelFormat.Bc4:
			return 8;
		case GpuPixelFormat.Bc3:
		case GpuPixelFormat.Bc5:
		case GpuPixelFormat.Bc7:
			return 16;
		case GpuPixelFormat.Rgba8:
			return 4;
		default:
			return 0;
		}
	}

	public static bool IsBlock(GpuPixelFormat format)
	{
		switch (format)
		{
		case GpuPixelFormat.Bc1Rgb:
		case GpuPixelFormat.Bc3:
		case GpuPixelFormat.Bc4:
		case GpuPixelFormat.Bc5:
		case GpuPixelFormat.Bc7:
			return true;
		default:
			return false;
		}
	}

	public static long LevelBytes(GpuPixelFormat format, int width, int height)
	{
		if (!IsBlock(format))
		{
			return (long)width * (long)height * UnitBytes(format);
		}
		return (long)((width + 3) / 4) * (long)((height + 3) / 4) * UnitBytes(format);
	}

	public static int MipSize(int size, int level)
	{
		return Math.Max(1, size >> level);
	}

	public static int LevelLayers(GpuTextureFlags flags, int layers, int level)
	{
		if ((flags & GpuTextureFlags.Volume) == 0)
		{
			return Math.Max(1, layers);
		}
		return MipSize(Math.Max(1, layers), level);
	}

	public static long LevelBytes(in GpuTextureHeader header, int level)
	{
		return LevelLayers(header.Flags, header.Layers, level) * LevelBytes(header.Format, MipSize(header.Width, level), MipSize(header.Height, level));
	}

	public static int FullChain(int width, int height)
	{
		int num = 1;
		for (int num2 = Math.Max(width, height); num2 > 1; num2 >>= 1)
		{
			num++;
		}
		return num;
	}

	public static byte[] Write(GpuTextureHeader header, ReadOnlySpan<byte> name, ReadOnlySpan<byte[]> levels)
	{
		Span<long> span = stackalloc long[levels.Length];
		Span<long> span2 = stackalloc long[levels.Length];
		for (int i = 0; i < levels.Length; i++)
		{
			span[i] = levels[i].Length;
		}
		byte[] array = new byte[Layout(ref header, name.Length, span, span2)];
		for (int j = 0; j < levels.Length; j++)
		{
			levels[j].CopyTo(array, span2[j]);
		}
		WriteHeader(array, in header, name, span, span2);
		return array;
	}

	public unsafe static long Layout(ref GpuTextureHeader header, int nameLength, ReadOnlySpan<long> levelBytes, Span<long> offsets)
	{
		long num = 0L;
		ReadOnlySpan<long> readOnlySpan = levelBytes;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			long n = readOnlySpan[i];
			num += Align(n);
		}
		long num2 = Align(sizeof(GpuTextureHeader));
		header.Magic = 1481918278u;
		header.Version = 1;
		header.Kind = CookedKind.GpuTexture;
		header.HeaderSize = (uint)sizeof(GpuTextureHeader);
		header.MipCount = levelBytes.Length;
		header.Mips = new CookedSection
		{
			Offset = num2,
			Count = levelBytes.Length
		};
		num2 = Align(num2 + (long)levelBytes.Length * (long)sizeof(GpuMip));
		header.Data = new CookedSection
		{
			Offset = num2,
			Count = checked((int)num)
		};
		num2 = Align(num2 + num);
		header.Name = new CookedSection
		{
			Offset = num2,
			Count = nameLength
		};
		num2 = (header.TotalSize = Align(num2 + nameLength));
		long num3 = header.Data.Offset;
		long num4 = 0L;
		header.TailMips = 0;
		for (int num5 = levelBytes.Length - 1; num5 >= 0; num5--)
		{
			offsets[num5] = num3;
			num3 += Align(levelBytes[num5]);
			num4 += levelBytes[num5];
			if (header.TailMips == 0 || num4 <= 65536)
			{
				header.TailMips = levelBytes.Length - num5;
			}
		}
		return num2;
	}

	public unsafe static void WriteHeader(Span<byte> blob, in GpuTextureHeader header, ReadOnlySpan<byte> name, ReadOnlySpan<long> levelBytes, ReadOnlySpan<long> offsets)
	{
		Span<GpuMip> span = MemoryMarshal.Cast<byte, GpuMip>(blob.Slice((int)header.Mips.Offset, levelBytes.Length * sizeof(GpuMip)));
		for (int i = 0; i < levelBytes.Length; i++)
		{
			span[i] = new GpuMip
			{
				Width = MipSize(header.Width, i),
				Height = MipSize(header.Height, i),
				Offset = offsets[i],
				Size = levelBytes[i]
			};
		}
		if (!name.IsEmpty)
		{
			name.CopyTo(blob.Slice((int)header.Name.Offset));
		}
		MemoryMarshal.Write(blob, in header);
	}

	private static long Align(long n)
	{
		return (n + 16 - 1) / 16 * 16;
	}
}
