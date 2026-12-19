using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct MeshSummaryHeader
{
	public uint Magic;

	public ushort Version;

	public ushort Reserved;

	public uint HeaderSize;

	public long TotalSize;

	public CookedSection Entries;
}
