using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct LodChainHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public LodChainEntryFlags Flags;

	public uint HeaderSize;

	public long TotalSize;

	public Vector4 Sphere;

	public Vector4 Bounds;

	public CookedSection Levels;

	public CookedSection Materials;

	public CookedSection Definition;
}
