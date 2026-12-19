using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct PackEntry
{
	public AssetId Id;

	public ContentHash Blob;

	public ContentHash Key;

	public long BlobOffset;

	public long BlobLength;

	public CookedKind Kind;

	public PackEntryFlags Flags;

	public int Path;

	public uint BlobFile;

	public int Reserved1;

	public readonly bool IsTombstone => (Flags & PackEntryFlags.Tombstone) != 0;

	public readonly bool InBucket => BlobFile < 16777216;

	public readonly bool Embedded => BlobFile == 4294967294u;
}
