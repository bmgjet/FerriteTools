using System;

namespace Ferrite.Content;

[Flags]
public enum StandardSurfaceFlags : uint
{
	None = 0u,
	Premultiplied = 1u,
	Fade = 2u,
	Detail = 4u,
	DetailLerp = 8u,
	Emission = 0x10u,
	DetailOnUv1 = 0x20u,
	OcclusionOnUv1 = 0x40u,
	EmissionOnUv1 = 0x80u,
	OwnBaseColor = 0x100u,
	OwnAlphaCutoff = 0x200u,
	OwnNormalScale = 0x400u,
	AlphaTested = 0x800u,
	Wind = 0x1000u,
	MeshDecal = 0x2000u,
	TerrainSurface = 0x4000u,
	Billboard = 0x8000u,
	Tint = 0x10000u,
	OwnBaseMap = 0x20000u
}
