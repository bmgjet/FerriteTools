using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ClipEventRecord
{
	public float Time;

	public float FloatParameter;

	public int IntParameter;

	public int MessageOptions;

	public int FunctionOffset;

	public int FunctionLength;

	public int StringOffset;

	public int StringLength;
}
