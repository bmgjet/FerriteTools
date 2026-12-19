using System;
using System.Numerics;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly struct LodChainView
{
	private unsafe readonly byte* _base;

	private unsafe ref readonly LodChainHeader H => ref *(LodChainHeader*)_base;

	public unsafe bool IsValid => _base != null;

	public LodChainEntryFlags Flags => H.Flags;

	public Vector4 Sphere => H.Sphere;

	public Vector4 Bounds => H.Bounds;

	public unsafe ReadOnlySpan<LodChainLevel> Levels => new ReadOnlySpan<LodChainLevel>(_base + H.Levels.Offset, (int)H.Levels.Count);

	public unsafe ReadOnlySpan<byte> Definition => new ReadOnlySpan<byte>(_base + H.Definition.Offset, (int)H.Definition.Count);

	private unsafe LodChainView(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out LodChainView view)
	{
		view = default;
		if (data == null || length < sizeof(LodChainHeader))
		{
			return false;
		}
		ref LodChainHeader reference = ref *(LodChainHeader*)data;
		if (reference.Magic != 1111573318 || reference.Version != 1 || reference.Kind != CookedKind.LodChain || reference.HeaderSize != sizeof(LodChainHeader))
		{
			return false;
		}
		if (reference.TotalSize <= length)
		{
			long count = reference.Levels.Count;
			if (count >= 1 && count <= 15)
			{
				if (!CookedAsset.InBounds(in reference.Levels, sizeof(LodChainLevel), reference.TotalSize) || !CookedAsset.InBounds(in reference.Materials, sizeof(AssetId), reference.TotalSize) || !CookedAsset.InBounds(in reference.Definition, 1, reference.TotalSize))
				{
					return false;
				}
				ReadOnlySpan<LodChainLevel> readOnlySpan = new ReadOnlySpan<LodChainLevel>(data + reference.Levels.Offset, (int)reference.Levels.Count);
				for (int i = 0; i < readOnlySpan.Length; i++)
				{
					ref readonly LodChainLevel reference2 = ref readOnlySpan[i];
					if (reference2.MaterialStart + reference2.MaterialCount > reference.Materials.Count)
					{
						return false;
					}
				}
				view = new LodChainView(data);
				return true;
			}
		}
		return false;
	}

	public unsafe ReadOnlySpan<AssetId> Materials(in LodChainLevel level)
	{
		return new ReadOnlySpan<AssetId>(_base + H.Materials.Offset + (long)level.MaterialStart * (long)sizeof(AssetId), level.MaterialCount);
	}
}
