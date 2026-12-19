using System;

namespace Ferrite.Content.Format;

[Flags]
public enum GpuTextureFlags : uint
{
	None = 0u,
	Srgb = 1u,
	NormalMap = 2u,
	HasAlpha = 4u,
	AlphaIsTransparency = 8u,
	Streaming = 0x10u,
	NoMips = 0x20u,
	PreservedCoverage = 0x40u,
	SingleChannel = 0x80u,
	Cube = 0x100u,
	Volume = 0x200u
}
