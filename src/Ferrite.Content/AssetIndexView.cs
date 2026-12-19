using System;
using System.Text;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct AssetIndexView
{
	private unsafe readonly byte* _base;

	private unsafe ref readonly AssetIndexHeader H => ref *(AssetIndexHeader*)_base;

	public unsafe bool IsValid => _base != null;

	private unsafe ReadOnlySpan<AssetIndexEntry> Entries => new ReadOnlySpan<AssetIndexEntry>(_base + H.Entries.Offset, (int)H.Entries.Count);

	private unsafe ReadOnlySpan<int> LabelIndices => new ReadOnlySpan<int>(_base + H.Labels.Offset, (int)H.Labels.Count);

	public int Count => (int)H.Entries.Count;

	private unsafe AssetIndexView(byte* data)
	{
		_base = data;
	}

	internal unsafe static AssetIndexView Checked(byte* data)
	{
		return new AssetIndexView(data);
	}

	public unsafe static bool TryOpen(byte* data, long length, out AssetIndexView index)
	{
		index = default;
		if (data == null || length < sizeof(AssetIndexHeader))
		{
			return false;
		}
		ref AssetIndexHeader reference = ref *(AssetIndexHeader*)data;
		if (reference.Magic != 1111573318 || reference.Version != 1 || reference.Kind != CookedKind.AssetIndex || reference.HeaderSize != sizeof(AssetIndexHeader))
		{
			return false;
		}
		if (reference.TotalSize > length)
		{
			return false;
		}
		long totalSize = reference.TotalSize;
		if (!CookedAsset.InBounds(in reference.Entries, sizeof(AssetIndexEntry), totalSize) || !CookedAsset.InBounds(in reference.Labels, 4, totalSize) || !CookedAsset.InBounds(in reference.StringOffsets, 4, totalSize) || !CookedAsset.InBounds(in reference.StringData, 1, totalSize) || reference.StringOffsets.Count < 1)
		{
			return false;
		}
		index = new AssetIndexView(data);
		return true;
	}

	public unsafe ReadOnlySpan<byte> String(int index)
	{
		if (index < 0)
		{
			return default;
		}
		ReadOnlySpan<int> readOnlySpan = new ReadOnlySpan<int>(_base + H.StringOffsets.Offset, (int)H.StringOffsets.Count);
		int num = readOnlySpan[index];
		return new ReadOnlySpan<byte>(_base + H.StringData.Offset + num, readOnlySpan[index + 1] - num);
	}

	public ref readonly AssetIndexEntry EntryAt(int i)
	{
		return ref Entries[i];
	}

	public int Find(in AssetGuid guid)
	{
		ReadOnlySpan<AssetIndexEntry> entries = Entries;
		int num = 0;
		int num2 = entries.Length - 1;
		while (num <= num2)
		{
			int num3 = num + num2 >>> 1;
			int num4 = entries[num3].Guid.CompareTo(guid);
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

	public ReadOnlySpan<int> LabelsOf(int entry)
	{
		ref readonly AssetIndexEntry reference = ref Entries[entry];
		return LabelIndices.Slice(reference.LabelStart, reference.LabelCount);
	}

	public bool HasLabel(int entry, ReadOnlySpan<byte> label)
	{
		ReadOnlySpan<int> readOnlySpan = LabelsOf(entry);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			int index = readOnlySpan[i];
			if (Ascii.EqualsIgnoreCase(String(index), label))
			{
				return true;
			}
		}
		return false;
	}
}
