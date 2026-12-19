namespace Ferrite.Content.Format;

public enum CookedValueKind : byte
{
	Null,
	String,
	Map,
	List,
	Ref,
	LocalRef,
	NullRef
}
