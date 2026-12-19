using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct CookedIdEntry
{
	public long FileId;

	public int Object;

	public int Reserved;
}
