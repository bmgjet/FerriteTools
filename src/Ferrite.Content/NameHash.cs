using System;
using System.Text.Unicode;

namespace Ferrite.Content;

public static class NameHash
{
	private const ulong Offset = 14695981039346656037uL;

	private const ulong Prime = 1099511628211uL;

	public static ulong Compute(ReadOnlySpan<char> name)
	{
		ulong num = 14695981039346656037uL;
		ReadOnlySpan<char> readOnlySpan = name;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			char c = char.ToUpperInvariant(readOnlySpan[i]);
			num = (num ^ (byte)c) * 1099511628211L;
			num = (num ^ (byte)((int)c >> 8)) * 1099511628211L;
		}
		return num;
	}

	public static ulong Compute(ReadOnlySpan<byte> utf8)
	{
		ulong num = 14695981039346656037uL;
		Span<char> destination = stackalloc char[256];
		while (utf8.Length > 0)
		{
			Utf8.ToUtf16(utf8, destination, out var bytesRead, out var charsWritten);
			Span<char> span = destination.Slice(0, charsWritten);
			for (int i = 0; i < span.Length; i++)
			{
				char c = char.ToUpperInvariant(span[i]);
				num = (num ^ (byte)c) * 1099511628211L;
				num = (num ^ (byte)((int)c >> 8)) * 1099511628211L;
			}
			utf8 = utf8.Slice(bytesRead);
			if (bytesRead == 0)
			{
				break;
			}
		}
		return num;
	}

	public static bool EqualsIgnoreCase(ReadOnlySpan<byte> utf8, ReadOnlySpan<char> name)
	{
		Span<char> destination = stackalloc char[256];
		while (utf8.Length > 0)
		{
			Utf8.ToUtf16(utf8, destination, out var bytesRead, out var charsWritten);
			if (charsWritten > name.Length)
			{
				return false;
			}
			// ordinal-ignore-case over UTF-16 (asset names are ASCII; no span comparison overload in net8.0)
			var a = destination.Slice(0, charsWritten);
			var b = name.Slice(0, charsWritten);
			for (int i = 0; i < charsWritten; i++)
			{
				if (char.ToUpperInvariant(a[i]) != char.ToUpperInvariant(b[i]))
				{
					return false;
				}
			}
			name = name.Slice(charsWritten);
			utf8 = utf8.Slice(bytesRead);
			if (bytesRead == 0)
			{
				return false;
			}
		}
		return name.Length == 0;
	}
}
