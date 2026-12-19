using System;

namespace Ferrite.Content.Format;

[Flags]
public enum RenderMaterialFlags : uint
{
	None = 0u,
	ClosedShader = 1u,
	AlphaTest = 2u,
	Transparent = 4u,
	Unlit = 8u,
	DoubleSided = 0x10u,
	QueueFromRule = 0x20u,
	QueueAssumed = 0x40u,
	Instancing = 0x80u,
	Variant = 0x100u,
	ModeDecided = 0x200u,
	RuleClips = 0x400u,
	CullFromRule = 0x800u,
	RuleBlends = 0x1000u,
	MapsFromRule = 0x2000u,
	ParentMissing = 0x4000u,
	ParentCycle = 0x8000u,
	AddsLight = 0x10000u
}
