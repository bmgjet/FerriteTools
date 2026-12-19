using System;

namespace Ferrite.Content.Format;

[Flags]
public enum TextureFlags : uint
{
	None = 0u,
	Readable = 1u,
	Linear = 2u
}
