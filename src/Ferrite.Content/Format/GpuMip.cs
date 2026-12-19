using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct GpuMip
{
	public int Width;

	public int Height;

	public long Offset;

	public long Size;
}
