using System;

namespace Ferrite.Content.Format;

[Flags]
public enum PackEntryFlags : ushort
{
	None = 0,
	Tombstone = 1,
	PathGuid = 2,
	GeneratedLevels = 4
}
