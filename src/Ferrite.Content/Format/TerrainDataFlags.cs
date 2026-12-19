using System;

namespace Ferrite.Content.Format;

[Flags]
public enum TerrainDataFlags : uint
{
	None = 0u,
	EnableHolesTextureCompression = 1u
}
