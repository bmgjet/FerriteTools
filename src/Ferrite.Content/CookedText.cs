using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedText
{
	private unsafe readonly byte* _base;

	public unsafe ref readonly TextFormatHeader Header => ref *(TextFormatHeader*)_base;

	public unsafe bool IsValid => _base != null;

	public unsafe ReadOnlySpan<byte> Data => new ReadOnlySpan<byte>(_base + Header.Data.Offset, (int)Header.Data.Count);

	public unsafe ReadOnlySpan<byte> Name => new ReadOnlySpan<byte>(_base + Header.Name.Offset, (int)Header.Name.Count);

	private unsafe CookedText(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out CookedText text)
	{
		text = default;
		if (data == null || length < sizeof(TextFormatHeader))
		{
			return false;
		}
		ref TextFormatHeader reference = ref *(TextFormatHeader*)data;
		if (reference.Magic != 1415074886 || reference.Version != 1 || reference.HeaderSize != sizeof(TextFormatHeader) || reference.Kind != CookedKind.Text || reference.TotalSize > length)
		{
			return false;
		}
		if (!CookedAsset.InBounds(in reference.Data, 1, reference.TotalSize) || !CookedAsset.InBounds(in reference.Name, 1, reference.TotalSize))
		{
			return false;
		}
		text = new CookedText(data);
		return true;
	}
}
