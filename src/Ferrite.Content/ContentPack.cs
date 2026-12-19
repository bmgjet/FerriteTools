using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Ferrite.Content.Format;
using Microsoft.Win32.SafeHandles;

namespace Ferrite.Content;

public sealed class ContentPack : IDisposable
{
	private readonly MemoryMappedFile _file;

	private readonly MemoryMappedViewAccessor _view;

	private unsafe byte* _base;

	private readonly long _length;

	private readonly bool _native;

	private BucketFiles _buckets;

	private const string OtherVersionKey = "Ferrite.Content.PackVersion";

	private GeneratedLodView _generatedLods;

	private bool _generatedLodsRead;

	private MeshSummaryView _meshSummaries;

	private bool _meshSummariesRead;

	public string Path { get; }

	public long Length => _length;

	public string BucketFolder { get; }

	public unsafe ReadOnlySpan<PackExtension> ExtensionTable
	{
		get
		{
			ref readonly PackHeader header = ref Header;
			if ((header.Flags & PackFlags.Extensions) == 0)
			{
				return default;
			}
			long totalSize = header.TotalSize;
			if (totalSize < header.HeaderSize + sizeof(PackTrailer) || totalSize > _length)
			{
				throw ExtensionsOutOfBounds();
			}
			PackTrailer packTrailer = *((PackTrailer*)(_base + totalSize) - 1);
			if (packTrailer.Magic != 1415073862 || packTrailer.Count < 0 || packTrailer.Table < header.HeaderSize || packTrailer.Table > totalSize - sizeof(PackTrailer) - (long)packTrailer.Count * (long)sizeof(PackExtension))
			{
				throw ExtensionsOutOfBounds();
			}
			ReadOnlySpan<PackExtension> readOnlySpan = new ReadOnlySpan<PackExtension>(_base + packTrailer.Table, packTrailer.Count);
			ReadOnlySpan<PackExtension> readOnlySpan2 = readOnlySpan;
			for (int i = 0; i < readOnlySpan2.Length; i++)
			{
				ref readonly PackExtension reference = ref readOnlySpan2[i];
				if (reference.Offset < header.HeaderSize || reference.Length < 0 || reference.Length > int.MaxValue || reference.Offset > packTrailer.Table - reference.Length)
				{
					throw ExtensionsOutOfBounds();
				}
			}
			return readOnlySpan;
		}
	}

	public GeneratedLodView GeneratedLods
	{
		get
		{
			if (!_generatedLodsRead)
			{
				ReadGeneratedLods();
			}
			return _generatedLods;
		}
	}

	public MeshSummaryView MeshSummaries
	{
		get
		{
			if (!_meshSummariesRead)
			{
				ReadMeshSummaries();
			}
			return _meshSummaries;
		}
	}

	public unsafe ref readonly PackHeader Header => ref *(PackHeader*)_base;

	public ReadOnlySpan<byte> CookSection => Extension(1397441350u);

	public ContentRealm Realm => Header.Realm;

	public PackFlags Flags => Header.Flags;

	public bool IsOverlay => (Header.Flags & PackFlags.Overlay) != 0;

	public long Generation => Header.Generation;

	public unsafe ReadOnlySpan<PackEntry> Entries => new ReadOnlySpan<PackEntry>(_base + Header.Entries.Offset, (int)Header.Entries.Count);

	private unsafe ReadOnlySpan<PackPathEntry> PathIndex => new ReadOnlySpan<PackPathEntry>(_base + Header.PathIndex.Offset, (int)Header.PathIndex.Count);

	public unsafe ReadOnlySpan<PackBucketFile> BucketFileTable => new ReadOnlySpan<PackBucketFile>(_base + Header.BucketFiles.Offset, (int)Header.BucketFiles.Count);

	public int EntryCount => (int)Header.Entries.Count;

	internal BucketFiles Buckets => Volatile.Read(in _buckets) ?? MakeBuckets();

