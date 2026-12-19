using System;

namespace Ferrite.Content.Format;

[Flags]
public enum CookedObjectFlags
{
	None = 0,
	GameObject = 1,
	Component = 2,
	Transform = 4,
	Unexpanded = 8,
	Stripped = 0x10,
	Hierarchy = 0x20,
	Root = 0x40,
	InstanceKindMask = 0x300
}
