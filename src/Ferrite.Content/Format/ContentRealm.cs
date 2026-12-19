using System;

namespace Ferrite.Content.Format;

[Flags]
public enum ContentRealm : ushort
{
	None = 0,
	Server = 1,
	Client = 2,
	All = Server | Client
}
