using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ClipCurveRecord
{
	public int PathOffset;

	public int PathLength;

	public ClipCurveTarget Target;

	public byte Channels;

	public ClipCurveFlags Flags;

	public int ValueIndex;

	public int Samples;

	public readonly ClipCurveForm Form
	{
		get
		{
			if ((Flags & ClipCurveFlags.Keys) == 0)
			{
				return ClipCurveForm.Samples;
			}
			return ClipCurveForm.Keys;
		}
	}
}
