using System;

namespace Ferrite.Content.Format;

[Flags]
public enum AudioClipFlags : uint
{
	None = 0u,
	LoadInBackground = 1u,
	PreloadAudioData = 2u,
	Ambisonic = 4u,
	ForcedToMono = 8u,
	Resampled = 0x10u
}
