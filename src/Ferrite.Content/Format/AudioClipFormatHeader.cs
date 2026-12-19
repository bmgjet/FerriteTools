using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct AudioClipFormatHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public AudioClipFlags Flags;

	public uint HeaderSize;

	public long TotalSize;

	public long Frames;

	public int Channels;

	public int Frequency;

	public AudioClipEncoding Encoding;

	public AudioClipLoadKind LoadType;

	public byte CompressionFormat;

	public byte Reserved;

	public float Quality;

	public int SourceChannels;

	public int SourceFrequency;

	public CookedSection Data;

	public CookedSection Name;
}
