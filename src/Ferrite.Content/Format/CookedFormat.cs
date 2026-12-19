using System.Runtime.CompilerServices;

namespace Ferrite.Content.Format;

public static class CookedFormat
{
	public const uint Magic = 1111573318u;

	public const ushort Version = 1;

	public const ushort ObjectVersion = 3;

	public const ushort ObjectVersionNoNested = 2;

	public static readonly int HeaderSizeNoNested = Unsafe.SizeOf<CookedHeader>() - 2 * Unsafe.SizeOf<CookedSection>();

	public const int Alignment = 16;
}
