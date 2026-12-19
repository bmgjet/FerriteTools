using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedRenderMaterial
{
	private unsafe readonly byte* _base;

	public unsafe ref readonly RenderMaterialHeader Header => ref *(RenderMaterialHeader*)_base;

	public unsafe bool IsValid => _base != null;

	public MaterialFamily Family => Header.Family;

	public RenderMaterialFlags Flags => Header.Flags;

	public bool ClosedShader => (Header.Flags & RenderMaterialFlags.ClosedShader) != 0;

	public unsafe ReadOnlySpan<RenderMaterialTexture> Textures => new ReadOnlySpan<RenderMaterialTexture>(_base + Header.Textures.Offset, (int)Header.Textures.Count);

	public unsafe ReadOnlySpan<RenderMaterialConstant> Constants => new ReadOnlySpan<RenderMaterialConstant>(_base + Header.Constants.Offset, (int)Header.Constants.Count);

	public unsafe ReadOnlySpan<int> Keywords => new ReadOnlySpan<int>(_base + Header.Keywords.Offset, (int)Header.Keywords.Count);

	public unsafe ReadOnlySpan<int> Tags => new ReadOnlySpan<int>(_base + Header.Tags.Offset, (int)Header.Tags.Count);

	public unsafe ReadOnlySpan<int> DisabledPasses => new ReadOnlySpan<int>(_base + Header.DisabledPasses.Offset, (int)Header.DisabledPasses.Count);

	public int StringCount => (int)Header.StringOffsets.Count - 1;

	public ReadOnlySpan<byte> Name => String(Header.Name);

	private unsafe CookedRenderMaterial(byte* data)
	{
		_base = data;
	}

	public unsafe static bool IsOtherVersion(byte* data, long length, out ushort version)
	{
		version = 0;
		if (data == null || length < sizeof(RenderMaterialHeader))
		{
			return false;
		}
		ref RenderMaterialHeader reference = ref *(RenderMaterialHeader*)data;
		version = reference.Version;
		if (reference.Magic == 1280593222)
		{
			return reference.Version != 2;
		}
		return false;
	}

	public unsafe static bool TryOpen(byte* data, long length, out CookedRenderMaterial material)
	{
		material = default;
		if (data == null || length < sizeof(RenderMaterialHeader))
		{
			return false;
		}
		ref RenderMaterialHeader reference = ref *(RenderMaterialHeader*)data;
		if (reference.Magic != 1280593222 || reference.Version != 2 || reference.HeaderSize != sizeof(RenderMaterialHeader) || reference.Kind != CookedKind.RenderMaterial || reference.TotalSize > length)
		{
			return false;
		}
		long totalSize = reference.TotalSize;
		if (!CookedAsset.InBounds(in reference.Textures, sizeof(RenderMaterialTexture), totalSize) || !CookedAsset.InBounds(in reference.Constants, sizeof(RenderMaterialConstant), totalSize) || !CookedAsset.InBounds(in reference.Keywords, 4, totalSize) || !CookedAsset.InBounds(in reference.Tags, 4, totalSize) || !CookedAsset.InBounds(in reference.DisabledPasses, 4, totalSize) || !CookedAsset.InBounds(in reference.StringOffsets, 4, totalSize) || !CookedAsset.InBounds(in reference.StringData, 1, totalSize))
		{
			return false;
		}
		if (reference.StringOffsets.Count < 1 || reference.Tags.Count % 2 != 0L || reference.InvalidKeywordCount < 0 || reference.InvalidKeywordCount > reference.Keywords.Count)
		{
			return false;
		}
		if (reference.BaseMap < -1 || reference.BaseMap >= reference.Textures.Count || reference.NormalMap < -1 || reference.NormalMap >= reference.Textures.Count)
		{
			return false;
		}
		int num = (int)(reference.StringOffsets.Count - 1);
		ReadOnlySpan<int> readOnlySpan = new ReadOnlySpan<int>(data + reference.StringOffsets.Offset, (int)reference.StringOffsets.Count);
		for (int i = 0; i < num; i++)
		{
			if (readOnlySpan[i] < 0 || readOnlySpan[i] > readOnlySpan[i + 1] || readOnlySpan[i + 1] > reference.StringData.Count)
			{
				return false;
			}
		}
		if (reference.Name < -1 || reference.Name >= num || reference.ShaderName < -1 || reference.ShaderName >= num || reference.ShaderPath < -1 || reference.ShaderPath >= num)
		{
			return false;
		}
		ReadOnlySpan<RenderMaterialTexture> readOnlySpan2 = new ReadOnlySpan<RenderMaterialTexture>(data + reference.Textures.Offset, (int)reference.Textures.Count);
		for (int j = 0; j < readOnlySpan2.Length; j++)
		{
			RenderMaterialTexture renderMaterialTexture = readOnlySpan2[j];
			if (renderMaterialTexture.Name < 0 || renderMaterialTexture.Name >= num)
			{
				return false;
			}
		}
		ReadOnlySpan<RenderMaterialConstant> readOnlySpan3 = new ReadOnlySpan<RenderMaterialConstant>(data + reference.Constants.Offset, (int)reference.Constants.Count);
		for (int j = 0; j < readOnlySpan3.Length; j++)
		{
			RenderMaterialConstant renderMaterialConstant = readOnlySpan3[j];
			if (renderMaterialConstant.Name < 0 || renderMaterialConstant.Name >= num)
			{
				return false;
			}
		}
		if (!Indices(data, reference.Keywords, num) || !Indices(data, reference.Tags, num) || !Indices(data, reference.DisabledPasses, num))
		{
			return false;
		}
		material = new CookedRenderMaterial(data);
		return true;
	}

	private unsafe static bool Indices(byte* data, CookedSection s, long strings)
	{
		ReadOnlySpan<int> readOnlySpan = new ReadOnlySpan<int>(data + s.Offset, (int)s.Count);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			int num = readOnlySpan[i];
			if (num < 0 || num >= strings)
			{
				return false;
			}
		}
		return true;
	}

	public unsafe ReadOnlySpan<byte> String(int index)
	{
		if (index < 0)
		{
			return default;
		}
		ReadOnlySpan<int> readOnlySpan = new ReadOnlySpan<int>(_base + Header.StringOffsets.Offset, (int)Header.StringOffsets.Count);
		return new ReadOnlySpan<byte>(_base + Header.StringData.Offset + readOnlySpan[index], readOnlySpan[index + 1] - readOnlySpan[index]);
	}

	public bool TryGetTexture(ReadOnlySpan<byte> name, out RenderMaterialTexture texture)
	{
		ReadOnlySpan<RenderMaterialTexture> textures = Textures;
		for (int i = 0; i < textures.Length; i++)
		{
			ref readonly RenderMaterialTexture reference = ref textures[i];
			if (String(reference.Name).SequenceEqual(name))
			{
				texture = reference;
				return true;
			}
		}
		texture = default;
		return false;
	}

	public bool TryGetConstant(ReadOnlySpan<byte> name, out RenderMaterialConstant constant)
	{
		ReadOnlySpan<RenderMaterialConstant> constants = Constants;
		for (int i = 0; i < constants.Length; i++)
		{
			ref readonly RenderMaterialConstant reference = ref constants[i];
			if (String(reference.Name).SequenceEqual(name))
			{
				constant = reference;
				return true;
			}
		}
		constant = default;
		return false;
	}

	public bool HasKeyword(ReadOnlySpan<byte> keyword)
	{
		ReadOnlySpan<int> readOnlySpan = Keywords;
		int invalidKeywordCount = Header.InvalidKeywordCount;
		readOnlySpan = readOnlySpan.Slice(0, readOnlySpan.Length - invalidKeywordCount);
		for (invalidKeywordCount = 0; invalidKeywordCount < readOnlySpan.Length; invalidKeywordCount++)
		{
			int index = readOnlySpan[invalidKeywordCount];
			if (String(index).SequenceEqual(keyword))
			{
				return true;
			}
		}
		return false;
	}
}
