using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedGpuTexture
{
	private unsafe readonly byte* _base;

	public unsafe ref readonly GpuTextureHeader Header => ref *(GpuTextureHeader*)_base;

	public unsafe bool IsValid => _base != null;

	public int TailTop => Header.MipCount - Math.Clamp(Header.TailMips, 1, Header.MipCount);

	public int Width => Header.Width;

	public int Height => Header.Height;

	public int MipCount => Header.MipCount;

	public GpuPixelFormat Format => Header.Format;

	public GpuTextureFlags Flags => Header.Flags;

	public bool Srgb => (Header.Flags & GpuTextureFlags.Srgb) != 0;

	public bool IsArray
	{
		get
		{
			if (Header.Layers > 0 && !IsCube)
			{
				return !IsVolume;
			}
			return false;
		}
	}

	public bool IsCube => (Header.Flags & GpuTextureFlags.Cube) != 0;

	public bool IsVolume => (Header.Flags & GpuTextureFlags.Volume) != 0;

	public int LayerCount => Math.Max(1, Header.Layers);

	public unsafe ReadOnlySpan<GpuMip> Mips => new ReadOnlySpan<GpuMip>(_base + Header.Mips.Offset, Header.MipCount);

	public unsafe ReadOnlySpan<byte> Name => new ReadOnlySpan<byte>(_base + Header.Name.Offset, (int)Header.Name.Count);

	private unsafe CookedGpuTexture(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out CookedGpuTexture texture)
	{
		if (TryOpenPrefix(data, length, out texture, out var finestLevel) && finestLevel == 0 && texture.Header.TotalSize <= length && CookedAsset.InBounds(in texture.Header.Name, 1, texture.Header.TotalSize))
		{
			return true;
		}
		texture = default;
		return false;
	}

	public unsafe static bool TryOpenPrefix(byte* data, long length, out CookedGpuTexture texture, out int finestLevel)
	{
		texture = default;
		finestLevel = 0;
		if (data == null || length < sizeof(GpuTextureHeader))
		{
			return false;
		}
		ref GpuTextureHeader reference = ref *(GpuTextureHeader*)data;
		if (reference.Magic != 1481918278 || !GpuTextureFormat.Reads(reference.Version) || reference.HeaderSize != sizeof(GpuTextureHeader) || reference.Kind != CookedKind.GpuTexture)
		{
			return false;
		}
		if (!CookedAsset.InBounds(in reference.Mips, sizeof(GpuMip), reference.TotalSize) || !CookedAsset.InBounds(in reference.Data, 1, reference.TotalSize))
		{
			return false;
		}
		if (reference.Width <= 0 || reference.Height <= 0 || reference.MipCount <= 0 || reference.Mips.Count != reference.MipCount || GpuTextureFormat.UnitBytes(reference.Format) == 0)
		{
			return false;
		}
		if (reference.TailMips < 1 || reference.TailMips > reference.MipCount || reference.Layers < 0 || !CubeShaped(in reference))
		{
			return false;
		}
		if ((long)reference.Width * (long)reference.Height > uint.MaxValue || (long)reference.Width * (long)reference.Height * Math.Max(1, reference.Layers) > uint.MaxValue)
		{
			return false;
		}
		if (reference.Mips.Offset + (long)reference.MipCount * (long)sizeof(GpuMip) > length)
		{
			return false;
		}
		bool flag = reference.Version == 2;
		if (flag && reference.MipCount > GpuTextureFormat.FullChain(reference.Width, reference.Height))
		{
			return false;
		}
		ReadOnlySpan<GpuMip> readOnlySpan = new ReadOnlySpan<GpuMip>(data + reference.Mips.Offset, reference.MipCount);
		long num = 0L;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			ref readonly GpuMip reference2 = ref readOnlySpan[i];
			if (reference2.Width != GpuTextureFormat.MipSize(reference.Width, i) || reference2.Height != GpuTextureFormat.MipSize(reference.Height, i))
			{
				return false;
			}
			long num2 = GpuTextureFormat.LevelBytes(in reference, i);
			if (reference2.Size != num2 && (!flag || i >= reference.MipCount - reference.TailMips || reference2.Size <= 0 || reference2.Size >= num2))
			{
				return false;
			}
			if (reference2.Offset < reference.Data.Offset || reference2.Size > reference.Data.Offset + reference.Data.Count - reference2.Offset)
			{
				return false;
			}
			num += num2;
		}
		if (num > int.MaxValue)
		{
			return false;
		}
		finestLevel = reference.MipCount;
		int num3 = reference.MipCount - 1;
		while (num3 >= 0 && readOnlySpan[num3].Offset + readOnlySpan[num3].Size <= length && readOnlySpan[num3].Size == GpuTextureFormat.LevelBytes(in reference, num3))
		{
			finestLevel = num3;
			num3--;
		}
		texture = new CookedGpuTexture(data);
		return true;
	}

	private static bool CubeShaped(in GpuTextureHeader h)
	{
		if ((h.Flags & GpuTextureFlags.Cube) != 0)
		{
			if (h.Layers == 6)
			{
				return h.Width == h.Height;
			}
			return false;
		}
		return true;
	}

	public long BytesThrough(int level)
	{
		ref readonly GpuMip reference = ref Mips[level];
		return reference.Offset + reference.Size;
	}

	public unsafe ReadOnlySpan<byte> Level(int level)
	{
		ref readonly GpuMip reference = ref Mips[level];
		return new ReadOnlySpan<byte>(_base + reference.Offset, (int)reference.Size);
	}

	public unsafe ReadOnlySpan<byte> Layer(int level, int layer)
	{
		ref readonly GpuMip reference = ref Mips[level];
		long num = reference.Size / LayerCount;
		if ((uint)layer >= (uint)LayerCount)
		{
			throw new ArgumentOutOfRangeException("layer");
		}
		return new ReadOnlySpan<byte>(_base + reference.Offset + layer * num, (int)num);
	}

	public unsafe ReadOnlySpan<byte> LevelsFrom(int firstLevel)
	{
		ref readonly GpuMip reference = ref Mips[firstLevel];
		return new ReadOnlySpan<byte>(_base + Header.Data.Offset, (int)(reference.Offset + reference.Size - Header.Data.Offset));
	}
}
