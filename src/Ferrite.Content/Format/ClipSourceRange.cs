using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct ClipSourceRange
{
	public const ulong Tag = 4992044754424319043uL;

	public ulong Magic;

	public double Start;

	public double End;
}
