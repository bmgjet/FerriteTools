using System;

namespace Ferrite.Content.Format;

[Flags]
public enum ClipCurveFlags : ushort
{
	None = 0,
	Reference = 1,
	Keys = 2
}
