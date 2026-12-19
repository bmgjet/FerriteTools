using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public sealed class ContentSizes
{
	public IReadOnlyList<(string Name, long Bytes)> Packs { get; private init; }

	public IReadOnlyList<(string Name, long Bytes)> Kinds { get; private init; }

	public IReadOnlyList<(string Name, string Problem)> Unread { get; private init; }

	public long Store { get; private init; }

	public long Total { get; private init; }

	public long Skins { get; private init; }

	[AllowAllocations("asked for once, before a benchmark: it opens every pack and goes through all their entries")]
	public static ContentSizes Measure(string folder)
	{
		List<(string, long)> list = new List<(string, long)>();
		List<(string, string)> list2 = new List<(string, string)>();
		Dictionary<(CookedKind, uint), long> dictionary = new Dictionary<(CookedKind, uint), long>();
		HashSet<ContentHash> hashSet = new HashSet<ContentHash>();
		Dictionary<CookedKind, long> dictionary2 = new Dictionary<CookedKind, long>();
		long num = 0L;
		List<(int, string, string)> list3 = (from s in SkinsPackLayout.FindAll(folder)
			where s.Store != null
			select s).ToList();
		foreach (string item2 in Directory.EnumerateFiles(folder, "*.fpack").Order(StringComparer.Ordinal))
		{
			string fileName = Path.GetFileName(item2);
			if (SkinsPackLayout.IsFileName(fileName, out var n) && list3.Exists(((int N, string Pack, string Store) s) => s.N == n))
			{
				continue;
			}
			list.Add((fileName, new FileInfo(item2).Length));
			try
			{
				using ContentPack contentPack = ContentPack.Open(item2, map: true);
				ReadOnlySpan<PackBucketFile> bucketFileTable = contentPack.BucketFileTable;
				for (int num2 = 0; num2 < bucketFileTable.Length; num2++)
				{
					ref readonly PackBucketFile reference = ref bucketFileTable[num2];
					dictionary[(reference.Kind, reference.Bucket)] = reference.Length;
				}
				ReadOnlySpan<PackEntry> entries = contentPack.Entries;
				for (int num2 = 0; num2 < entries.Length; num2++)
				{
					ref readonly PackEntry reference2 = ref entries[num2];
					if (!reference2.IsTombstone && !reference2.Embedded && hashSet.Add(reference2.Blob))
					{
						dictionary2[reference2.Kind] = dictionary2.GetValueOrDefault(reference2.Kind) + reference2.BlobLength;
						if (!reference2.InBucket)
						{
							num += reference2.BlobLength;
						}
					}
				}
			}
			catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
			{
				list2.Add((fileName, ex.Message));
			}
		}
		long num3 = dictionary.Values.Sum() + num;
		long num4 = 0L;
		foreach (var item3 in list3)
		{
			string item = item3.Item2;
			string fileName2 = Path.GetFileName(item);
			list.Add((fileName2, new FileInfo(item).Length));
			try
			{
				using ContentPack contentPack2 = ContentPack.Open(item, map: true);
				ReadOnlySpan<PackBucketFile> bucketFileTable2 = contentPack2.BucketFileTable;
				for (int num2 = 0; num2 < bucketFileTable2.Length; num2++)
				{
					num4 += bucketFileTable2[num2].Length;
				}
				HashSet<ContentHash> hashSet2 = new HashSet<ContentHash>();
				ReadOnlySpan<PackEntry> entries2 = contentPack2.Entries;
				for (int num2 = 0; num2 < entries2.Length; num2++)
				{
					ref readonly PackEntry reference3 = ref entries2[num2];
					if (!reference3.IsTombstone && !reference3.Embedded && !reference3.InBucket && hashSet2.Add(reference3.Blob))
					{
						num4 += reference3.BlobLength;
					}
				}
			}
			catch (Exception ex2) when (ex2 is IOException || ex2 is InvalidDataException || ex2 is UnauthorizedAccessException)
			{
				list2.Add((fileName2, ex2.Message));
			}
		}
		return new ContentSizes
		{
			Packs = list,
			Unread = list2,
			Store = num3,
			Total = num3 + num4 + list.Sum(((string Name, long Bytes) p) => p.Bytes),
			Skins = num4 + list.Where(((string Name, long Bytes) p) => SkinsPackLayout.IsFileName(p.Name, out var _)).Sum(((string Name, long Bytes) p) => p.Bytes),
			Kinds = (from k in dictionary2
				orderby k.Value descending
				select (CookedKindNames.Of(k.Key) ?? $"kind-{(int)k.Key}", Value: k.Value)).ToList()
		};
	}
}
