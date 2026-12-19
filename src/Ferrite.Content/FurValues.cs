using System;
using System.Numerics;

namespace Ferrite.Content;

public struct FurValues
{
	public float Density;

	public float Length;

	public float TipThinning;

	public float StrandSoftness;

	public bool StrandDither;

	public Vector3 FuzzColor;

	public float FuzzIntensity;

	public float FuzzScatter;

	public float RootShadow;

	public bool Wind;

	public Vector4 WindWaves;

	public float WindPhase;

	public readonly float Coverage(float noise, float height, float opacity)
	{
		float num = Math.Clamp(height / Length, 0f, 1f);
		if (num >= 1f)
		{
			return 0f;
		}
		float num2 = 1f - Density * Left(num);
		return ((num2 <= 0f) ? 1f : Math.Clamp((noise - num2) / StrandSoftness, 0f, 1f)) * opacity;
	}

	public readonly float Left(float along)
	{
		if (!(along < 1f))
		{
			return 0f;
		}
		return MathF.Pow(1f - along, TipThinning);
	}

	public readonly void Into(ref StandardSurface s)
	{
		s.Layer0 = new Vector4(Density, Length, TipThinning, StrandSoftness);
		s.Layer1 = new Vector4(FuzzColor, FuzzScatter);
		s.Layer2 = new Vector4(RootShadow, (StrandDither ? 1 : 0) + (Wind ? 2 : 0), FuzzIntensity, WindPhase);
		s.VertexTerms = WindWaves;
	}

	public static FurValues From(in StandardSurface s)
	{
		return new FurValues
		{
			Density = s.Layer0.X,
			Length = s.Layer0.Y,
			TipThinning = s.Layer0.Z,
			StrandSoftness = s.Layer0.W,
			FuzzColor = new Vector3(s.Layer1.X, s.Layer1.Y, s.Layer1.Z),
			FuzzScatter = s.Layer1.W,
			RootShadow = s.Layer2.X,
			StrandDither = (((int)s.Layer2.Y & 1) != 0),
			Wind = (((int)s.Layer2.Y & 2) != 0),
			FuzzIntensity = s.Layer2.Z,
			WindPhase = s.Layer2.W,
			WindWaves = s.VertexTerms
		};
	}
}
