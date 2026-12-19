using System;

namespace Ferrite.Content;

[Flags]
public enum OtherSurfaceFlags : ushort
{
	None = 0,
	Hidden = 1,
	BlendLayers = 2,
	TerrainLayer = 4,
	Reduced = 8,
	Flare = 0x10,
	Screen = 0x20,
	Pixelate = 0x40,
	SdfText = 0x80,
	Critter = 0x100,
	Wire = 0x200,
	Fur = 0x800,
	TerrainMaps = 0x1000,
	Neon = 0x2000,
	Carving = 0x4000,
	WaterMask = 0x400
}
