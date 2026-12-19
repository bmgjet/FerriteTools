using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Ferrite.Content;

internal static class BlobLoader
{
	[AllowAllocations("loading a blob: when an asset is first used or swapped in, not per frame")]
	public unsafe static byte* ReadFile(string path, out long length)
	{
		using SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, FileOptions.None, 0L);
		length = RandomAccess.GetLength(handle);
		byte* ptr = (byte*)NativeMemory.AlignedAlloc((nuint)Math.Max(length, 1L), 16u);
		long num = 0L;
		try
		{
			int num2;
			for (; num < length; num += num2)
			{
				num2 = RandomAccess.Read(handle, new Span<byte>(ptr + num, (int)Math.Min(length - num, 1073741824L)), num);
				if (num2 <= 0)
				{
					throw new EndOfStreamException(path + ": file ended early");
				}
			}
		}
		catch
		{
			NativeMemory.AlignedFree(ptr);
			throw;
		}
		return ptr;
	}

	[AllowAllocations("loading a blob: when an asset is first used or swapped in, not per frame")]
	public unsafe static byte* TryReadFile(string path, out long length)
	{
		try
		{
			return ReadFile(path, out length);
		}
		catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
		{
			length = 0L;
			return null;
		}
	}

	[AllowAllocations("loading part of a blob: when an asset is first used, not per frame")]
	public unsafe static byte* TryReadFilePrefix(string path, long most, out long length, out long fileLength)
	{
		length = 0L;
		fileLength = 0L;
		SafeFileHandle safeFileHandle;
		try
		{
			safeFileHandle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, FileOptions.None, 0L);
		}
		catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
		{
			return null;
		}
		using (safeFileHandle)
		{
			fileLength = RandomAccess.GetLength(safeFileHandle);
			long num = Math.Clamp(most, 0L, fileLength);
			byte* ptr = (byte*)NativeMemory.AlignedAlloc((nuint)Math.Max(num, 1L), 16u);
			long num2 = 0L;
			try
			{
				int num3;
				for (; num2 < num; num2 += num3)
				{
					num3 = RandomAccess.Read(safeFileHandle, new Span<byte>(ptr + num2, (int)Math.Min(num - num2, 1073741824L)), num2);
					if (num3 <= 0)
					{
						throw new EndOfStreamException(path + ": file ended early");
					}
				}
			}
			catch
			{
				NativeMemory.AlignedFree(ptr);
				throw;
			}
			length = num;
			return ptr;
		}
	}

	[AllowAllocations("builds a path when a blob is loaded")]
	public static string BlobPath(string store, in ContentHash hash)
	{
		string text = hash.ToString();
		return Path.Combine(store, "blobs", text.Substring(0, 2), text);
	}
}
