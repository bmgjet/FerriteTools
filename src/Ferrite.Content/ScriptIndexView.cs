using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct ScriptIndexView
{
	private unsafe readonly byte* _base;

	private unsafe ref readonly ScriptIndexHeader H => ref *(ScriptIndexHeader*)_base;

	public unsafe bool IsValid => _base != null;

	private unsafe ReadOnlySpan<ScriptIndexEntry> Entries => new ReadOnlySpan<ScriptIndexEntry>(_base + H.Entries.Offset, (int)H.Entries.Count);

	public int Count => (int)H.Entries.Count;

	private unsafe ScriptIndexView(byte* data)
	{
		_base = data;
	}

	internal unsafe static ScriptIndexView Checked(byte* data)
	{
		return new ScriptIndexView(data);
	}

	public unsafe static bool TryOpen(byte* data, long length, out ScriptIndexView index)
	{
		index = default;
		if (data == null || length < sizeof(ScriptIndexHeader))
		{
			return false;
		}
		ref ScriptIndexHeader reference = ref *(ScriptIndexHeader*)data;
		if (reference.Magic != 1111573318 || reference.Version != 1 || reference.Kind != CookedKind.ScriptIndex || reference.HeaderSize != sizeof(ScriptIndexHeader))
		{
			return false;
		}
		if (reference.TotalSize > length)
		{
			return false;
		}
		long totalSize = reference.TotalSize;
		if (!CookedAsset.InBounds(in reference.Entries, sizeof(ScriptIndexEntry), totalSize) || !CookedAsset.InBounds(in reference.StringOffsets, 4, totalSize) || !CookedAsset.InBounds(in reference.StringData, 1, totalSize) || reference.StringOffsets.Count < 1)
		{
			return false;
		}
		index = new ScriptIndexView(data);
		return true;
	}

	private unsafe ReadOnlySpan<byte> String(int index)
	{
		ReadOnlySpan<int> readOnlySpan = new ReadOnlySpan<int>(_base + H.StringOffsets.Offset, (int)H.StringOffsets.Count);
		int num = readOnlySpan[index];
		return new ReadOnlySpan<byte>(_base + H.StringData.Offset + num, readOnlySpan[index + 1] - num);
	}

	public AssetGuid GuidAt(int i)
	{
		return Entries[i].Guid;
	}

	public ReadOnlySpan<byte> PathAt(int i)
	{
		return String(Entries[i].Path);
	}

	public int ExecutionOrderAt(int i)
	{
		return Entries[i].ExecutionOrder;
	}

	public ScriptIndexFlags FlagsAt(int i)
	{
		return Entries[i].Flags;
	}

	public bool TryGetScript(AssetGuid guid, out ReadOnlySpan<byte> path, out int executionOrder)
	{
		ScriptIndexFlags flags;
		ReadOnlySpan<byte> target;
		return TryGetScript(guid, out path, out executionOrder, out flags, out target);
	}

	public bool TryGetScript(AssetGuid guid, out ReadOnlySpan<byte> path, out int executionOrder, out ScriptIndexFlags flags, out ReadOnlySpan<byte> target)
	{
		ReadOnlySpan<ScriptIndexEntry> entries = Entries;
		int num = 0;
		int num2 = entries.Length - 1;
		while (num <= num2)
		{
			int num3 = num + num2 >>> 1;
			int num4 = entries[num3].Guid.CompareTo(guid);
			if (num4 == 0)
			{
				path = String(entries[num3].Path);
				executionOrder = entries[num3].ExecutionOrder;
				flags = entries[num3].Flags;
				target = (((flags & ScriptIndexFlags.Replaced) != 0) ? String(entries[num3].Target) : default(ReadOnlySpan<byte>));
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
		path = default;
		executionOrder = 0;
		flags = ScriptIndexFlags.None;
		target = default;
		return false;
	}
}
