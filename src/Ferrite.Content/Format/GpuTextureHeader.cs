using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct GpuTextureHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public GpuTextureFlags Flags;

	public uint HeaderSize;

	public long TotalSize;

	public AssetId Texture;

	public int Width;

	public int Height;

	public int MipCount;

	public GpuPixelFormat Format;

	public GpuSwizzle SwizzleR;

	public GpuSwizzle SwizzleG;

	public GpuSwizzle SwizzleB;

	public GpuSwizzle SwizzleA;

	public byte WrapU;

	public byte WrapV;

	public byte FilterMode;

	public int AnisoLevel;

	public float MipBias;

	public int StreamingPriority;

	public int TailMips;

	public int SourceWidth;

	public int SourceHeight;

	public int Layers;

	public CookedSection Mips;

	public CookedSection Data;

	public CookedSection Name;
}
