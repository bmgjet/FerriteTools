using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Ferrite.Content;

public static class SkinsPackLayout
{
	public const int Count = 10;

	public const string Folder = "skins";

	private const string BucketStoreName = "store";

	[AllowAllocations("Builds a name: start-up and tools")]
	public static string FileName(int n)
	{
		return $"skins.{n}.fpack";
	}

	[AllowAllocations("Builds a path: start-up and tools")]
	public static string FolderOf(int n)
	{
		return $"{"skins"}/{n}";
	}

	public static bool IsFileName(string name, out int n)
	{
		n = -1;
		if (name == null || name.Length != "skins.0.fpack".Length || !name.StartsWith("skins.", StringComparison.Ordinal) || !char.IsAsciiDigit(name[6]) || !name.EndsWith(".fpack", StringComparison.Ordinal))
		{
			return false;
		}
		n = name[6] - 48;
		return true;
	}

	[AllowAllocations("Start-up and tools: a few paths")]
	public static (string Pack, string Store)? Find(string content, int n)
	{
		string path = Path.Combine(content, "skins", n.ToString(CultureInfo.InvariantCulture));
		string text = Path.Combine(path, FileName(n));
		if (File.Exists(text))
		{
			return (text, Path.Combine(path, "store"));
		}
		string text2 = Path.Combine(content, FileName(n));
		if (!File.Exists(text2))
		{
			return null;
		}
		return (text2, null);
	}

	[AllowAllocations("Start-up and tools: a few paths")]
	public static List<(int N, string Pack, string Store)> FindAll(string content)
	{
		List<(int, string, string)> list = new List<(int, string, string)>();
		for (int i = 0; i < 10; i++)
		{
			(string, string)? tuple = Find(content, i);
			if (tuple.HasValue)
			{
				(string, string) valueOrDefault = tuple.GetValueOrDefault();
				list.Add((i, valueOrDefault.Item1, valueOrDefault.Item2));
			}
		}
		return list;
	}
}
