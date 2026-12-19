using System;

namespace Ferrite.Content.Format;

[Flags]
public enum LodChainEntryFlags : uint
{
	None = 0u,
	NoGeneratedLevels = 1u
}
