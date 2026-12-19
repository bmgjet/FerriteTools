using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct TextureFormatHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public TextureFlags Flags;

	public uint HeaderSize;

	public long TotalSize;

	public int Width;

	public int Height;

	public int Format;

	public int MipCount;

	public byte WrapMode;

	public byte FilterMode;

	public TextureCompression Compression;

	public byte Reserved;

	public int AnisoLevel;

	public long PixelBytes;

	public CookedSection Data;

	public CookedSection Name;
}
