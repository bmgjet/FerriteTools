using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct PrefabAttributeHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public uint Flags;

	public uint HeaderSize;

	public long TotalSize;

	public CookedSection Prefabs;

	public CookedSection Objects;

	public CookedSection Assets;
}
