using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Ferrite.Content.Format;
using Microsoft.Win32.SafeHandles;

namespace Ferrite.Content;

public static class BucketStore
{
	private struct RLimit
	{
		public ulong Current;

		public ulong Maximum;
	}

	public const string Extension = ".fblk";

	private static int s_openLimit;

	internal static int s_openNow;

	private const int MostOpen = 65536;

	public static int OpenLimit
	{
		get
		{
			int num = Volatile.Read(in s_openLimit);
			if (num <= 0)
			{
				return InitOpenLimit();
			}
			return num;
		}
		set
		{
			Volatile.Write(ref s_openLimit, Math.Max(value, 1));
		}
	}

	public static int OpenNow => Volatile.Read(in s_openNow);

	[AllowAllocations("Builds a path when a pack is opened")]
	public static string Of(string packPath)
	{
		return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(packPath)) ?? ".", "store");
	}

	[AllowAllocations("Builds a path when a bucket file is opened")]
	public static string KindFolder(CookedKind kind)
	{
		string text = CookedKindNames.Of(kind);
		if (text == null)
		{
			ushort num = (ushort)kind;
			text = num.ToString(CultureInfo.InvariantCulture);
		}
		return text;
	}

	[AllowAllocations("Builds a path when a bucket file is opened")]
	public static string FileName(uint bucket)
	{
		return bucket.ToString("D4", CultureInfo.InvariantCulture) + ".fblk";
	}

	[AllowAllocations("Builds a path")]
	public static string RelativePath(CookedKind kind, uint bucket)
	{
		return KindFolder(kind) + "/" + FileName(bucket);
	}

	[AllowAllocations("Builds a path when a bucket file is opened")]
	public static string PathOf(string store, CookedKind kind, uint bucket)
	{
		return Path.Combine(store, KindFolder(kind), FileName(bucket));
	}

	[AllowAllocations("Builds a path when a bucket file is opened")]
	public static string KeptPathOf(string path, ulong stamp)
	{
		return path + "." + stamp.ToString("x16", CultureInfo.InvariantCulture);
	}

	[AllowAllocations("Tools: a blob read into a managed array")]
	public static byte[] ReadOnce(string packPath, string store, in PackEntry e)
	{
		if (e.IsTombstone)
		{
			return null;
		}
		long num;
		string path;
		if (e.Embedded)
		{
			num = e.BlobOffset;
			path = packPath;
		}
		else if (e.InBucket)
		{
			string text = PathOf(Of(packPath), e.Kind, e.BlobFile);
			num = e.BlobOffset;
			path = text;
		}
		else
		{
			string text2 = BlobLoader.BlobPath(store ?? "", in e.Blob);
			num = 0L;
			path = text2;
		}
		if (!File.Exists(path))
		{
			return null;
		}
		using SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, FileOptions.None, 0L);
		if (num + e.BlobLength > RandomAccess.GetLength(handle))
		{
			return null;
		}
		byte[] array = new byte[e.BlobLength];
		int num2;
		for (int i = 0; i < array.Length; i += num2)
		{
			num2 = RandomAccess.Read(handle, array.AsSpan(i), num + i);
			if (num2 <= 0)
			{
				return null;
			}
		}
		return array;
	}

	public static bool IsStamped(SafeFileHandle file, long length, ulong stamp)
	{
		if (length < 16 || RandomAccess.GetLength(file) != length)
		{
			return false;
		}
		Span<byte> span = stackalloc byte[16];
		if (RandomAccess.Read(file, span, length - 16) != span.Length)
		{
			return false;
		}
		if (BinaryPrimitives.ReadUInt32LittleEndian(span) == 1414218310)
		{
			return BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(8)) == stamp;
		}
		return false;
	}

	[AllowAllocations("Checking a bucket file: start-up and tools")]
	public static bool IsStamped(string path, long length, ulong stamp)
	{
		try
		{
			using SafeFileHandle file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, FileOptions.None, 0L);
			return IsStamped(file, length, stamp);
		}
		catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is UnauthorizedAccessException)
		{
			return false;
		}
	}

	[AllowAllocations("Once, when the first bucket file opens")]
	private static int InitOpenLimit()
	{
		int value = DefaultOpenLimit();
		Interlocked.CompareExchange(ref s_openLimit, value, 0);
		return Volatile.Read(in s_openLimit);
	}

	[AllowAllocations("Once")]
	private static int DefaultOpenLimit()
	{
		if (int.TryParse(EnvironmentSwitches.Get("FERRITE_BUCKET_HANDLES"), out var result) && result > 0)
		{
			return result;
		}
		int result2 = 65536;
		if (!OperatingSystem.IsWindows())
		{
			try
			{
				if (getrlimit(OperatingSystem.IsMacOS() ? 8 : 7, out var limit) == 0 && limit.Current != 0 && limit.Current < long.MaxValue)
				{
					result2 = (int)Math.Clamp(limit.Current / 2, 64uL, 65536uL);
				}
			}
			catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
			{
			}
		}
		return result2;
	}

	[DllImport("libc")]
	private static extern int getrlimit(int resource, out RLimit limit);
}
