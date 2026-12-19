using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct CookedObject
{
	public long FileId;

	public long InstanceId;

	public int ClassId;

	public int TypeName;

	public CookedObjectFlags Flags;

	public int Owner;

	public int Parent;

	public int Components;

	public int ComponentCount;

	public int Children;

	public int ChildCount;

	public int Fields;

	public int FieldCount;

	public int Script;

	public readonly UnexpandedKind UnexpandedKind => (UnexpandedKind)(((int)Flags >> 8) & 3);
}
