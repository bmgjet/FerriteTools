using System;
using System.Numerics;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public struct ProjectorSurface
{
	public const string ShaderPath = "Assets/Content/Shaders/Projector/ProjectorCausticsScroll.shader";

	public Vector4 Color;

	public float ColorBoost;

	public float Alpha;

	public float AlphaPower;

	public float AngleCutoff;

	public float AngleFadeStrength;

	public float AngleFadeFalloff;

	public Vector2 Scroll;

	public Vector2 Scroll1;

	public Vector2 Scroll2;

	public int Map1;

	public int Map2;

	public int Map3;

	public Vector4 ScaleOffset1;

	public Vector4 ScaleOffset2;

	public Vector4 ScaleOffset3;

	public static bool IsProjectorShader(ReadOnlySpan<byte> shaderPath)
	{
		return shaderPath.SequenceEqual("Assets/Content/Shaders/Projector/ProjectorCausticsScroll.shader"u8);
	}

	public static bool TryResolve(in CookedRenderMaterial m, out ProjectorSurface s)
	{
		s = default;
		s.Map1 = (s.Map2 = (s.Map3 = -1));
		if (!IsProjectorShader(m.String(m.Header.ShaderPath)))
		{
			return false;
		}
		s.Color = (m.TryGetConstant("_Color"u8, out var constant) ? ShaderDeclarations.Decode(in m, "_Color"u8, constant.Value) : Vector4.One);
		s.ColorBoost = Float(in m, "_ColorBoost"u8, 2.33f);
		s.Alpha = Float(in m, "_Alpha"u8, 1f);
		s.AlphaPower = Float(in m, "_AlphaPower"u8, 1f);
		s.AngleCutoff = Float(in m, "_AngleCutoff"u8, 0f);
		s.AngleFadeStrength = Float(in m, "_AngleFadeStrength"u8, 0f);
		s.AngleFadeFalloff = Float(in m, "_AngleFadeFalloff"u8, 1f);
		s.Scroll = Vector2Of(in m, "_Scroll"u8);
		s.Scroll1 = Vector2Of(in m, "_Scroll1"u8);
		s.Scroll2 = Vector2Of(in m, "_Scroll2"u8);
		ref int map = ref s.Map1;
		ref Vector4 scaleOffset = ref s.ScaleOffset1;
		(int, Vector4) tuple = Map(in m, "_Texture1"u8);
		map = tuple.Item1;
		scaleOffset = tuple.Item2;
		map = ref s.Map2;
		scaleOffset = ref s.ScaleOffset2;
		tuple = Map(in m, "_Texture2"u8);
		map = tuple.Item1;
		scaleOffset = tuple.Item2;
		map = ref s.Map3;
		scaleOffset = ref s.ScaleOffset3;
		(map, scaleOffset) = Map(in m, "_ShadowTex"u8);
		return true;
	}

	private static (int, Vector4) Map(in CookedRenderMaterial m, ReadOnlySpan<byte> name)
	{
		ReadOnlySpan<RenderMaterialTexture> textures = m.Textures;
		for (int i = 0; i < textures.Length; i++)
		{
			if (m.String(textures[i].Name).SequenceEqual(name))
			{
				Vector4 item = ((textures[i].ScaleOffset == Vector4.Zero) ? new Vector4(1f, 1f, 0f, 0f) : textures[i].ScaleOffset);
				return ((textures[i].Source == MaterialTextureSource.Image && !textures[i].Texture.IsEmpty) ? i : (-1), item);
			}
		}
		return (-1, new Vector4(1f, 1f, 0f, 0f));
	}

	private static float Float(in CookedRenderMaterial m, ReadOnlySpan<byte> name, float fallback)
	{
		if (!m.TryGetConstant(name, out var constant))
		{
			return fallback;
		}
		return constant.Value.X;
	}

	private static Vector2 Vector2Of(in CookedRenderMaterial m, ReadOnlySpan<byte> name)
	{
		if (!m.TryGetConstant(name, out var constant))
		{
			return Vector2.Zero;
		}
		return new Vector2(constant.Value.X, constant.Value.Y);
	}
}
