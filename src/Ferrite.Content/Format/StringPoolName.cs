using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct StringPoolName
{
	public ulong Hash;

	public int Entry;

	public int Reserved;
}
