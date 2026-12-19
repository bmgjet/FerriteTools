using System;
using System.Numerics;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public struct DecalSurface
{
	public const string BoxShaderPath = "Assets/Content/Shaders/Decals/DeferredDecal.shader";

	public DecalKind Kind;

	public DecalSurfaceFlags Flags;

	public uint Layers;

	public bool LayersRead;

	public int BlendFlags;

	public Vector4 Tint;

	public Vector4 SpecGlossMult;

	public Vector4 ScaleOffset;

	public float Cutoff;

	public float NormalCutoff;

	public float NormalScale;

	public float DepthBias;

	public bool Cutout;

	public int AlbedoMap;

	public int AlphaMap;

	public int SpecGlossMap;

	public int NormalMap;

	public ProjectorSurface Projector;

	public static bool IsMeshDecalShader(ReadOnlySpan<byte> shaderPath)
	{
		if (!shaderPath.SequenceEqual("Assets/Content/Shaders/Standard/Standard-Decal.shader"u8) && !shaderPath.SequenceEqual("Assets/Content/Shaders/Standard/Standard-Decal-Specular.shader"u8))
		{
			return shaderPath.SequenceEqual("Assets/Content/Shaders/Standard/Standard-Decal-Poster.shader"u8);
		}
		return true;
	}

	public static bool IsBoxDecalShader(ReadOnlySpan<byte> shaderPath)
	{
		return shaderPath.SequenceEqual("Assets/Content/Shaders/Decals/DeferredDecal.shader"u8);
	}

	public static uint ReceivingLayers(in CookedRenderMaterial m)
	{
		if (!m.TryGetConstant("_DecalLayerMask"u8, out var constant))
		{
			return 1u;
		}
		return (uint)((int)MathF.Round(constant.Value.X) & 0xFF);
	}

	public static bool TryResolve(in CookedRenderMaterial m, out DecalSurface s)
	{
		s = default;
		s.AlbedoMap = (s.AlphaMap = (s.SpecGlossMap = (s.NormalMap = -1)));
		s.Layers = ReceivingLayers(in m);
		s.LayersRead = true;
		s.ScaleOffset = new Vector4(1f, 1f, 0f, 0f);
		ReadOnlySpan<byte> shaderPath = m.String(m.Header.ShaderPath);
		if (IsMeshDecalShader(shaderPath))
		{
			s.Kind = DecalKind.Mesh;
			s.BlendFlags = (int)MathF.Round(Float(in m, "_DecalBlendFlags"u8, -1f));
			s.DepthBias = Float(in m, "_DepthBias"u8, -1f);
			s.Cutout = (int)MathF.Round(Float(in m, "_Mode"u8, 2f)) == 1;
			s.Cutoff = Float(in m, "_Cutoff"u8, 0.5f);
			return true;
		}
		if (ProjectorSurface.TryResolve(in m, out s.Projector))
		{
			s.Kind = DecalKind.Projector;
			return true;
		}
		if (!IsBoxDecalShader(shaderPath))
		{
			return false;
		}
		s.Kind = DecalKind.Box;
		if (m.HasKeyword("_DIFFUSE_ON"u8))
		{
			s.Flags |= DecalSurfaceFlags.Albedo;
		}
		if (m.HasKeyword("_NORMALS_ON"u8))
		{
			s.Flags |= DecalSurfaceFlags.Normals;
		}
		if (m.HasKeyword("_SPECGLOSS_ON"u8))
		{
			s.Flags |= DecalSurfaceFlags.Specular;
		}
		if (m.HasKeyword("_EMISSION_ON"u8))
		{
			s.Flags |= DecalSurfaceFlags.Emission;
		}
		if (m.HasKeyword("_ALPHASOURCE_ALPHA"u8))
		{
			s.Flags |= DecalSurfaceFlags.AlphaMap;
		}
		if (m.HasKeyword("_BIOMELAYER_ON"u8))
		{
			s.Flags |= DecalSurfaceFlags.BiomeTint;
		}
		if (Float(in m, "_UseVertUv"u8, 0f) > 0.5f)
		{
			s.Flags |= DecalSurfaceFlags.VertexUv;
		}
		s.Tint = ColourAlpha(in m, "_DiffuseTint"u8, Vector4.One);
		s.SpecGlossMult = ColourAlpha(in m, "_SpecGlossMult"u8, Vector4.One);
		s.Cutoff = Float(in m, "_Cutoff"u8, 0.5f);
		s.NormalCutoff = Float(in m, "_NormalCutoffThreshold"u8, 0f);
		s.NormalScale = Float(in m, "_BumpScale"u8, 1f);
		s.AlbedoMap = Image(in m, "_MainTex"u8);
		if (m.TryGetTexture("_MainTex"u8, out var texture) && texture.ScaleOffset != Vector4.Zero)
		{
			s.ScaleOffset = texture.ScaleOffset;
		}
		s.AlphaMap = Image(in m, "_AlphaTex"u8);
		s.SpecGlossMap = Image(in m, "_SpecGlossMap"u8);
		s.NormalMap = Image(in m, "_BumpMap"u8);
		if (s.AlphaMap < 0)
		{
			s.Flags &= ~DecalSurfaceFlags.AlphaMap;
		}
		return true;
	}

	private static int Image(in CookedRenderMaterial m, ReadOnlySpan<byte> name)
	{
		ReadOnlySpan<RenderMaterialTexture> textures = m.Textures;
		for (int i = 0; i < textures.Length; i++)
		{
			if (m.String(textures[i].Name).SequenceEqual(name))
			{
				if (textures[i].Source != MaterialTextureSource.Image || textures[i].Texture.IsEmpty)
				{
					return -1;
				}
				return i;
			}
		}
		return -1;
	}

	private static float Float(in CookedRenderMaterial m, ReadOnlySpan<byte> name, float fallback)
	{
		if (!m.TryGetConstant(name, out var constant))
		{
			return fallback;
		}
		return constant.Value.X;
	}

	private static Vector4 ColourAlpha(in CookedRenderMaterial m, ReadOnlySpan<byte> name, Vector4 fallback)
	{
		if (!m.TryGetConstant(name, out var constant))
		{
			return fallback;
		}
		return ShaderDeclarations.Decode(in m, name, constant.Value);
	}
}