	public (int Open, long Opened, long Closed) BucketFileCounts
	{
		get
		{
			BucketFiles buckets = _buckets;
			if (buckets == null)
			{
				return default;
			}
			return (Open: buckets.OpenCount, Opened: buckets.Opens, Closed: buckets.Evictions);
		}
	}

	private unsafe ContentPack(string path, byte* data, long length, MemoryMappedFile file, MemoryMappedViewAccessor view, bool native)
	{
		Path = path;
		BucketFolder = BucketStore.Of(path);
		_base = data;
		_length = length;
		_file = file;
		_view = view;
		_native = native;
	}

	[AllowAllocations("opening a pack: load time, or an overlay reload when content changed")]
	public unsafe static ContentPack Open(string path, bool map)
	{
		if (map)
		{
			using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.None))
			{
				long length = fileStream.Length;
				if (length < sizeof(PackHeader))
				{
					throw new InvalidDataException(path + ": not a pack");
				}
				MemoryMappedFile memoryMappedFile = MemoryMappedFile.CreateFromFile(fileStream, null, 0L, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: false);
				MemoryMappedViewAccessor memoryMappedViewAccessor = memoryMappedFile.CreateViewAccessor(0L, 0L, MemoryMappedFileAccess.Read);
				byte* pointer = null;
				memoryMappedViewAccessor.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
				pointer += memoryMappedViewAccessor.PointerOffset;
				ContentPack contentPack = new ContentPack(path, pointer, length, memoryMappedFile, memoryMappedViewAccessor, native: false);
				try
				{
					contentPack.Validate();
				}
				catch
				{
					contentPack.Dispose();
					throw;
				}
				return contentPack;
			}
		}
		byte* data = BlobLoader.ReadFile(path, out var length2);
		ContentPack contentPack2 = new ContentPack(path, data, length2, null, null, native: true);
		try
		{
			contentPack2.Validate();
			return contentPack2;
		}
		catch
		{
			contentPack2.Dispose();
			throw;
		}
	}

	public static ushort? OtherVersion(InvalidDataException e)
	{
		object obj = e.Data["Ferrite.Content.PackVersion"];
		if (!(obj is ushort))
		{
			return null;
		}
		return (ushort)obj;
	}

	[AllowAllocations("opening a pack of another version: an error")]
	private InvalidDataException OtherVersionError(ushort version)
	{
		InvalidDataException ex = new InvalidDataException($"{Path}: a version {version} pack, and this build reads version {6}: cook it again");
		ex.Data["Ferrite.Content.PackVersion"] = version;
		return ex;
	}

	private unsafe void Validate()
	{
		ref readonly PackHeader header = ref Header;
		if (header.Magic == 1262571590 && !PackFormat.Reads(header.Version))
		{
			throw OtherVersionError(header.Version);
		}
		if (header.Magic != 1262571590 || header.HeaderSize < sizeof(PackHeader) || header.HeaderSize > _length || header.TotalSize > _length)
		{
			throw new InvalidDataException($"{Path}: not a version {6} pack");
		}
		if (!CookedAsset.InBounds(in header.Entries, sizeof(PackEntry), _length) || !CookedAsset.InBounds(in header.PathIndex, sizeof(PackPathEntry), _length) || !CookedAsset.InBounds(in header.StringOffsets, 4, _length) || !CookedAsset.InBounds(in header.StringData, 1, _length) || header.StringOffsets.Count < 1 || !CookedAsset.InBounds(in header.BucketFiles, sizeof(PackBucketFile), _length))
		{
			throw new InvalidDataException(Path + ": sections out of bounds");
		}
		if (header.BlobsOffset < 0 || header.BlobsLength < 0 || header.BlobsOffset + header.BlobsLength > _length)
		{
			throw new InvalidDataException(Path + ": embedded blobs out of bounds");
		}
		ValidateKinds();
	}

	[AllowAllocations("a tool reading a pack's extensions: an error")]
	private InvalidDataException ExtensionsOutOfBounds()
	{
		return new InvalidDataException(Path + ": its extensions are out of bounds");
	}

	public unsafe ReadOnlySpan<byte> Extension(uint tag)
	{
		ReadOnlySpan<PackExtension> extensionTable = ExtensionTable;
		for (int i = 0; i < extensionTable.Length; i++)
		{
			ref readonly PackExtension reference = ref extensionTable[i];
			if (reference.Tag == tag)
			{
				return new ReadOnlySpan<byte>(_base + reference.Offset, (int)reference.Length);
			}
		}
		return default;
	}

	[AllowAllocations("once a pack whose extensions don't read: it says so")]
	private unsafe void ReadGeneratedLods()
	{
		_generatedLodsRead = true;
		ReadOnlySpan<byte> readOnlySpan = default;
		try
		{
			readOnlySpan = Extension(843859782u);
		}
		catch (InvalidDataException ex)
		{
			Console.Error.WriteLine($"Ferrite.Content: {Path}: its generated levels' numbers don't read ({ex.Message}): its meshes draw without generated levels");
		}
		fixed (byte* data = readOnlySpan)
		{
			if (!GeneratedLodView.TryOpen(data, readOnlySpan.Length, out _generatedLods) && !readOnlySpan.IsEmpty)
			{
				Console.Error.WriteLine("Ferrite.Content: " + Path + ": its generated levels' numbers aren't a table this build reads: its meshes draw without generated levels");
			}
		}
	}

	[AllowAllocations("once a pack whose extensions don't read: it says so")]
	private unsafe void ReadMeshSummaries()
	{
		_meshSummariesRead = true;
		ReadOnlySpan<byte> readOnlySpan = default;
		try
		{
			readOnlySpan = Extension(827542854u);
		}
		catch (InvalidDataException ex)
		{
			Console.Error.WriteLine($"Ferrite.Content: {Path}: its mesh summaries don't read ({ex.Message}): its meshes read their blobs for their bounds");
		}
		fixed (byte* data = readOnlySpan)
		{
			if (!MeshSummaryView.TryOpen(data, readOnlySpan.Length, out _meshSummaries) && !readOnlySpan.IsEmpty)
			{
				Console.Error.WriteLine("Ferrite.Content: " + Path + ": its mesh summaries aren't a table this build reads: its meshes read their blobs for their bounds");
			}
		}
	}

	public unsafe ReadOnlySpan<byte> ExtensionBytes(in PackExtension e)
	{
		return new ReadOnlySpan<byte>(_base + e.Offset, (int)e.Length);
	}

	[AllowAllocations("opening a pack: load time")]
	private void ValidateKinds()
	{
		ref readonly PackHeader header = ref Header;
		if (header.Kinds != 0)
		{
			if (header.Kinds < 0 || header.Kinds >= header.StringOffsets.Count - 1)
			{
				throw new InvalidDataException(Path + ": its kind table is out of bounds");
			}
			string text;
			try
			{
				text = PackKinds.Conflicts(String(header.Kinds));
			}
			catch (FormatException ex)
			{
				throw new InvalidDataException(Path + ": its kind table isn't one (" + ex.Message + ")");
			}
			if (text.Length > 0)
			{
				throw new InvalidDataException($"{Path}: cooked with other numbers for its content kinds than this build's ({text}), so its entries would be read as other kinds: {"cook it again with this build's ferrite-cook (docs/content/cook-and-packs.md, \"Kind numbers\")"}");
			}
			return;
		}
		ReadOnlySpan<PackEntry> entries = Entries;
		int num = PackKinds.FindMisnumbered(entries);
		if (num < 0)
		{
			return;
		}
		ref readonly PackEntry reference = ref entries[num];
		throw new InvalidDataException($"{Path}: entry {reference.Id} ({Encoding.UTF8.GetString(PathOf(num))}) has kind {(ushort)reference.Kind}, {reference.Kind} to this build, which only {PackKinds.ReservedIdOf(reference.Kind)} has: the pack was cooked with other numbers for its content kinds, and has no kind table to say so (cooked before 12 November): {"cook it again with this build's ferrite-cook (docs/content/cook-and-packs.md, \"Kind numbers\")"}");
	}

	public bool TryGetBucketStamp(CookedKind kind, uint bucket, out long length, out ulong stamp)
	{
		ReadOnlySpan<PackBucketFile> bucketFileTable = BucketFileTable;
		int num = 0;
		int num2 = bucketFileTable.Length - 1;
		while (num <= num2)
		{
			int num3 = num + num2 >>> 1;
			int num4;
			if (bucketFileTable[num3].Kind == kind)
			{
				num4 = bucketFileTable[num3].Bucket.CompareTo(bucket);
			}
			else
			{
				ushort kind2 = (ushort)bucketFileTable[num3].Kind;
				num4 = kind2.CompareTo((ushort)kind);
			}
			int num5 = num4;
			if (num5 == 0)
			{
				length = bucketFileTable[num3].Length;
				stamp = bucketFileTable[num3].Stamp;
				return true;
			}
			if (num5 < 0)
			{
				num = num3 + 1;
			}
			else
			{
				num2 = num3 - 1;
			}
		}
		length = 0L;
		stamp = 0uL;
		return false;
	}

	public unsafe ReadOnlySpan<byte> String(int index)
	{
		if (index < 0)
		{
			return default;
		}
		ReadOnlySpan<int> readOnlySpan = new ReadOnlySpan<int>(_base + Header.StringOffsets.Offset, (int)Header.StringOffsets.Count);
		int num = readOnlySpan[index];
		return new ReadOnlySpan<byte>(_base + Header.StringData.Offset + num, readOnlySpan[index + 1] - num);
	}

	public ReadOnlySpan<byte> PathOf(int entry)
	{
		return String(Entries[entry].Path);
	}

	public int Find(in AssetId id)
	{
		return Find(in id, ContentArchs.Current);
	}

	public int Find(in AssetId id, ContentArch arch)
	{
		ReadOnlySpan<PackEntry> entries = Entries;
		int i = First(entries, in id);
		CookedKind cookedKind = ContentArchs.TriangleKind(arch);
		for (; i < entries.Length && entries[i].Id == id; i++)
		{
			if (!ContentArchs.IsTriangleKind(entries[i].Kind) || entries[i].Kind == cookedKind)
			{
				return i;
			}
		}
		return -1;
	}

	public int FindExact(in AssetId id, CookedKind kind)
	{
		ReadOnlySpan<PackEntry> entries = Entries;
		bool flag = ContentArchs.IsTriangleKind(kind);
		for (int i = First(entries, in id); i < entries.Length && entries[i].Id == id; i++)
		{
			if (flag ? (entries[i].Kind == kind) : (!ContentArchs.IsTriangleKind(entries[i].Kind)))
			{
				return i;
			}
		}
		return -1;
	}

	private static int First(ReadOnlySpan<PackEntry> e, in AssetId id)
	{
		int num = 0;
		int num2 = e.Length - 1;
		while (num <= num2)
		{
			int num3 = num + num2 >>> 1;
			if (e[num3].Id.CompareTo(id) < 0)
			{
				num = num3 + 1;
			}
			else
			{
				num2 = num3 - 1;
			}
		}
		return num;
	}

	public int FindPath(ReadOnlySpan<char> path)
	{
		ulong num = NameHash.Compute(path);
		ReadOnlySpan<PackPathEntry> pathIndex = PathIndex;
		int num2 = 0;
		int num3 = pathIndex.Length - 1;
		while (num2 <= num3)
		{
			int num4 = num2 + num3 >>> 1;
			if (pathIndex[num4].Hash < num)
			{
				num2 = num4 + 1;
			}
			else
			{
				num3 = num4 - 1;
			}
		}
		for (int i = num2; i < pathIndex.Length && pathIndex[i].Hash == num; i++)
		{
			if (NameHash.EqualsIgnoreCase(PathOf(pathIndex[i].Entry), path))
			{
				return pathIndex[i].Entry;
			}
		}
		return -1;
	}

	internal unsafe bool TryGetEmbedded(int entry, out byte* data, out long length)
	{
		ref readonly PackEntry reference = ref Entries[entry];
		if (!reference.Embedded || reference.BlobOffset < 0 || reference.BlobLength < 0 || reference.BlobLength > _length - reference.BlobOffset)
		{
			data = null;
			length = 0L;
			return false;
		}
		data = _base + reference.BlobOffset;
		length = reference.BlobLength;
		return true;
	}

	[AllowAllocations("Once per pack, on its first bucket read")]
	private unsafe BucketFiles MakeBuckets()
	{
		ObjectDisposedException.ThrowIf(_base == null, this);
		BucketFiles bucketFiles = new BucketFiles(BucketFolder, Entries, BucketFileTable);
		BucketFiles bucketFiles2 = Interlocked.CompareExchange(ref _buckets, bucketFiles, null);
		if (bucketFiles2 == null)
		{
			return bucketFiles;
		}
		bucketFiles.Dispose();
		return bucketFiles2;
	}

	[AllowAllocations("Loading a blob: when an asset is first used or swapped in, not per frame")]
	internal unsafe byte* ReadBucket(int entry, long most, out long length, out long blobLength)
	{
		ref readonly PackEntry reference = ref Entries[entry];
		blobLength = reference.BlobLength;
		long num = ((most > 0) ? Math.Min(most, reference.BlobLength) : reference.BlobLength);
		byte* ptr = (byte*)NativeMemory.AlignedAlloc((nuint)Math.Max(num, 1L), 16u);
		try
		{
			if (!Buckets.TryRead(reference.Kind, reference.BlobFile, reference.BlobOffset, new Span<byte>(ptr, (int)num)))
			{
				NativeMemory.AlignedFree(ptr);
				length = 0L;
				return null;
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

	[AllowAllocations("Tools: a blob read into a managed array")]
	public unsafe byte[] ReadBlob(int entry, IReadOnlyList<string> stores, long most = 0L)
	{
		ref readonly PackEntry reference = ref Entries[entry];
		long num = ((most > 0) ? Math.Min(most, reference.BlobLength) : reference.BlobLength);
		if (reference.IsTombstone)
		{
			return null;
		}
		if (TryGetEmbedded(entry, out var data, out var _))
		{
			return new ReadOnlySpan<byte>(data, (int)num).ToArray();
		}
		if (reference.InBucket)
		{
			byte[] array = new byte[num];
			if (!Buckets.TryRead(reference.Kind, reference.BlobFile, reference.BlobOffset, array))
			{
				return null;
			}
			return array;
		}
		foreach (string item in stores ?? Array.Empty<string>())
		{
			string text = BlobLoader.BlobPath(item, in reference.Blob);
			if (!File.Exists(text))
			{
				continue;
			}
			using SafeFileHandle handle = File.OpenHandle(text, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, FileOptions.None, 0L);
			byte[] array2 = new byte[Math.Min(num, RandomAccess.GetLength(handle))];
			int num2;
			for (int i = 0; i < array2.Length; i += num2)
			{
				num2 = RandomAccess.Read(handle, array2.AsSpan(i), i);
				if (num2 <= 0)
				{
					throw new EndOfStreamException(text + " ended early");
				}
			}
			return array2;
		}
		return null;
	}

	[AllowAllocations("Finding a blob's file: when an asset is first used")]
	internal bool TryGetBucketFile(int entry, out string path)
	{
		ref readonly PackEntry reference = ref Entries[entry];
		path = BucketStore.PathOf(BucketFolder, reference.Kind, reference.BlobFile);
		long? num = Buckets.LengthOf(reference.Kind, reference.BlobFile);
		if (num.HasValue)
		{
			long valueOrDefault = num.GetValueOrDefault();
			return reference.BlobOffset + reference.BlobLength <= valueOrDefault;
		}
		return false;
	}

	public unsafe void Dispose()
	{
		Interlocked.Exchange(ref _buckets, null)?.Dispose();
		if (_base != null)
		{
			if (_native)
			{
				NativeMemory.AlignedFree(_base);
			}
			else
			{
				_view.SafeMemoryMappedViewHandle.ReleasePointer();
				_view.Dispose();
				_file.Dispose();
			}
			_base = null;
		}
	}
}
