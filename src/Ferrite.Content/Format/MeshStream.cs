using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MeshStream
{
	public MeshAttribute Attribute;

	public MeshComponentFormat Format;

	public byte Dimension;

	public byte Reserved;

	public int Stride;

	public long Offset;
}
