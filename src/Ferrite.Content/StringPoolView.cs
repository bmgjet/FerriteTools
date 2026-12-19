using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct StringPoolView
{
	private unsafe readonly byte* _base;

	private unsafe ref readonly StringPoolHeader H => ref *(StringPoolHeader*)_base;

	public unsafe bool IsValid => _base != null;

	private unsafe ReadOnlySpan<StringPoolEntry> Entries => new ReadOnlySpan<StringPoolEntry>(_base + H.Entries.Offset, (int)H.Entries.Count);

	private unsafe ReadOnlySpan<StringPoolName> Names => new ReadOnlySpan<StringPoolName>(_base + H.Names.Offset, (int)H.Names.Count);

	private unsafe ReadOnlySpan<StringPoolPrefab> Prefabs => new ReadOnlySpan<StringPoolPrefab>(_base + H.Prefabs.Offset, (int)H.Prefabs.Count);

	public int Count => (int)H.Entries.Count;

	public int PrefabCount => (int)H.Prefabs.Count;

	private unsafe StringPoolView(byte* data)
	{
		_base = data;
	}

	internal unsafe static StringPoolView Checked(byte* data)
	{
		return new StringPoolView(data);
	}

	public unsafe static bool TryOpen(byte* data, long length, out StringPoolView pool)
	{
		pool = default;
		if (data == null || length < sizeof(StringPoolHeader))
		{
			return false;
		}
		ref StringPoolHeader reference = ref *(StringPoolHeader*)data;
		if (reference.Magic != 1111573318 || reference.Version != 1 || reference.Kind != CookedKind.StringPool || reference.HeaderSize != sizeof(StringPoolHeader))
		{
			return false;
		}
		if (reference.TotalSize > length)
		{
			return false;
		}
		long totalSize = reference.TotalSize;
		if (!CookedAsset.InBounds(in reference.Entries, sizeof(StringPoolEntry), totalSize) || !CookedAsset.InBounds(in reference.Names, sizeof(StringPoolName), totalSize) || !CookedAsset.InBounds(in reference.Prefabs, sizeof(StringPoolPrefab), totalSize) || !CookedAsset.InBounds(in reference.StringOffsets, 4, totalSize) || !CookedAsset.InBounds(in reference.StringData, 1, totalSize) || reference.StringOffsets.Count < 1)
		{
			return false;
		}
		pool = new StringPoolView(data);
		return true;
	}

	private unsafe ReadOnlySpan<byte> String(int index)
	{
		ReadOnlySpan<int> readOnlySpan = new ReadOnlySpan<int>(_base + H.StringOffsets.Offset, (int)H.StringOffsets.Count);
		int num = readOnlySpan[index];
		return new ReadOnlySpan<byte>(_base + H.StringData.Offset + num, readOnlySpan[index + 1] - num);
	}

	public uint IdAt(int i)
	{
		return Entries[i].Id;
	}

	public ReadOnlySpan<byte> StringAt(int i)
	{
		return String(Entries[i].String);
	}

	private int FindEntry(uint id)
	{
		ReadOnlySpan<StringPoolEntry> entries = Entries;
		int num = 0;
		int num2 = entries.Length - 1;
		while (num <= num2)
		{
			int num3 = num + num2 >>> 1;
			uint id2 = entries[num3].Id;
			if (id2 == id)
			{
				return num3;
			}
			if (id2 < id)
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

	public bool TryGetString(uint id, out ReadOnlySpan<byte> utf8)
	{
		utf8 = default;
		if (id == 0)
		{
			return false;
		}
		int num = FindEntry(id);
		if (num < 0)
		{
			return false;
		}
		utf8 = String(Entries[num].String);
		return true;
	}

	public bool TryGetId(ReadOnlySpan<char> s, out uint id)
	{
		id = 0u;
		if (s.IsEmpty)
		{
			return false;
		}
		ulong num = NameHash.Compute(s);
		ReadOnlySpan<StringPoolName> names = Names;
		int num2 = 0;
		int num3 = names.Length - 1;
		while (num2 <= num3)
		{
			int num4 = num2 + num3 >>> 1;
			if (names[num4].Hash < num)
			{
				num2 = num4 + 1;
			}
			else
			{
				num3 = num4 - 1;
			}
		}
		for (int i = num2; i < names.Length && names[i].Hash == num; i++)
		{
			ref readonly StringPoolEntry reference = ref Entries[names[i].Entry];
			if (NameHash.EqualsIgnoreCase(String(reference.String), s))
			{
				id = reference.Id;
				return true;
			}
		}
		return false;
	}

	public bool TryGetPrefab(uint prefabId, out AssetGuid guid, out ReadOnlySpan<byte> path, out bool pooled)
	{
		ReadOnlySpan<StringPoolPrefab> prefabs = Prefabs;
		int num = 0;
		int num2 = prefabs.Length - 1;
		while (num <= num2)
		{
			int num3 = num + num2 >>> 1;
			uint id = prefabs[num3].Id;
			if (id == prefabId)
			{
				guid = prefabs[num3].Guid;
				path = String(prefabs[num3].Path);
				pooled = (prefabs[num3].Flags & 1) != 0;
				return true;
			}
			if (id < prefabId)
			{
				num = num3 + 1;
			}
			else
			{
				num2 = num3 - 1;
			}
		}
		guid = default;
		path = default;
		pooled = false;
		return false;
	}
}
