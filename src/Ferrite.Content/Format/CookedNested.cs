using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct CookedNested
{
	public long FileId;

	public AssetGuid Source;

	public int Parent;

	public int Root;
}
