using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly struct GeneratedLodView
{
	private unsafe readonly byte* _base;

	private unsafe ref readonly GeneratedLodHeader H => ref *(GeneratedLodHeader*)_base;

	public unsafe bool IsValid => _base != null;

	private unsafe ReadOnlySpan<GeneratedLodEntry> Entries
	{
		get
		{
			if (_base != null)
			{
				return new ReadOnlySpan<GeneratedLodEntry>(_base + H.Entries.Offset, (int)H.Entries.Count);
			}
			return default;
		}
	}

	public unsafe ReadOnlySpan<byte> Bytes
	{
		get
		{
			if (_base != null)
			{
				return new ReadOnlySpan<byte>(_base, (int)H.TotalSize);
			}
			return default;
		}
	}

	public int Count => Entries.Length;

	private unsafe GeneratedLodView(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out GeneratedLodView view)
	{
		view = default;
		if (data == null || length < sizeof(GeneratedLodHeader))
		{
			return false;
		}
		ref GeneratedLodHeader reference = ref *(GeneratedLodHeader*)data;
		if (reference.Magic != 1111573318 || reference.Version != 1 || reference.Kind != CookedKind.GeneratedLods || reference.HeaderSize != sizeof(GeneratedLodHeader))
		{
			return false;
		}
		if (reference.TotalSize > length || !CookedAsset.InBounds(in reference.Entries, sizeof(GeneratedLodEntry), reference.TotalSize))
		{
			return false;
		}
		ReadOnlySpan<GeneratedLodEntry> readOnlySpan = new ReadOnlySpan<GeneratedLodEntry>(data + reference.Entries.Offset, (int)reference.Entries.Count);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			ref readonly GeneratedLodEntry reference2 = ref readOnlySpan[i];
			if (reference2.LevelCount < 1 || reference2.LevelCount >= 15)
			{
				return false;
			}
		}
		view = new GeneratedLodView(data);
		return true;
	}

	public ref readonly GeneratedLodEntry EntryAt(int i)
	{
		return ref Entries[i];
	}

	public int Find(in AssetId mesh)
	{
		ReadOnlySpan<GeneratedLodEntry> entries = Entries;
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
