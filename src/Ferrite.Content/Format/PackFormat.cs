namespace Ferrite.Content.Format;

public static class PackFormat
{
	public const uint Magic = 1262571590u;

	public const ushort Version = 6;

	public const uint ExtensionMagic = 1415073862u;

	public const int BlobAlignment = 64;

	public const uint OwnFile = uint.MaxValue;

	public const uint ThisPack = 4294967294u;

	public const uint MaxBuckets = 16777216u;

	public const long BigBlob = 1048576L;

	public const int BucketAlignment = 16;

	public const int BucketTrailerSize = 16;

	public const uint BucketMagic = 1414218310u;

	public static bool Reads(ushort version)
	{
		return version == 6;
	}
}
