using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct CookedRef
{
	public long FileId;

	public int Guid;

	public int Type;
}
