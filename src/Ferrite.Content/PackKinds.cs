using System;
using System.Collections.Generic;
using System.Text;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public static class PackKinds
{
	public static string Table { get; } = Describe();

	[AllowAllocations("Once, for the cook and the first pack opened")]
	private static string Describe()
	{
		StringBuilder stringBuilder = new StringBuilder();
		CookedKind[] values = Enum.GetValues<CookedKind>();
		foreach (CookedKind cookedKind in values)
		{
			if (cookedKind != CookedKind.None)
			{
				if (stringBuilder.Length > 0)
				{
					stringBuilder.Append(',');
				}
				stringBuilder.Append(Enum.GetName(cookedKind)).Append('=').Append((ushort)cookedKind);
			}
		}
		return stringBuilder.ToString();
	}

	[AllowAllocations("Opening a pack: load time")]
	public static string Conflicts(ReadOnlySpan<byte> table)
	{
		List<string> list = new List<string>();
		foreach (var item3 in Parse(Encoding.UTF8.GetString(table)))
		{
			string item = item3.Name;
			ushort item2 = item3.Number;
			string text = ((Enum.IsDefined((CookedKind)item2) && item2 != 0) ? Enum.GetName((CookedKind)item2) : null);
			if (text != null && text != item)
			{
				list.Add($"{item2} is {item} there and {text} here");
			}
		}
		return string.Join("; ", list);
	}

	[AllowAllocations("Opening a pack: load time")]
	public static List<(string Name, ushort Number)> Parse(string table)
	{
		List<(string, ushort)> list = new List<(string, ushort)>();
		string[] array = table.Split(',', StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array)
		{
			int num = text.IndexOf('=');
			if (num <= 0 || !ushort.TryParse(text.AsSpan(num + 1), out var result))
			{
				throw new FormatException("'" + text + "' isn't a kind and its number");
			}
			list.Add((text.Substring(0, num), result));
		}
		return list;
	}

	public static int FindMisnumbered(ReadOnlySpan<PackEntry> entries)
	{
		for (int i = 0; i < entries.Length; i++)
		{
			ref readonly PackEntry reference = ref entries[i];
			AssetId? assetId = ReservedIdOf(reference.Kind);
			if (assetId.HasValue)
			{
				AssetId valueOrDefault = assetId.GetValueOrDefault();
				if (reference.Id != valueOrDefault)
				{
					return i;
				}
			}
		}
		return -1;
	}

	public static AssetId? ReservedIdOf(CookedKind kind)
	{
		return kind switch
		{
			CookedKind.StringPool => (AssetId?)AssetId.StringPool, 
			CookedKind.ScriptIndex => AssetId.ScriptIndex, 
			CookedKind.AssetIndex => AssetId.AssetIndex, 
			CookedKind.LodMeshes => AssetId.LodMeshes, 
			CookedKind.LodGroups => AssetId.LodGroups, 
			CookedKind.PrefabAttributes => AssetId.PrefabAttributes, 
			CookedKind.GeneratedLods => AssetId.GeneratedLods, 
			_ => null, 
		};
	}
}
