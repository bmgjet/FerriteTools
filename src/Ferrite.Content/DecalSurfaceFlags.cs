using System;

namespace Ferrite.Content;

[Flags]
public enum DecalSurfaceFlags : ushort
{
	None = 0,
	Albedo = 1,
	Normals = 2,
	Specular = 4,
	Emission = 8,
	AlphaMap = 0x10,
	BiomeTint = 0x20,
	VertexUv = 0x40
}
