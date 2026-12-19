using System.Numerics;

namespace Ferrite.Content;

public struct CarvingValues
{
	public CarvingStyle Style;

	public Vector4 V0;

	public Vector4 V1;

	public Vector4 V2;

	public Vector4 V3;

	public Vector4 V4;

	public Vector4 V5;

	public Vector4 V6;

	public Vector4 V7;

	public Vector4 V8;

	public Vector4 V9;

	public int Map0;

	public int Map1;

	public int Map2;

	public int Map3;

	public int Map4;

	public const int MapSlot0 = 2;

	public readonly void Into(ref StandardSurface s)
	{
		s.RustBits = (uint)Style;
		s.Layer0 = V0;
		s.Layer1 = V1;
		s.Layer2 = V2;
		s.LayerSpecular = V3;
		s.VertexTerms = V4;
		s.TypeParams = V5;
		s.DetailExtra = V6;
		s.DetailBlend = V7;
		s.DetailBlendMaskScaleOffset = V8;
		s.Wetness = V9;
		s.RustMaps[2] = Map0;
		s.RustMaps[3] = Map1;
		s.RustMaps[4] = Map2;
		s.RustMaps[5] = Map3;
		s.RustMaps[6] = Map4;
	}

	public static CarvingValues From(in StandardSurface s)
	{
		return new CarvingValues
		{
			Style = (CarvingStyle)s.RustBits,
			V0 = s.Layer0,
			V1 = s.Layer1,
			V2 = s.Layer2,
			V3 = s.LayerSpecular,
			V4 = s.VertexTerms,
			V5 = s.TypeParams,
			V6 = s.DetailExtra,
			V7 = s.DetailBlend,
			V8 = s.DetailBlendMaskScaleOffset,
			V9 = s.Wetness,
			Map0 = s.RustMaps[2],
			Map1 = s.RustMaps[3],
			Map2 = s.RustMaps[4],
			Map3 = s.RustMaps[5],
			Map4 = s.RustMaps[6]
		};
	}

	public static bool IsPumpkin(CarvingStyle style)
	{
		if (style != CarvingStyle.PumpkinSkin)
		{
			return style == CarvingStyle.PumpkinLod;
		}
		return true;
	}

	public static bool IsSculpture(CarvingStyle style)
	{
		if (style != CarvingStyle.Stone)
		{
			return style == CarvingStyle.Ice;
		}
		return true;
	}
}
