using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct LodMeshEntry
{
	public AssetId Mesh;

	public int FirstSibling;

	public short SiblingCount;

	public sbyte Level;

	public byte Reserved;
}
