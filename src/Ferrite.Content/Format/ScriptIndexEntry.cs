using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct ScriptIndexEntry
{
	public AssetGuid Guid;

	public int Path;

	public int ExecutionOrder;

	public ScriptIndexFlags Flags;

	public int Target;
}
