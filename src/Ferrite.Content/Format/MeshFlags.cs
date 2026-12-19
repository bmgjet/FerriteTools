using System;

namespace Ferrite.Content.Format;

[Flags]
public enum MeshFlags : uint
{
	None = 0u,
	Index32 = 1u,
	Readable = 2u,
	ServerProfile = 4u
}
