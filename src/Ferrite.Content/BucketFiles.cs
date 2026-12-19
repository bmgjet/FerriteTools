using System;
using System.IO;
using System.Threading;
using Ferrite.Content.Format;
using Microsoft.Win32.SafeHandles;

namespace Ferrite.Content;

internal sealed class BucketFiles : IDisposable
{
	internal sealed class OpenFile
	{
		public BucketFiles Owner;

		public SafeFileHandle Handle;

		public long Length;

		public int Users;

		public bool Retired;
	}

	private const int KindSlots = 64;

	private readonly string _store;

	private readonly int[] _first = new int[64];

	private readonly int[] _count = new int[64];

	private readonly OpenFile[] _files;

	private readonly long[] _lengths;

	private readonly ulong[] _stamps;

	private readonly int[] _prev;

	private readonly int[] _next;

	private int _head = -1;

	private int _tail = -1;

	private int _open;

	private bool _disposed;

	private readonly Lock _lock = new Lock();

	public long Opens;

	public long Evictions;

	public long Refused;

	public int OpenCount => Volatile.Read(in _open);

	public string Store => _store;

	[AllowAllocations("Once per pack, on its first bucket read")]
	public BucketFiles(string store, ReadOnlySpan<PackEntry> entries, ReadOnlySpan<PackBucketFile> table)
	{
		_store = store;
		Span<uint> span = stackalloc uint[64];
		span.Clear();
		ReadOnlySpan<PackEntry> readOnlySpan = entries;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			ref readonly PackEntry reference = ref readOnlySpan[i];
			if (reference.InBucket && reference.Kind < (CookedKind)64 && reference.BlobFile + 1 > span[(int)reference.Kind])
			{
				span[(int)reference.Kind] = reference.BlobFile + 1;
			}
		}
		int num = 0;
		for (int j = 0; j < 64; j++)
		{
			_first[j] = num;
			_count[j] = (int)span[j];
			num += (int)span[j];
		}
		_files = new OpenFile[num];
		_lengths = new long[num];
		_stamps = new ulong[num];
		_prev = new int[num];
		_next = new int[num];
		Array.Fill(_lengths, -1L);
		ReadOnlySpan<PackBucketFile> readOnlySpan2 = table;
		for (int i = 0; i < readOnlySpan2.Length; i++)
		{
			ref readonly PackBucketFile reference2 = ref readOnlySpan2[i];
			if (reference2.Kind < (CookedKind)64 && reference2.Bucket < (uint)_count[(uint)reference2.Kind])
			{
				_lengths[_first[(uint)reference2.Kind] + (int)reference2.Bucket] = reference2.Length;
				_stamps[_first[(uint)reference2.Kind] + (int)reference2.Bucket] = reference2.Stamp;
			}
		}
	}

	public bool TryRead(CookedKind kind, uint bucket, long offset, Span<byte> into)
	{
		OpenFile openFile = Acquire(kind, bucket);
		if (openFile == null)
		{
			return false;
		}
		try
		{
			if (offset < 0 || offset + into.Length > openFile.Length - 16)
			{
				throw new EndOfStreamException($"{BucketStore.PathOf(_store, kind, bucket)} is {openFile.Length} bytes, and the pack has a blob at {offset} of {into.Length}");
			}
			int num2;
			for (long num = 0L; num < into.Length; num += num2)
			{
				num2 = RandomAccess.Read(openFile.Handle, into.Slice((int)num), offset + num);
				if (num2 <= 0)
				{
					throw new EndOfStreamException(BucketStore.PathOf(_store, kind, bucket) + " ended early");
				}
			}
			return true;
		}
		finally
		{
			Release(openFile);
		}
	}

	public long? LengthOf(CookedKind kind, uint bucket)
	{
		OpenFile openFile = Acquire(kind, bucket);
		if (openFile == null)
		{
			return null;
		}
		long length = openFile.Length;
		Release(openFile);
		return length;
	}

	private int SlotOf(CookedKind kind, uint bucket)
	{
		if (kind >= (CookedKind)64 || bucket >= (uint)_count[(uint)kind])
		{
			throw new ArgumentOutOfRangeException("bucket", $"bucket {bucket} of {kind} isn't one the pack names");
		}
		return _first[(uint)kind] + (int)bucket;
	}

	internal OpenFile Acquire(CookedKind kind, uint bucket)
	{
		int num = SlotOf(kind, bucket);
		using (_lock.EnterScope())
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
			OpenFile openFile = _files[num];
			if (openFile != null)
			{
				MoveToFront(num);
				openFile.Users++;
				return openFile;
			}
		}
		return Open(num, kind, bucket);
	}

	internal void Release(OpenFile file)
	{
		using (_lock.EnterScope())
		{
			if (--file.Users == 0 && file.Retired)
			{
				file.Handle.Dispose();
			}
		}
	}

	[AllowAllocations("Opening a bucket file: its first read, or after the limit closed it")]
	private OpenFile Open(int slot, CookedKind kind, uint bucket)
	{
		long num = _lengths[slot];
		if (num < 16)
		{
			return null;
		}
		string path = BucketStore.PathOf(_store, kind, bucket);
		SafeFileHandle safeFileHandle = OpenStamped(path, num, _stamps[slot]);
		if (safeFileHandle == null)
		{
			safeFileHandle = OpenStamped(BucketStore.KeptPathOf(path, _stamps[slot]), num, _stamps[slot]);
		}
		if (safeFileHandle == null)
		{
			Interlocked.Increment(ref Refused);
			return null;
		}
		using (_lock.EnterScope())
		{
			if (_disposed)
			{
				safeFileHandle.Dispose();
				ObjectDisposedException.ThrowIf(condition: true, this);
			}
			OpenFile openFile = _files[slot];
			if (openFile != null)
			{
				safeFileHandle.Dispose();
				MoveToFront(slot);
			}
			else
			{
				OpenFile[] files = _files;
				OpenFile openFile2 = new OpenFile
				{
					Owner = this,
					Handle = safeFileHandle,
					Length = num
				};
				openFile = openFile2;
				files[slot] = openFile2;
				PushFront(slot);
				_open++;
				Interlocked.Increment(ref BucketStore.s_openNow);
				Opens++;
				while ((_open > BucketStore.OpenLimit || BucketStore.OpenNow > BucketStore.OpenLimit) && _tail >= 0 && _tail != slot)
				{
					Evict(_tail);
				}
			}
			openFile.Users++;
			return openFile;
		}
	}

	[AllowAllocations("Opening a bucket file: its first read, or after the limit closed it")]
	private static SafeFileHandle OpenStamped(string path, long length, ulong stamp)
	{
		SafeFileHandle safeFileHandle;
		try
		{
			safeFileHandle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, FileOptions.None, 0L);
		}
		catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
		{
			return null;
		}
		if (BucketStore.IsStamped(safeFileHandle, length, stamp))
		{
			return HighDescriptor.Raise(safeFileHandle);
		}
		safeFileHandle.Dispose();
		return null;
	}

	private void Evict(int slot)
	{
		Unlink(slot);
		Retire(_files[slot]);
		_files[slot] = null;
		_open--;
		Interlocked.Decrement(ref BucketStore.s_openNow);
		Evictions++;
	}

	private static void Retire(OpenFile file)
	{
		file.Retired = true;
		if (file.Users == 0)
		{
			file.Handle.Dispose();
		}
	}

	private void PushFront(int slot)
	{
		_prev[slot] = -1;
		_next[slot] = _head;
		if (_head >= 0)
		{
			_prev[_head] = slot;
		}
		_head = slot;
		if (_tail < 0)
		{
			_tail = slot;
		}
	}

	private void Unlink(int slot)
	{
		int num = _prev[slot];
		int num2 = _next[slot];
		if (num >= 0)
		{
			_next[num] = num2;
		}
		else
		{
			_head = num2;
		}
		if (num2 >= 0)
		{
			_prev[num2] = num;
		}
		else
		{
			_tail = num;
		}
	}

	private void MoveToFront(int slot)
	{
		if (_head != slot)
		{
			Unlink(slot);
			PushFront(slot);
		}
	}

	public void Dispose()
	{
		using (_lock.EnterScope())
		{
			if (_disposed)
			{
				return;
			}
			_disposed = true;
			for (int i = 0; i < _files.Length; i++)
			{
				OpenFile openFile = _files[i];
				if (openFile != null)
				{
					Retire(openFile);
				}
				_files[i] = null;
			}
			Interlocked.Add(ref BucketStore.s_openNow, -_open);
			_open = 0;
			_head = (_tail = -1);
		}
	}
}
