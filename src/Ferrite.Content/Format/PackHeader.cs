using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct PackHeader
{
	public uint Magic;

	public ushort Version;

	public ContentRealm Realm;

	public PackFlags Flags;

	public uint HeaderSize;

	public long TotalSize;

	public long Generation;

	public CookedSection Entries;

	public CookedSection PathIndex;

	public CookedSection StringOffsets;

	public CookedSection StringData;

	public int CookerVersion;

	public int SourceRevision;

	public int Settings;

	public int Kinds;

	public long BlobsOffset;

	public long BlobsLength;

	public CookedSection BucketFiles;
}
