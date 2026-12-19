using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RenderStream
{
	public MeshAttribute Attribute;

	public MeshComponentFormat Format;

	public byte Dimension;

	public RenderStreamEncoding Encoding;

	public int Stride;

	public long Offset;

	public Vector4 DecodeOffset;

	public Vector4 DecodeScale;
}
