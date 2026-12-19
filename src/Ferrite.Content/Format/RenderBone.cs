using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RenderBone
{
	public Vector4 BindRow0;

	public Vector4 BindRow1;

	public Vector4 BindRow2;

	public Vector4 Sphere;
}
