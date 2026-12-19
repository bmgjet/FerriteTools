using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct PrefabAttributeView
{
	private unsafe readonly byte* _base;

	private unsafe ref readonly PrefabAttributeHeader H => ref *(PrefabAttributeHeader*)_base;

	public unsafe bool IsValid => _base != null;

	private unsafe ReadOnlySpan<PrefabAttributePrefab> Prefabs => new ReadOnlySpan<PrefabAttributePrefab>(_base + H.Prefabs.Offset, (int)H.Prefabs.Count);

	private unsafe ReadOnlySpan<int> AllObjects => new ReadOnlySpan<int>(_base + H.Objects.Offset, (int)H.Objects.Count);

	private unsafe ReadOnlySpan<AssetGuid> AllAssets => new ReadOnlySpan<AssetGuid>(_base + H.Assets.Offset, (int)H.Assets.Count);

	public unsafe int PrefabCount
	{
		get
		{
			if (_base != null)
			{
				return (int)H.Prefabs.Count;
			}
			return 0;
		}
	}

	private unsafe PrefabAttributeView(byte* data)
	{
		_base = data;
	}

	internal unsafe static PrefabAttributeView Checked(byte* data)
	{
		return new PrefabAttributeView(data);
	}

	public unsafe static bool TryOpen(byte* data, long length, out PrefabAttributeView view)
	{
		view = default;
		if (data == null || length < sizeof(PrefabAttributeHeader))
		{
			return false;
		}
		ref PrefabAttributeHeader reference = ref *(PrefabAttributeHeader*)data;
		if (reference.Magic != 1111573318 || reference.Version != 1 || reference.Kind != CookedKind.PrefabAttributes || reference.HeaderSize != sizeof(PrefabAttributeHeader))
		{
			return false;
		}
		if (reference.TotalSize > length)
		{
			return false;
		}
		if (!CookedAsset.InBounds(in reference.Prefabs, sizeof(PrefabAttributePrefab), reference.TotalSize) || !CookedAsset.InBounds(in reference.Objects, 4, reference.TotalSize) || !CookedAsset.InBounds(in reference.Assets, sizeof(AssetGuid), reference.TotalSize))
		{
			return false;
		}
		ReadOnlySpan<PrefabAttributePrefab> readOnlySpan = new ReadOnlySpan<PrefabAttributePrefab>(data + reference.Prefabs.Offset, (int)reference.Prefabs.Count);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			ref readonly PrefabAttributePrefab reference2 = ref readOnlySpan[i];
			if (reference2.FirstObject < 0 || reference2.GameObjectCount < 1 || reference2.AttributeCount < 1 || reference2.ContextCount < 0 || reference2.ReferringCount < 0)
			{
				return false;
			}
			if ((long)reference2.FirstObject + (long)reference2.GameObjectCount + reference2.AttributeCount + reference2.ContextCount + reference2.ReferringCount > reference.Objects.Count)
			{
				return false;
			}
			if (reference2.FirstAsset < 0 || reference2.AssetCount < 0 || (long)reference2.FirstAsset + (long)reference2.AssetCount > reference.Assets.Count)
			{
				return false;
			}
		}
		view = new PrefabAttributeView(data);
		return true;
	}

	public unsafe bool TryFind(in AssetGuid prefab, out PrefabAttributePrefab entry)
	{
		entry = default;
		if (_base == null)
		{
			return false;
		}
		ReadOnlySpan<PrefabAttributePrefab> prefabs = Prefabs;
		int num = 0;
		int num2 = prefabs.Length - 1;
		while (num <= num2)
		{
			int num3 = num + num2 >>> 1;
			int num4 = prefabs[num3].Prefab.CompareTo(prefab);
			if (num4 == 0)
			{
				entry = prefabs[num3];
				return true;
			}
			if (num4 < 0)
			{
				num = num3 + 1;
			}
			else
			{
				num2 = num3 - 1;
			}
		}
		return false;
	}

	public PrefabAttributePrefab At(int index)
	{
		return Prefabs[index];
	}

	public ReadOnlySpan<int> GameObjects(in PrefabAttributePrefab entry)
	{
		return AllObjects.Slice(entry.FirstObject, entry.GameObjectCount);
	}

	public ReadOnlySpan<int> Attributes(in PrefabAttributePrefab entry)
	{
		return AllObjects.Slice(entry.FirstObject + entry.GameObjectCount, entry.AttributeCount);
	}

	public ReadOnlySpan<int> Context(in PrefabAttributePrefab entry)
	{
		return AllObjects.Slice(entry.FirstObject + entry.GameObjectCount + entry.AttributeCount, entry.ContextCount);
	}

	public ReadOnlySpan<AssetGuid> OnlyAttributesReferTo(in PrefabAttributePrefab entry)
	{
		return AllAssets.Slice(entry.FirstAsset, entry.AssetCount);
	}

	public ReadOnlySpan<int> Referring(in PrefabAttributePrefab entry)
	{
		return AllObjects.Slice(entry.FirstObject + entry.GameObjectCount + entry.AttributeCount + entry.ContextCount, entry.ReferringCount);
	}
}
