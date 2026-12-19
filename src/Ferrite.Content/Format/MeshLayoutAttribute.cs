using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MeshLayoutAttribute(MeshAttribute attribute, MeshComponentFormat format, int dimension, int stream)
{
	public MeshAttribute Attribute = attribute;

	public MeshComponentFormat Format = format;

	public byte Dimension = (byte)dimension;

	public byte Stream = (byte)stream;

	public override readonly string ToString()
	{
		return $"{Attribute}:{Format}:{Dimension}:{Stream}";
	}
}
