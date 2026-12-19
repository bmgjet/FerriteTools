using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Ferrite.Content;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public readonly struct ContentHash : IEquatable<ContentHash>, IComparable<ContentHash>
{
	private readonly ulong _a;

	private readonly ulong _b;

	private readonly ulong _c;

	private readonly ulong _d;

	public const int Size = 32;

	public bool IsEmpty => (_a | _b | _c | _d) == 0;

	public static ContentHash FromBytes(ReadOnlySpan<byte> digest)
	{
		return MemoryMarshal.Read<ContentHash>(digest.Slice(0, 32));
	}

	public static ContentHash Of(ReadOnlySpan<byte> data)
	{
		Span<byte> span = stackalloc byte[32];
		SHA256.HashData(data, span);
		return FromBytes(span);
	}

	public void CopyTo(Span<byte> destination)
	{
		MemoryMarshal.Write<ContentHash>(destination, this);
	}

	public int CompareTo(ContentHash other)
	{
		return MemoryMarshal.AsBytes(new ReadOnlySpan<ContentHash>(this)).SequenceCompareTo(MemoryMarshal.AsBytes(new ReadOnlySpan<ContentHash>(in other)));
	}

	public static bool TryParse(ReadOnlySpan<char> hex, out ContentHash hash)
	{
		hash = default;
		if (hex.Length != 64)
		{
			return false;
		}
		Span<byte> span = stackalloc byte[32];
		for (int i = 0; i < 32; i++)
		{
			int num = Nibble(hex[2 * i]);
			int num2 = Nibble(hex[2 * i + 1]);
			if (num < 0 || num2 < 0)
			{
				return false;
			}
			span[i] = (byte)((num << 4) | num2);
		}
		hash = FromBytes(span);
		return true;
	}

	private static int Nibble(char c)
	{
		if (c < '0' || c > '9')
		{
			if (c < 'a' || c > 'f')
			{
				if (c < 'A' || c > 'F')
				{
					return -1;
				}
				return c - 65 + 10;
			}
			return c - 97 + 10;
		}
		return c - 48;
	}

	public bool TryFormat(Span<char> destination)
	{
		if (destination.Length < 64)
		{
			return false;
		}
		Span<byte> destination2 = stackalloc byte[32];
		CopyTo(destination2);
		for (int i = 0; i < 32; i++)
		{
			destination[2 * i] = "0123456789abcdef"[destination2[i] >> 4];
			destination[2 * i + 1] = "0123456789abcdef"[destination2[i] & 0xF];
		}
		return true;
	}

	public override string ToString()
	{
		Span<char> span = stackalloc char[64];
		TryFormat(span);
		return new string(span);
	}

	public bool Equals(ContentHash other)
	{
		if (_a == other._a && _b == other._b && _c == other._c)
		{
			return _d == other._d;
		}
		return false;
	}

	public override bool Equals(object obj)
	{
		if (obj is ContentHash other)
		{
			return Equals(other);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(_a, _b, _c, _d);
	}

	public static bool operator ==(ContentHash a, ContentHash b)
	{
		return a.Equals(b);
	}

	public static bool operator !=(ContentHash a, ContentHash b)
	{
		return !a.Equals(b);
	}
}
