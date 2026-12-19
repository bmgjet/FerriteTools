using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CookedValue
{
	public CookedValueKind Kind;

	public CookedValueForm Form;

	public ushort Reserved;

	public int A;

	public int B;
}
