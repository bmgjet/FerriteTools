using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct StringPoolEntry
{
	public uint Id;

	public int String;
}
