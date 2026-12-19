using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Ferrite.Content.Format;

public static class CookedNumbers
{
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static bool IsNumber(CookedValueForm form)
	{
		if ((int)form >= 1)
		{
			return (int)form <= 4;
		}
		return false;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Single(in CookedValue v)
	{
		return v.Form switch
		{
			CookedValueForm.Int32 => v.B, 
			CookedValueForm.UInt32 => (uint)v.B, 
			_ => BitConverter.Int32BitsToSingle(v.B), 
		};
	}

	public static CookedValueForm Classify(ReadOnlySpan<byte> utf8, out int bits)
	{
		bits = 0;
		if (utf8.IsEmpty || utf8.Length > 64)
		{
			return CookedValueForm.None;
		}
		if (TryCanonicalInt32(utf8, out bits))
		{
			return CookedValueForm.Int32;
		}
		if (long.TryParse(utf8, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result) && IsCanonical(utf8, result))
		{
			if (result >= int.MinValue && result <= int.MaxValue)
			{
				bits = (int)result;
				return CookedValueForm.Int32;
			}
			if (result > int.MaxValue && result <= uint.MaxValue)
			{
				bits = (int)result;
				return CookedValueForm.UInt32;
			}
		}
		if (!float.TryParse(utf8, NumberStyles.Float, CultureInfo.InvariantCulture, out var result2))
		{
			return CookedValueForm.None;
		}
		bits = BitConverter.SingleToInt32Bits(result2);
		if (!double.TryParse(utf8, NumberStyles.Float, CultureInfo.InvariantCulture, out var result3) || BitConverter.DoubleToInt64Bits(result3) != BitConverter.DoubleToInt64Bits(result2))
		{
			return CookedValueForm.Single;
		}
		return CookedValueForm.ExactSingle;
	}

	private static bool TryCanonicalInt32(ReadOnlySpan<byte> utf8, out int value)
	{
		value = 0;
		bool flag = utf8[0] == 45;
		ReadOnlySpan<byte> readOnlySpan = (flag ? utf8.Slice(1) : utf8);
		if (readOnlySpan.IsEmpty || readOnlySpan.Length > 10 || (readOnlySpan[0] == 48 && ((readOnlySpan.Length > 1) | flag)))
		{
			return false;
		}
		long num = 0L;
		ReadOnlySpan<byte> readOnlySpan2 = readOnlySpan;
		for (int i = 0; i < readOnlySpan2.Length; i++)
		{
			byte b = readOnlySpan2[i];
			if (b < 48 || b > 57)
			{
				return false;
			}
			num = num * 10 + (b - 48);
		}
		if (flag)
		{
			num = -num;
		}
		if (num < int.MinValue || num > int.MaxValue)
		{
			return false;
		}
		value = (int)num;
		return true;
	}

	private static bool IsCanonical(ReadOnlySpan<byte> utf8, long value)
	{
		Span<byte> utf8Destination = stackalloc byte[24];
		if (value.TryFormat(utf8Destination, out var bytesWritten, default, CultureInfo.InvariantCulture))
		{
			return ((ReadOnlySpan<byte>)utf8Destination.Slice(0, bytesWritten)).SequenceEqual(utf8);
		}
		return false;
	}
}
