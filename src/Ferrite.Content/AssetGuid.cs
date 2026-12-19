using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Ferrite.Content;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public readonly struct AssetGuid(ulong hi, ulong lo) : IEquatable<AssetGuid>, IComparable<AssetGuid>
{
	public readonly ulong Hi = hi;

	public readonly ulong Lo = lo;

	public bool IsEmpty
	{
		get
		{
			if (Hi == 0L)
			{
				return Lo == 0;
			}
			return false;
		}
	}

	public static bool TryParse(ReadOnlySpan<char> text, out AssetGuid guid)
	{
		guid = default;
		if (text.Length != 32)
		{
			return false;
		}
		if (!ulong.TryParse(text.Slice(0, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var result))
		{
			return false;
		}
		if (!ulong.TryParse(text.Slice(16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var result2))
		{
			return false;
		}
		guid = new AssetGuid(result, result2);
		return true;
	}

	public static bool TryParse(ReadOnlySpan<byte> utf8, out AssetGuid guid)
	{
		guid = default;
		if (utf8.Length != 32)
		{
			return false;
		}
		if (!TryHex(utf8.Slice(0, 16), out var value) || !TryHex(utf8.Slice(16), out var value2))
		{
			return false;
		}
		guid = new AssetGuid(value, value2);
		return true;
	}

	public static AssetGuid Parse(ReadOnlySpan<char> text)
	{
		if (!TryParse(text, out var guid))
		{
			throw new FormatException("bad GUID '" + text.ToString() + "'");
		}
		return guid;
	}

	private static bool TryHex(ReadOnlySpan<byte> s, out ulong value)
	{
		value = 0uL;
		ReadOnlySpan<byte> readOnlySpan = s;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			byte b = readOnlySpan[i];
			int num;
			if (b >= 48 && b <= 57)
			{
				num = b - 48;
			}
			else if (b >= 97 && b <= 102)
			{
				num = b - 97 + 10;
			}
			else
			{
				if (b < 65 || b > 70)
				{
					return false;
				}
				num = b - 65 + 10;
			}
			value = (value << 4) | (uint)num;
		}
		return true;
	}

	public bool TryFormat(Span<char> destination)
	{
		if (destination.Length < 32)
		{
			return false;
		}
		Hi.TryFormat(destination, out var charsWritten, "x16", CultureInfo.InvariantCulture);
		Lo.TryFormat(destination.Slice(16), out charsWritten, "x16", CultureInfo.InvariantCulture);
		return true;
	}

	public override string ToString()
	{
		return $"{Hi:x16}{Lo:x16}";
	}

	public bool Equals(AssetGuid other)
	{
		if (Hi == other.Hi)
		{
			return Lo == other.Lo;
		}
		return false;
	}

	public override bool Equals(object obj)
	{
		if (obj is AssetGuid other)
		{
			return Equals(other);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(Hi, Lo);
	}

	public int CompareTo(AssetGuid other)
	{
		if (Hi == other.Hi)
		{
			return Lo.CompareTo(other.Lo);
		}
		return Hi.CompareTo(other.Hi);
	}

	public static bool operator ==(AssetGuid a, AssetGuid b)
	{
		return a.Equals(b);
	}

	public static bool operator !=(AssetGuid a, AssetGuid b)
	{
		return !a.Equals(b);
	}
}
