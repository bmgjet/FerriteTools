using System.Runtime.CompilerServices;

namespace Ferrite.Content.Format;

public static class MeshFormat
{
	public const uint Magic = 1213418822u;

	public const ushort Version = 2;

	public static readonly int HeaderSizeV1 = Unsafe.SizeOf<MeshHeader>() - Unsafe.SizeOf<CookedSection>();
}
