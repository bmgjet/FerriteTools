using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct ClipEventReference
{
	public int Event;

	public int Type;

	public long FileId;

	public AssetGuid Guid;
}
