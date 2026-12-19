using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly struct MeshSummaryView
{
	private unsafe readonly byte* _base;

	private unsafe ref readonly MeshSummaryHeader H => ref *(MeshSummaryHeader*)_base;

	public unsafe bool IsValid => _base != null;

	private unsafe ReadOnlySpan<MeshSummaryEntry> Entries
	{
		get
		{
			if (_base != null)
			{
				return new ReadOnlySpan<MeshSummaryEntry>(_base + H.Entries.Offset, (int)H.Entries.Count);
			}
			return default;
		}
	}

	public int Count => Entries.Length;

	private unsafe MeshSummaryView(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out MeshSummaryView view)
	{
		view = default;
		if (data == null || length < sizeof(MeshSummaryHeader))
		{
			return false;
		}
		ref MeshSummaryHeader reference = ref *(MeshSummaryHeader*)data;
		if (reference.Magic != 1297304902 || reference.Version != 1 || reference.HeaderSize != sizeof(MeshSummaryHeader))
		{
			return false;
		}
		if (reference.TotalSize > length || !CookedAsset.InBounds(in reference.Entries, sizeof(MeshSummaryEntry), reference.TotalSize))
		{
			return false;
		}
		view = new MeshSummaryView(data);
		return true;
	}

	public ref readonly MeshSummaryEntry EntryAt(int i)
	{
		return ref Entries[i];
	}

	public int Find(in AssetId mesh)
	{
		ReadOnlySpan<MeshSummaryEntry> entries = Entries;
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
}
