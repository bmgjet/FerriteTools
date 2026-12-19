namespace Ferrite.Content.Format;

public enum CookedValueForm : byte
{
	None = 0,
	Int32 = 1,
	UInt32 = 2,
	Single = 3,
	ExactSingle = 4,
	Vector2 = 16,
	Vector3 = 17,
	Vector4 = 18,
	Color = 19,
	Bits = 20,
	Rgba = 21,
	Numbers = 32
}
