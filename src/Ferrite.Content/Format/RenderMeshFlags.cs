using System;

namespace Ferrite.Content.Format;

[Flags]
public enum RenderMeshFlags : uint
{
	None = 0u,
	Index32 = 1u,
	Skinned = 2u,
	SkinWeights = 4u,
	SharedVertices = 8u
}
