using System.Numerics;

namespace Ferrite.Content;

public struct SdfTextValues
{
	public Vector4 Face;

	public Vector4 Outline;

	public Vector4 Underlay;

	public Vector4 FaceShape;

	public Vector4 UnderlayShape;

	public Vector4 Atlas;

	public uint Bits;

	public const uint UnderlayOn = 1u;

	public const uint Lit = 2u;

	public const uint BevelOn = 4u;

	public const uint GlowOn = 8u;

	public const uint TwoSided = 16u;

	public readonly void Into(ref StandardSurface s)
	{
		s.Layer0 = Face;
		s.Layer1 = Outline;
		s.Layer2 = Underlay;
		s.LayerSpecular = FaceShape;
		s.TypeParams = UnderlayShape;
		s.DetailExtra = Atlas;
		s.RustBits = Bits;
	}

	public static SdfTextValues From(in StandardSurface s)
	{
		return new SdfTextValues
		{
			Face = s.Layer0,
			Outline = s.Layer1,
			Underlay = s.Layer2,
			FaceShape = s.LayerSpecular,
			UnderlayShape = s.TypeParams,
			Atlas = s.DetailExtra,
			Bits = s.RustBits
		};
	}
}
