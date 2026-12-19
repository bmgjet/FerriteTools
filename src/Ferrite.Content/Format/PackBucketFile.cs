using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct PackBucketFile
{
	public CookedKind Kind;

	public ushort Reserved;

	public uint Bucket;

	public long Length;

	public ulong Stamp;
}
