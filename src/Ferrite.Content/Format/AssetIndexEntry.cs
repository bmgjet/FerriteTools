using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct AssetIndexEntry
{
	public AssetGuid Guid;

	public AssetGuid MainScript;

	public int LabelStart;

	public int LabelCount;

	public int MainType;

	public CookedKind Kind;

	public ushort Reserved;
}
