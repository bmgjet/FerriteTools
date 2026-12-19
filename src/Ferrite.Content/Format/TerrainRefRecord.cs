using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct TerrainRefRecord
{
	public AssetGuid Guid;

	public long FileId;
}
