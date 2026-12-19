using System;
using System.IO;
using Ferrite.Content.Format;
using Microsoft.Win32.SafeHandles;

namespace Ferrite.Content;

public sealed class BlobSource
{
	private readonly BucketFiles _buckets;

	private readonly CookedKind _kind;

	private readonly uint _bucket;

	private readonly long _offset;

	private readonly string _path;

	public long Length { get; }

	internal BlobSource(BucketFiles buckets, CookedKind kind, uint bucket, long offset, long length)
	{
		_buckets = buckets;
		_kind = kind;
		_bucket = bucket;
		_offset = offset;
		Length = length;
	}

	internal BlobSource(string path, long length)
	{
		_path = path;
		Length = length;
	}

	[AllowAllocations("Opening a streamed blob: once per play")]
	public SafeFileHandle Open(out long start, out object lease)
	{
		start = 0L;
		lease = null;
		if (_path != null)
		{
			try
			{
				return (SafeFileHandle)(lease = File.OpenHandle(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, FileOptions.None, 0L));
			}
			catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is UnauthorizedAccessException)
			{
				return null;
			}
		}
		BucketFiles.OpenFile openFile;
		try
		{
			openFile = _buckets.Acquire(_kind, _bucket);
		}
		catch (Exception ex2) when (ex2 is ObjectDisposedException || ex2 is IOException || ex2 is UnauthorizedAccessException)
		{
			return null;
		}
		if (openFile == null)
		{
			return null;
		}
		start = _offset;
		lease = openFile;
		return openFile.Handle;
	}

	public void Close(object lease)
	{
		if (lease is SafeFileHandle safeFileHandle)
		{
			safeFileHandle.Dispose();
		}
		else if (lease is BucketFiles.OpenFile openFile)
		{
			openFile.Owner.Release(openFile);
		}
	}
}
