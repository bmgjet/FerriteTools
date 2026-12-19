using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct LodMeshView
{
	private unsafe readonly byte* _base;

	private unsafe ref readonly LodMeshHeader H => ref *(LodMeshHeader*)_base;

	public unsafe bool IsValid => _base != null;

	private unsafe ReadOnlySpan<LodMeshEntry> Entries => new ReadOnlySpan<LodMeshEntry>(_base + H.Entries.Offset, (int)H.Entries.Count);

	private unsafe ReadOnlySpan<LodMeshSibling> AllSiblings => new ReadOnlySpan<LodMeshSibling>(_base + H.Siblings.Offset, (int)H.Siblings.Count);

	public int Count => (int)H.Entries.Count;

	private unsafe LodMeshView(byte* data)
	{
		_base = data;
	}

	internal unsafe static LodMeshView Checked(byte* data)
	{
		return new LodMeshView(data);
	}

	public unsafe static bool TryOpen(byte* data, long length, out LodMeshView view)
	{
		view = default;
		if (data == null || length < sizeof(LodMeshHeader))
		{
			return false;
		}
		ref LodMeshHeader reference = ref *(LodMeshHeader*)data;
		if (reference.Magic != 1111573318 || reference.Version != 1 || reference.Kind != CookedKind.LodMeshes || reference.HeaderSize != sizeof(LodMeshHeader))
		{
			return false;
		}
		if (reference.TotalSize > length)
		{
			return false;
		}
		if (!CookedAsset.InBounds(in reference.Entries, sizeof(LodMeshEntry), reference.TotalSize) || !CookedAsset.InBounds(in reference.Siblings, sizeof(LodMeshSibling), reference.TotalSize))
		{
			return false;
		}
		ReadOnlySpan<LodMeshEntry> readOnlySpan = new ReadOnlySpan<LodMeshEntry>(data + reference.Entries.Offset, (int)reference.Entries.Count);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			ref readonly LodMeshEntry reference2 = ref readOnlySpan[i];
			if (reference2.FirstSibling < 0 || reference2.SiblingCount < 0 || (long)reference2.FirstSibling + (long)reference2.SiblingCount > reference.Siblings.Count)
			{
				return false;
			}
		}
		view = new LodMeshView(data);
		return true;
	}

	public ref readonly LodMeshEntry EntryAt(int i)
	{
		return ref Entries[i];
	}

	public int Find(in AssetId mesh)
	{
		ReadOnlySpan<LodMeshEntry> entries = Entries;
		int num = 0;
		int num2 = entries.Length - 1;
		while (num <= num2)
		{
			int num3 = num + num2 >>> 1;
			int num4 = entries[num3].Mesh.CompareTo(mesh);
			if (num4 == 0)
			{
				return num3;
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
		return -1;
	}

	public unsafe ReadOnlySpan<LodMeshSibling> Siblings(in AssetId mesh)
	{
		ReadOnlySpan<LodMeshSibling> result;
		if (_base == null)
		{
			result = default;
			return result;
		}
		int num = Find(in mesh);
		if (num < 0)
		{
			result = default;
			return result;
		}
		ref readonly LodMeshEntry reference = ref Entries[num];
		result = AllSiblings;
		return result.Slice(reference.FirstSibling, reference.SiblingCount);
	}
}
