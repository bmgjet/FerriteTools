using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct CookedHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public uint Flags;

	public uint HeaderSize;

	public long TotalSize;

	public CookedSection Objects;

	public CookedSection Links;

	public CookedSection Values;

	public CookedSection Keys;

	public CookedSection StringOffsets;

	public CookedSection StringData;

	public CookedSection Refs;

	public CookedSection Guids;

	public CookedSection IdIndex;

	public int Roots;

	public int RootCount;

	public int Others;

	public int OtherCount;

	public CookedSection Nested;

	public CookedSection NestedOf;
}
