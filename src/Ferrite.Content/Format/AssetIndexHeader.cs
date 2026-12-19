using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct AssetIndexHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public uint Flags;

	public uint HeaderSize;

	public long TotalSize;

	public CookedSection Entries;

	public CookedSection Labels;

	public CookedSection StringOffsets;

	public CookedSection StringData;
}
