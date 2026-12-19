using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedAudioClip
{
	private unsafe readonly byte* _base;

	public unsafe ref readonly AudioClipFormatHeader Header => ref *(AudioClipFormatHeader*)_base;

	public unsafe bool IsValid => _base != null;

	public unsafe ReadOnlySpan<byte> Data => new ReadOnlySpan<byte>(_base + Header.Data.Offset, (int)Header.Data.Count);

	public unsafe ReadOnlySpan<byte> Name => new ReadOnlySpan<byte>(_base + Header.Name.Offset, (int)Header.Name.Count);

	private unsafe CookedAudioClip(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out CookedAudioClip clip)
	{
		clip = default;
		if (data == null || length < sizeof(AudioClipFormatHeader))
		{
			return false;
		}
		ref AudioClipFormatHeader reference = ref *(AudioClipFormatHeader*)data;
		if (reference.Magic != 1279476038 || reference.Version != 1 || reference.HeaderSize != sizeof(AudioClipFormatHeader) || reference.Kind != CookedKind.AudioClip || reference.TotalSize > length)
		{
			return false;
		}
		if (!CookedAsset.InBounds(in reference.Data, 1, reference.TotalSize) || !CookedAsset.InBounds(in reference.Name, 1, reference.TotalSize))
		{
			return false;
		}
		if (reference.Channels <= 0 || reference.Frequency <= 0 || reference.Frames < 0)
		{
			return false;
		}
		clip = new CookedAudioClip(data);
		return true;
	}
}
