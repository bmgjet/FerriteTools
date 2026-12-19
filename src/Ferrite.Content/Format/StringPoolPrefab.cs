using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct StringPoolPrefab
{
	public AssetGuid Guid;

	public uint Id;

	public int Path;

	public int Flags;

	public int Reserved;
}
