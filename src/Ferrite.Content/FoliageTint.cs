using System;

namespace Ferrite.Content;

public static class FoliageTint
{
	public const float MissingTexture = 0.5f;

	public static float MaskWeight(FoliageTintMask source, float textureRed)
	{
		return source switch
		{
			FoliageTintMask.White => 1f, 
			FoliageTintMask.Black => 0f, 
			_ => float.IsNaN(textureRed) ? 0.5f : Math.Clamp(textureRed, 0f, 1f), 
		};
	}

	public static FoliageTintMask SourceOf(in CookedRenderMaterial m)
	{
		if (m.HasKeyword("_TINTMASKSOURCE_BLACK"u8))
		{
			return FoliageTintMask.Black;
		}
		if (m.HasKeyword("_TINTMASKSOURCE_WHITE"u8))
		{
			return FoliageTintMask.White;
		}
		if (m.HasKeyword("_TINTMASKSOURCE_TEXTURE"u8))
		{
			return FoliageTintMask.Texture;
		}
		float num = StandardSurface.Float(in m, "_TintMaskSource"u8, 2f);
		if (!(num < 0.5f))
		{
			if (num < 1.5f)
			{
				return FoliageTintMask.Black;
			}
			return FoliageTintMask.Texture;
		}
		return FoliageTintMask.White;
	}
}
