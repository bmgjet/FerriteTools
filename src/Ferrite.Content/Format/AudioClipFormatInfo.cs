using System.Runtime.CompilerServices;

namespace Ferrite.Content.Format;

public static class AudioClipFormatInfo
{
	public const uint Magic = 1279476038u;

	public const ushort Version = 1;

	public static int HeaderReadBytes => Unsafe.SizeOf<AudioClipFormatHeader>();
}
