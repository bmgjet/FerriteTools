using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct LodChainLevel
{
	public AssetId Mesh;

	public float Error;

	public uint Triangles;

	public ushort MaterialStart;

	public ushort MaterialCount;

	public byte Authored;

	public byte Generated;

	public LodChainLevelFlags Flags;

	public byte Reserved;
}
