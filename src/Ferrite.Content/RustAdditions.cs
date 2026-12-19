using System;

namespace Ferrite.Content;

[Flags]
public enum RustAdditions : uint
{
	None = 0u,
	Anisotropic = 1u,
	Transmission = 2u,
	Subsurface = 4u,
	DetailSurface = 8u,
	DetailOcclusion = 0x10u,
	DetailBlendMask = 0x20u,
	DetailScroll = 0x40u,
	ParticleLayer = 0x80u,
	BiomeTint = 0x100u,
	Wetness = 0x200u,
	ShoreWetness = 0x400u,
	AlphaDither = 0x800u,
	EmissionBlink = 0x1000u,
	EmissionScroll = 0x2000u,
	EmissionMask = 0x4000u,
	EmissionOwnTiling = 0x8000u,
	EmissionFresnel = 0x10000u,
	EmissionFresnelInvert = 0x20000u,
	MainScroll = 0x40000u,
	ScrollEmissionOnly = 0x80000u,
	Refraction = 0x100000u,
	Relief = 0x200000u,
	LayerSpecular = 0x400000u,
	RefractionOffset = 0x800000u,
	RefractionFog = 0x1000000u,
	RefractionFrost = 0x2000000u,
	Colorize = 0x4000000u,
	Cliff = 0x8000000u,
	PositionUv = 0x10000000u,
	PaintLayer = 0x20000000u,
	PaintLayer2 = 0x40000000u,
	DiscoFloor = 0x80000000u,
	LayerBlock = ParticleLayer | EmissionBlink | EmissionScroll | EmissionOwnTiling | Refraction | Relief | RefractionOffset | RefractionFog | RefractionFrost | Colorize | Cliff | PositionUv | PaintLayer | DiscoFloor
}
