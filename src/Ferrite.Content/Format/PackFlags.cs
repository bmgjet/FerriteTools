using System;

namespace Ferrite.Content.Format;

[Flags]
public enum PackFlags : uint
{
	None = 0u,
	Overlay = 1u,
	EmbeddedBlobs = 2u,
	Extensions = 4u,
	GeneratedLods = 8u,
	LodChains = 0x10u
}
