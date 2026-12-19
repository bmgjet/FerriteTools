using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedClip
{
	private unsafe readonly byte* _base;

	private unsafe ref readonly ClipHeader H => ref *(ClipHeader*)_base;

	public unsafe bool IsValid => _base != null;

	public float Length => H.Length;

	public float FrameRate => H.FrameRate;

	public int Frames => H.Frames;

	public bool LoopTime => H.LoopTime != 0;

	public int WrapMode => H.WrapMode;

	public bool Legacy => H.Legacy != 0;

	public unsafe ReadOnlySpan<ClipCurveRecord> Curves => new ReadOnlySpan<ClipCurveRecord>(_base + H.Curves.Offset, (int)H.Curves.Count);

	public unsafe ReadOnlySpan<float> Values => new ReadOnlySpan<float>(_base + H.Values.Offset, (int)H.Values.Count);

	public unsafe ReadOnlySpan<ClipEventRecord> Events => new ReadOnlySpan<ClipEventRecord>(_base + H.Events.Offset, (int)H.Events.Count);

	public unsafe ReadOnlySpan<ClipEventReference> References => new ReadOnlySpan<ClipEventReference>(_base + H.References.Offset, (int)H.References.Count);

	private unsafe ReadOnlySpan<byte> Strings => new ReadOnlySpan<byte>(_base + H.Strings.Offset, (int)H.Strings.Count);

	public ReadOnlySpan<byte> Name => Strings.Slice(H.NameOffset, H.NameLength);

	private unsafe CookedClip(byte* data)
	{
		_base = data;
	}

	public unsafe bool TryGetSourceFrames(out double start, out double end)
	{
		start = (end = 0.0);
		if (!IsValid)
		{
			return false;
		}
		long num = H.References.Offset + H.References.Count * sizeof(ClipEventReference);
		num = (num + 16 - 1) / 16 * 16;
		if (H.TotalSize - num < sizeof(ClipSourceRange))
		{
			return false;
		}
		ClipSourceRange clipSourceRange = *(ClipSourceRange*)(_base + num);
		if (clipSourceRange.Magic != 4992044754424319043L || !double.IsFinite(clipSourceRange.Start) || !double.IsFinite(clipSourceRange.End) || clipSourceRange.End < clipSourceRange.Start)
		{
			return false;
		}
		start = clipSourceRange.Start;
		end = clipSourceRange.End;
		return true;
	}

	public unsafe static bool TryOpen(byte* data, long length, out CookedClip clip)
	{
		clip = default;
		if (data == null || length < sizeof(ClipHeader))
		{
			return false;
		}
		ref ClipHeader reference = ref *(ClipHeader*)data;
		if (reference.Magic != 1347175238 || reference.Version != 2 || reference.HeaderSize != sizeof(ClipHeader) || reference.Kind != CookedKind.Clip || reference.TotalSize > length)
		{
			return false;
		}
		if (!CookedAsset.InBounds(in reference.References, sizeof(ClipEventReference), reference.TotalSize))
		{
			return false;
		}
		long totalSize = reference.TotalSize;
		if (!CookedAsset.InBounds(in reference.Curves, sizeof(ClipCurveRecord), totalSize) || !CookedAsset.InBounds(in reference.Values, 4, totalSize) || !CookedAsset.InBounds(in reference.Events, sizeof(ClipEventRecord), totalSize) || !CookedAsset.InBounds(in reference.Strings, 1, totalSize) || reference.Frames < 0)
		{
			return false;
		}
		long count = reference.Strings.Count;
		if (reference.NameOffset < 0 || reference.NameLength < 0 || (long)reference.NameOffset + (long)reference.NameLength > count)
		{
			return false;
		}
		ReadOnlySpan<ClipCurveRecord> readOnlySpan = new ReadOnlySpan<ClipCurveRecord>(data + reference.Curves.Offset, (int)reference.Curves.Count);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			ref readonly ClipCurveRecord reference2 = ref readOnlySpan[i];
			if (reference2.PathOffset < 0 || reference2.PathLength < 0 || (long)reference2.PathOffset + (long)reference2.PathLength > count)
			{
				return false;
			}
			if ((reference2.Flags & ~(ClipCurveFlags.Reference | ClipCurveFlags.Keys)) != 0)
			{
				return false;
			}
			if (reference2.Form == ClipCurveForm.Keys)
			{
				if (reference2.Channels != 1 || reference2.ValueIndex < 0 || reference2.Samples < 1 || reference2.ValueIndex + 4L * (long)reference2.Samples > reference.Values.Count)
				{
					return false;
				}
				continue;
			}
			long num = (long)reference2.Samples + (long)(((reference2.Flags & ClipCurveFlags.Reference) != 0) ? 1 : 0);
			byte channels = reference2.Channels;
			if (channels < 1 || channels > 4 || reference2.ValueIndex < 0 || reference2.Samples < 0 || reference2.Samples > Math.Max(1, reference.Frames) || reference2.ValueIndex + reference2.Channels * num > reference.Values.Count)
			{
				return false;
			}
		}
		ReadOnlySpan<ClipEventRecord> readOnlySpan2 = new ReadOnlySpan<ClipEventRecord>(data + reference.Events.Offset, (int)reference.Events.Count);
		for (int i = 0; i < readOnlySpan2.Length; i++)
		{
			ref readonly ClipEventRecord reference3 = ref readOnlySpan2[i];
			if (reference3.FunctionOffset < 0 || reference3.FunctionLength < 0 || (long)reference3.FunctionOffset + (long)reference3.FunctionLength > count)
			{
				return false;
			}
			if (reference3.StringOffset < 0 || reference3.StringLength < 0 || (long)reference3.StringOffset + (long)reference3.StringLength > count)
			{
				return false;
			}
		}
		ReadOnlySpan<ClipEventReference> readOnlySpan3 = new ReadOnlySpan<ClipEventReference>(data + reference.References.Offset, (int)reference.References.Count);
		for (int i = 0; i < readOnlySpan3.Length; i++)
		{
			if ((ulong)readOnlySpan3[i].Event >= (ulong)reference.Events.Count)
			{
				return false;
			}
		}
		clip = new CookedClip(data);
		return true;
	}

	public ReadOnlySpan<byte> String(int offset, int length)
	{
		return Strings.Slice(offset, length);
	}
}
