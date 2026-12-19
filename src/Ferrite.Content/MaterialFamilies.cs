using System;

namespace Ferrite.Content;

public static class MaterialFamilies
{
	public static MaterialShaderFamily Of(ReadOnlySpan<byte> path)
	{
		if (StandardSurface.WorkflowOf(path) != StandardWorkflow.None)
		{
			return MaterialShaderFamily.Standard;
		}
		ReadOnlySpan<byte> span = path.Slice(path.LastIndexOf((byte)47) + 1);
		bool flag = path.IndexOf("Content/Shaders/Standard/"u8) >= 0;
		if (path.IndexOf("Particle"u8) >= 0 || path.IndexOf("KriptoFX"u8) >= 0)
		{
			return MaterialShaderFamily.Particle;
		}
		if (span.IndexOf("Foliage"u8) >= 0)
		{
			return MaterialShaderFamily.Foliage;
		}
		if (flag && span.SequenceEqual("Skin.shader"u8))
		{
			return MaterialShaderFamily.Skin;
		}
		if (flag && span.SequenceEqual("Hair.shader"u8))
		{
			return MaterialShaderFamily.Hair;
		}
		if (flag && span.StartsWith("Standard-Cloth"u8))
		{
			return MaterialShaderFamily.Cloth;
		}
		if (flag && span.StartsWith("Standard-Wind"u8))
		{
			return MaterialShaderFamily.Wind;
		}
		if (flag && (span.StartsWith("Standard-Blend"u8) || span.StartsWith("Standard-TerrainBlend"u8) || span.StartsWith("Standard-PackedMaskBlend"u8)))
		{
			return MaterialShaderFamily.Blend;
		}
		if (span.IndexOf("Terrain"u8) >= 0)
		{
			return MaterialShaderFamily.Terrain;
		}
		if (span.IndexOf("Decal"u8) >= 0)
		{
			return MaterialShaderFamily.Decal;
		}
		return MaterialShaderFamily.Other;
	}

	public static bool AddsLight(ReadOnlySpan<byte> shaderPath, float srcBlend, float dstBlend)
	{
		if (Of(shaderPath) == MaterialShaderFamily.Particle && !Refracts(shaderPath) && !MaterialSurface.IsLitSurface(shaderPath))
		{
			if (!IsBeam(shaderPath))
			{
				return BlendOf(srcBlend, dstBlend, shaderPath) == MaterialBlend.Additive;
			}
			return true;
		}
		return false;
	}

	public static bool IsBeam(ReadOnlySpan<byte> shaderPath)
	{
		return shaderPath.EndsWith("Shaders/Particles/Beam.shader"u8);
	}

	public static bool Refracts(ReadOnlySpan<byte> shaderPath)
	{
		if (!shaderPath.EndsWith("Shaders/Particles/Refraction.shader"u8) && !shaderPath.EndsWith("Shaders/Particles/TintedRefraction.shader"u8))
		{
			return shaderPath.EndsWith("Shaders/Particles/WaterDrop.shader"u8);
		}
		return true;
	}

	public static MaterialBlend BlendOf(float src, float dst, ReadOnlySpan<byte> shaderPath)
	{
		ReadOnlySpan<byte> readOnlySpan = shaderPath.Slice(shaderPath.LastIndexOf((byte)47) + 1);
		if (readOnlySpan.IndexOf("dditive"u8) >= 0 || AddWord(readOnlySpan))
		{
			return MaterialBlend.Additive;
		}
		if (readOnlySpan.IndexOf("remultipl"u8) >= 0)
		{
			return MaterialBlend.Premultiplied;
		}
		if (readOnlySpan.IndexOf("ultiply"u8) >= 0)
		{
			return MaterialBlend.Multiply;
		}
		if (dst >= 0f)
		{
			if (dst == 1f)
			{
				return MaterialBlend.Additive;
			}
			if (src == 2f || src == 0f)
			{
				return MaterialBlend.Multiply;
			}
			if (dst == 10f)
			{
				if (src != 1f)
				{
					return MaterialBlend.Alpha;
				}
				return MaterialBlend.Premultiplied;
			}
		}
		return MaterialBlend.Alpha;
	}

	private static bool AddWord(ReadOnlySpan<byte> name)
	{
		int num = name.IndexOf("Add"u8);
		while (num >= 0)
		{
			int num2 = num + 3;
			if (num2 < name.Length)
			{
				byte b = name[num2];
				if (b >= 97 && b <= 122)
				{
					int num3 = name.Slice(num2).IndexOf("Add"u8);
					num = ((num3 < 0) ? (-1) : (num2 + num3));
					continue;
				}
			}
			return true;
		}
		return false;
	}
}
