using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct ClipHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public uint HeaderSize;

	public long TotalSize;

	public float Length;

	public float FrameRate;

	public int Frames;

	public int LoopTime;

	public int WrapMode;

	public int Legacy;

	public CookedSection Curves;

	public CookedSection Values;

	public CookedSection Events;

	public CookedSection Strings;

	public int NameOffset;

	public int NameLength;

	public CookedSection References;
}
