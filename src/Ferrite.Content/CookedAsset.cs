using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedAsset
{
	private unsafe readonly byte* _base;

	private unsafe ref readonly CookedHeader H => ref *(CookedHeader*)_base;

	public unsafe bool IsValid => _base != null;

	internal unsafe nint Address => (nint)_base;

	public bool HasNested => H.Version == 3;

	public unsafe ReadOnlySpan<CookedNested> Nested
	{
		get
		{
			if (!HasNested)
			{
				return default;
			}
			return new ReadOnlySpan<CookedNested>(_base + H.Nested.Offset, (int)H.Nested.Count);
		}
	}

	public CookedKind Kind => H.Kind;

	public long Size => H.TotalSize;

	public int ObjectCount => (int)H.Objects.Count;

	public unsafe ReadOnlySpan<CookedObject> Objects => new ReadOnlySpan<CookedObject>(_base + H.Objects.Offset, (int)H.Objects.Count);

	private unsafe ReadOnlySpan<int> Links => new ReadOnlySpan<int>(_base + H.Links.Offset, (int)H.Links.Count);

	public ReadOnlySpan<int> Roots => Links.Slice(H.Roots, H.RootCount);

	public ReadOnlySpan<int> Others => Links.Slice(H.Others, H.OtherCount);

	public unsafe ReadOnlySpan<CookedIdEntry> IdIndex => new ReadOnlySpan<CookedIdEntry>(_base + H.IdIndex.Offset, (int)H.IdIndex.Count);

	internal unsafe ReadOnlySpan<CookedValue> Values => new ReadOnlySpan<CookedValue>(_base + H.Values.Offset, (int)H.Values.Count);

	internal unsafe ReadOnlySpan<int> Keys => new ReadOnlySpan<int>(_base + H.Keys.Offset, (int)H.Keys.Count);

	public int ValueCount => (int)H.Values.Count;

	public int StringCount => (int)H.StringOffsets.Count - 1;

	public unsafe ReadOnlySpan<CookedRef> Refs => new ReadOnlySpan<CookedRef>(_base + H.Refs.Offset, (int)H.Refs.Count);

	public unsafe ReadOnlySpan<AssetGuid> Guids => new ReadOnlySpan<AssetGuid>(_base + H.Guids.Offset, (int)H.Guids.Count);

	private unsafe CookedAsset(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out CookedAsset asset)
	{
		asset = default;
		if (data == null || length < CookedFormat.HeaderSizeNoNested)
		{
			return false;
		}
		ref CookedHeader reference = ref *(CookedHeader*)data;
		if (reference.Magic != 1111573318 || reference.Flags != 0)
		{
			return false;
		}
		bool flag = reference.Version == 3 && reference.HeaderSize == sizeof(CookedHeader) && length >= sizeof(CookedHeader);
		if (!flag && (reference.Version != 2 || reference.HeaderSize != CookedFormat.HeaderSizeNoNested))
		{
			return false;
		}
		CookedKind kind = reference.Kind;
		bool flag2 = ((kind - 1 <= CookedKind.Scene || kind == CookedKind.Model) ? true : false);
		if (!flag2 || reference.TotalSize > length)
		{
			return false;
		}
		long totalSize = reference.TotalSize;
		if (!InBounds(in reference.Objects, sizeof(CookedObject), totalSize) || !InBounds(in reference.Links, 4, totalSize) || !InBounds(in reference.Values, sizeof(CookedValue), totalSize) || !InBounds(in reference.Keys, 4, totalSize) || !InBounds(in reference.StringOffsets, 4, totalSize) || !InBounds(in reference.StringData, 1, totalSize) || !InBounds(in reference.Refs, sizeof(CookedRef), totalSize) || !InBounds(in reference.Guids, sizeof(AssetGuid), totalSize) || !InBounds(in reference.IdIndex, sizeof(CookedIdEntry), totalSize))
		{
			return false;
		}
		if (reference.Keys.Count != reference.Values.Count || reference.IdIndex.Count != reference.Objects.Count || reference.StringOffsets.Count < 1)
		{
			return false;
		}
		if ((long)reference.Roots + (long)reference.RootCount > reference.Links.Count || (long)reference.Others + (long)reference.OtherCount > reference.Links.Count || reference.Roots < 0 || reference.Others < 0)
		{
			return false;
		}
		if (flag && (!InBounds(in reference.Nested, sizeof(CookedNested), totalSize) || !InBounds(in reference.NestedOf, 4, totalSize) || (reference.NestedOf.Count != 0L && reference.NestedOf.Count != reference.Objects.Count)))
		{
			return false;
		}
		asset = new CookedAsset(data);
		return true;
	}

	internal static bool InBounds(in CookedSection s, int elementSize, long size)
	{
		if (size >= 0 && s.Offset >= 0 && s.Count >= 0 && s.Count <= int.MaxValue && s.Offset % 8 == 0L)
		{
			return s.Offset <= size - s.Count * elementSize;
		}
		return false;
	}

	public unsafe int NestedOf(int obj)
	{
		if (!HasNested || H.NestedOf.Count == 0L)
		{
			return -1;
		}
		return new ReadOnlySpan<int>(_base + H.NestedOf.Offset, (int)H.NestedOf.Count)[obj];
	}

	public ref readonly CookedObject Object(int index)
	{
		return ref Objects[index];
	}

	public ReadOnlySpan<int> ComponentsOf(int obj)
	{
		ref readonly CookedObject reference = ref Object(obj);
		return Links.Slice(reference.Components, reference.ComponentCount);
	}

	public ReadOnlySpan<int> ChildrenOf(int obj)
	{
		ref readonly CookedObject reference = ref Object(obj);
		return Links.Slice(reference.Children, reference.ChildCount);
	}

	public bool TryFindObject(long fileId, out int index)
	{
		return TryFindObject(IdIndex, fileId, out index);
	}

	public static bool TryFindObject(ReadOnlySpan<CookedIdEntry> ids, long fileId, out int index)
	{
		int num = 0;
		int num2 = ids.Length - 1;
		while (num <= num2)
		{
			int num3 = num + num2 >>> 1;
			long fileId2 = ids[num3].FileId;
			if (fileId2 == fileId)
			{
				index = ids[num3].Object;
				return true;
			}
			if (fileId2 < fileId)
			{
				num = num3 + 1;
			}
			else
			{
				num2 = num3 - 1;
			}
		}
		index = -1;
		return false;
	}

	public ReadOnlySpan<byte> TypeNameOf(int obj)
	{
		return String(Object(obj).TypeName);
	}

	public CookedBlock FieldsOf(int obj)
	{
		ref readonly CookedObject reference = ref Object(obj);
		return new CookedBlock(this, reference.Fields, reference.FieldCount, isMap: true);
	}

	public bool TryGetScript(int obj, out AssetGuid script)
	{
		int script2 = Object(obj).Script;
		if (script2 < 0)
		{
			script = default;
			return false;
		}
		script = Guids[script2];
		return true;
	}

	public CookedValueRef Value(int index)
	{
		return new CookedValueRef(this, index);
	}

	internal CookedBlock Block(int first, int count, bool isMap)
	{
		if (first < 0 || count < 0 || (long)first + (long)count > ValueCount)
		{
			throw new ArgumentOutOfRangeException("first");
		}
		return new CookedBlock(this, first, count, isMap);
	}

	public unsafe ReadOnlySpan<byte> String(int index)
	{
		ReadOnlySpan<int> readOnlySpan = new ReadOnlySpan<int>(_base + H.StringOffsets.Offset, (int)H.StringOffsets.Count);
		int num = readOnlySpan[index];
		return new ReadOnlySpan<byte>(_base + H.StringData.Offset + num, readOnlySpan[index + 1] - num);
	}
}
