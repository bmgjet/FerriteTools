using System.Numerics;

namespace Ferrite.Content;

public struct CritterValues
{
	public Vector4 MoveY;

	public Vector4 MoveLeft;

	public Vector4 MoveRight;

	public Vector4 Rates;

	public Vector4 Pulse;

	public Vector4 PulseMotion;

	public Vector4 Swim;

	public Vector4 SecondaryX;

	public Vector4 SecondaryYZ;

	public Vector4 Resting;

	public Vector4 SubsurfaceParams;

	public bool Subsurface;

	public int SubsurfaceMask;

	public int TransmissionMap;

	public int TransmissionMask;

	public Vector4 Animal;

	public bool Pulsing;

	public int MotionMask;

	public int ColorMask;

	public const int MotionMaskSlot = 5;

	public const int ColorMaskSlot = 6;

	public readonly void Into(ref StandardSurface s)
	{
		s.Layer0 = MoveY;
		s.Layer1 = MoveLeft;
		s.Layer2 = MoveRight;
		s.LayerSpecular = Rates;
		s.VertexTerms = Swim;
		s.DetailExtra = Pulse;
		s.DetailBlend = PulseMotion;
		s.Wetness = Animal;
		s.Shore = SecondaryX;
		s.Scroll = SecondaryYZ;
		s.DetailBlendMaskScaleOffset = Resting;
		s.TypeParams = SubsurfaceParams;
		s.Layers.Bits = (Pulsing ? 1u : 0u) | (uint)(Subsurface ? 2 : 0);
		s.RustMaps[5] = MotionMask;
		s.RustMaps[6] = ColorMask;
		s.RustMaps[0] = SubsurfaceMask;
		s.RustMaps[1] = TransmissionMap;
		s.RustMaps[9] = TransmissionMask;
	}

	public static CritterValues From(in StandardSurface s)
	{
		return new CritterValues
		{
			MoveY = s.Layer0,
			MoveLeft = s.Layer1,
			MoveRight = s.Layer2,
			Rates = s.LayerSpecular,
			Swim = s.VertexTerms,
			Pulse = s.DetailExtra,
			PulseMotion = s.DetailBlend,
			Animal = s.Wetness,
			SecondaryX = s.Shore,
			SecondaryYZ = s.Scroll,
			Resting = s.DetailBlendMaskScaleOffset,
			SubsurfaceParams = s.TypeParams,
			Pulsing = ((s.Layers.Bits & 1) != 0),
			Subsurface = ((s.Layers.Bits & 2) != 0),
			MotionMask = s.RustMaps[5],
			ColorMask = s.RustMaps[6],
			SubsurfaceMask = s.RustMaps[0],
			TransmissionMap = s.RustMaps[1],
			TransmissionMask = s.RustMaps[9]
		};
	}
}
