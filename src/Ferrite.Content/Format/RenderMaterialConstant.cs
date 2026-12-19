using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RenderMaterialConstant
{
	public int Name;

	public MaterialConstantKind Kind;

	public byte Reserved0;

	public ushort Reserved1;

	public Vector4 Value;
}
