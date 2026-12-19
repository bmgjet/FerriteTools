using System;
using System.Numerics;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public struct StandardSurface
{
	public const string MetallicShaderPath = "Assets/Content/Shaders/Standard/Standard.shader";

	public const string SpecularShaderPath = "Assets/Content/Shaders/Standard/Standard-Specular.shader";

	public StandardWorkflow Workflow;

	public StandardSurfaceFlags Flags;

	public MaterialShaderFamily Family;

	public Vector4 BaseColor;

	public float AlphaCutoff;

	public float NormalScale;

	public Vector4 Specular;

	public float OcclusionStrength;

	public Vector3 Emission;

	public Vector4 DetailScaleOffset;

	public Vector3 DetailColor;

	public float DetailNormalScale;

	public int SurfaceMap;

	public int OcclusionMap;

	public int EmissionMap;

	public int DetailMask;

	public int DetailAlbedoMap;

	public int DetailNormalMap;

	public int BaseMap;

	public int NormalMap;

	public Vector3 TintBase1;

	public Vector3 TintBase2;

	public Vector3 TintColor1;

	public Vector3 TintColor2;

	public FoliageTintMask TintMask;

	public RustAdditions Rust;

	public uint RustBits;

	public RustMapIndices RustMaps;

	public Vector4 TypeParams;

	public Vector4 DetailExtra;

	public Vector4 DetailBlend;

	public Vector4 DetailBlendMaskScaleOffset;

	public Vector4 Wetness;

	public Vector4 Shore;

	public Vector4 Scroll;

	public Vector4 Layer0;

	public Vector4 Layer1;

	public Vector4 Layer2;

	public Vector4 LayerSpecular;

	public Vector4 VertexTerms;

	public OtherSurfaceFlags Other;

	public LayeredSurface Layers;

	public readonly VertexStreams Streams
	{
		get
		{
			if ((Other & OtherSurfaceFlags.Carving) != 0)
			{
				if (!CarvingValues.IsPumpkin((CarvingStyle)RustBits))
				{
					return VertexStreams.None;
				}
				return VertexStreams.Uv1;
			}
			VertexStreams vertexStreams = (VertexStreams)((((RustBits & 0x3F0F0000) != 0 || (Rust & RustAdditions.DiscoFloor) != 0) ? 1 : 0) | ((((RustBits | Layers.BaseStreams) & 0xF00000) != 0 || (Rust & RustAdditions.PaintLayer) != 0) ? 2 : 0));
			if ((Other & OtherSurfaceFlags.BlendLayers) != 0)
			{
				if ((Layers.Bits & 0xFC00) != 0)
				{
					vertexStreams |= VertexStreams.Color;
				}
				if ((Layers.Bits & 0x7F0000) != 0)
				{
					vertexStreams |= VertexStreams.Uv1;
				}
			}
			else if ((Other & OtherSurfaceFlags.TerrainLayer) != 0)
			{
				uint terrainSource = Layers.TerrainSource;
				if (terrainSource == 1 || terrainSource == 2)
				{
					vertexStreams |= VertexStreams.Color;
				}
				if ((Layers.Bits & 0x8000) != 0)
				{
					vertexStreams |= VertexStreams.Uv1;
				}
			}
			return vertexStreams;
		}
	}

	public readonly bool HasRust
	{
		get
		{
			if (Rust == RustAdditions.None)
			{
				return (RustBits & 0x3FFF4000) != 0;
			}
			return true;
		}
	}

	public readonly void TintPairs(out Vector3 base1, out Vector3 base2, out Vector3 color1, out Vector3 color2)
	{
		base1 = TintBase1;
		base2 = TintBase2;
		color1 = TintColor1;
		color2 = TintColor2;
		if (TintMask == FoliageTintMask.Black)
		{
			color1 = base1;
			color2 = base2;
		}
		else if (TintMask == FoliageTintMask.White)
		{
			base1 = color1;
			base2 = color2;
		}
	}

	public readonly Vector3 Tint(float key, float maskTexel)
	{
		return Vector3.Lerp(Vector3.Lerp(TintBase1, TintBase2, key), Vector3.Lerp(TintColor1, TintColor2, key), FoliageTint.MaskWeight(TintMask, maskTexel));
	}

	public static StandardWorkflow WorkflowOf(ReadOnlySpan<byte> shaderPath)
	{
		if (shaderPath.SequenceEqual("Assets/Content/Shaders/Standard/Standard.shader"u8))
		{
			return StandardWorkflow.Metallic;
		}
		if (shaderPath.SequenceEqual("Assets/Content/Shaders/Standard/Standard-Specular.shader"u8))
		{
			return StandardWorkflow.Specular;
		}
		if (shaderPath.SequenceEqual("Assets/Content/Shaders/Standard/Standard-Decal.shader"u8) || shaderPath.SequenceEqual("Assets/Content/Shaders/Standard/Standard-Decal-Poster.shader"u8))
		{
			return StandardWorkflow.Metallic;
		}
		if (shaderPath.SequenceEqual("Assets/Content/Shaders/Standard/Standard-Decal-Specular.shader"u8))
		{
			return StandardWorkflow.Specular;
		}
		return StandardWorkflow.None;
	}

	public static StandardWorkflow VariantWorkflowOf(ReadOnlySpan<byte> shaderPath)
	{
		if (!shaderPath.StartsWith("Assets/Content/Shaders/Standard/"u8) || !shaderPath.EndsWith(".shader"u8))
		{
			return StandardWorkflow.None;
		}
		int length = "Assets/Content/Shaders/Standard/".Length;
		int length2 = ".shader".Length;
		ReadOnlySpan<byte> span = shaderPath.Slice(length, shaderPath.Length - length2 - length);
		if (!span.StartsWith("Standard-Cloth"u8) && !span.StartsWith("Standard-Blend4Way"u8) && !span.StartsWith("Standard-BlendLayer"u8) && !span.StartsWith("Standard-TerrainBlend"u8) && !span.StartsWith("Standard-PackedMaskBlend"u8) && !span.StartsWith("Standard-Wind"u8))
		{
			return StandardWorkflow.None;
		}
		if (!span.EndsWith("-Specular"u8))
		{
			return StandardWorkflow.Metallic;
		}
		return StandardWorkflow.Specular;
	}

	public static bool TryResolve(in CookedRenderMaterial m, out StandardSurface s)
	{
		s = default;
		s.SurfaceMap = (s.OcclusionMap = (s.EmissionMap = (s.DetailMask = (s.DetailAlbedoMap = (s.DetailNormalMap = -1)))));
		s.ClearRust();
		StandardWorkflow standardWorkflow = WorkflowOf(m.String(m.Header.ShaderPath));
		bool flag = standardWorkflow == StandardWorkflow.None;
		if (flag)
		{
			standardWorkflow = VariantWorkflowOf(m.String(m.Header.ShaderPath));
		}
		if (standardWorkflow == StandardWorkflow.None)
		{
			return false;
		}
		Resolve(in m, standardWorkflow, flag, ref s);
		if (flag)
		{
			OtherSurface.ResolveLayers(in m, ref s);
		}
		return true;
	}

	internal static void Resolve(in CookedRenderMaterial m, StandardWorkflow workflow, bool variant, ref StandardSurface s)
	{
		s.Family = MaterialShaderFamily.Standard;
		if (workflow == StandardWorkflow.Metallic && Float(in m, "_MaterialType"u8, 0f) == 1f && m.HasKeyword("_MATERIALTYPE_SPECULAR_COLOR"u8))
		{
			workflow = StandardWorkflow.Specular;
		}
		s.Workflow = workflow;
		float w = Float(in m, "_Glossiness"u8, 0.5f);
		if (workflow == StandardWorkflow.Metallic)
		{
			s.SurfaceMap = Image(in m, "_MetallicGlossMap"u8);
			float num = Float(in m, "_Metallic"u8, 0f);
			if (variant && s.SurfaceMap < 0 && num >= 1f)
			{
				num = 0f;
			}
			s.Specular = new Vector4(num, 0f, 0f, w);
		}
		else
		{
			s.SurfaceMap = Image(in m, "_SpecGlossMap"u8);
			Vector3 value = Colour(in m, "_SpecColor"u8, new Vector3(Linear(0.2f)));
			if (variant && s.SurfaceMap < 0 && MathF.Min(value.X, MathF.Min(value.Y, value.Z)) >= 1f)
			{
				value = new Vector3(Linear(0.2f));
			}
			s.Specular = new Vector4(value, w);
		}
		s.OcclusionStrength = Float(in m, "_OcclusionStrength"u8, 1f);
		s.OcclusionMap = Image(in m, "_OcclusionMap"u8);
		if (s.OcclusionMap >= 0 && Float(in m, "_OcclusionUVSet"u8, 0f) == 1f)
		{
			s.Flags |= StandardSurfaceFlags.OcclusionOnUv1;
			s.RustBits |= 2097152u;
		}
		Vector3 vector = Colour(in m, "_EmissionColor"u8, Vector3.Zero);
		if (m.HasKeyword("_EMISSION"u8) && vector != Vector3.Zero)
		{
			s.Flags |= StandardSurfaceFlags.Emission;
			s.Emission = vector;
			s.EmissionMap = Image(in m, "_EmissionMap"u8);
			if (s.EmissionMap >= 0 && Float(in m, "_EmissionUVSec"u8, 0f) == 1f)
			{
				s.Flags |= StandardSurfaceFlags.EmissionOnUv1;
				s.RustBits |= 4194304u;
			}
		}
		if (((Float(in m, "_DetailLayer"u8, 0f) > 0.5f && m.HasKeyword("_DETAILLAYER_ON"u8)) || m.HasKeyword("_DETAIL_MULX2"u8)) && m.Family != MaterialFamily.Transparent)
		{
			if (Float(in m, "_UVSec"u8, 0f) == 1f)
			{
				s.Flags |= StandardSurfaceFlags.DetailOnUv1;
				s.RustBits |= 1048576u;
			}
			s.Flags |= StandardSurfaceFlags.Detail;
			if (Float(in m, "_DetailBlendType"u8, 0f) == 1f)
			{
				s.Flags |= StandardSurfaceFlags.DetailLerp;
			}
			s.DetailMask = Image(in m, "_DetailMask"u8);
			s.DetailAlbedoMap = Image(in m, "_DetailAlbedoMap"u8);
			s.DetailNormalMap = Image(in m, "_DetailNormalMap"u8);
			s.DetailScaleOffset = (m.TryGetTexture("_DetailAlbedoMap"u8, out var texture) ? texture.ScaleOffset : new Vector4(1f, 1f, 0f, 0f));
			s.DetailColor = Colour(in m, "_DetailColor"u8, Vector3.One);
			s.DetailNormalScale = Float(in m, "_DetailNormalMapScale"u8, 1f);
		}
		if (s.DetailScaleOffset == Vector4.Zero)
		{
			s.DetailScaleOffset = new Vector4(1f, 1f, 0f, 0f);
		}
		if (m.Family == MaterialFamily.Transparent)
		{
			s.Flags |= (StandardSurfaceFlags)((m.HasKeyword("_ALPHAPREMULTIPLY_ON"u8) || (Float(in m, "_Mode"u8, 0f) == 3f && !m.HasKeyword("_ALPHABLEND_ON"u8))) ? 1 : 2);
		}
		if (DecalSurface.IsMeshDecalShader(m.String(m.Header.ShaderPath)))
		{
			s.Flags |= StandardSurfaceFlags.MeshDecal;
		}
		if (Float(in m, "_TerrainLayer"u8, 1f) > 0.5f && m.HasKeyword("_TERRAINLAYER_ON"u8) && Image(in m, "_MainTex"u8) < 0)
		{
			s.Flags |= StandardSurfaceFlags.TerrainSurface;
		}
		if (!variant && (s.Flags & StandardSurfaceFlags.MeshDecal) == 0)
		{
			ResolveRust(in m, ref s);
		}
		else if ((s.Flags & StandardSurfaceFlags.MeshDecal) != 0)
		{
			ResolveVertexTerms(in m, ref s);
		}
		else if ((s.Flags & StandardSurfaceFlags.Detail) != 0)
		{
			float num2 = DetailFade(in m);
			if (num2 != 0f)
			{
				s.DetailExtra.W = num2;
				s.RustBits |= 24320u;
			}
		}
		if (variant && (s.Flags & StandardSurfaceFlags.MeshDecal) == 0 && ResolveColorize(in m, ref s) && (s.Flags & StandardSurfaceFlags.Detail) != 0)
		{
			s.RustBits |= 7936u;
		}
	}

	private static bool ResolveColorize(in CookedRenderMaterial m, ref StandardSurface s)
	{
		if (!m.HasKeyword("_COLORIZELAYER_ON"u8) || Float(in m, "_ColorizeLayer"u8, 0f) < 0.5f || (s.Rust & RustAdditions.LayerBlock) != 0)
		{
			return false;
		}
		int num = Image(in m, "_ColorizeMask"u8);
		if (num < 0)
		{
			return false;
		}
		Vector4 vector = ColorizeColour(in m, "_ColorizeColorR"u8, new Vector3(1f, 0f, 0f));
		Vector4 vector2 = ColorizeColour(in m, "_ColorizeColorG"u8, new Vector3(0f, 1f, 0f));
		Vector4 vector3 = ColorizeColour(in m, "_ColorizeColorB"u8, new Vector3(0f, 0f, 1f));
		Vector4 vector4 = ColorizeColour(in m, "_ColorizeColorA"u8, Vector3.One);
		if (IsNeutral(vector) && IsNeutral(vector2) && IsNeutral(vector3) && IsNeutral(vector4))
		{
			return false;
		}
		s.Rust |= RustAdditions.Colorize;
		s.RustMaps[6] = num;
		s.Layer0 = vector;
		s.Layer1 = vector2;
		s.Layer2 = vector3;
		s.LayerSpecular = vector4;
		return true;
		static bool IsNeutral(Vector4 c)
		{
			if (!(c.W <= 0f))
			{
				if (c.X >= 1f && c.Y >= 1f)
				{
					return c.Z >= 1f;
				}
				return false;
			}
			return true;
		}
	}

	private static Vector4 ColorizeColour(in CookedRenderMaterial m, ReadOnlySpan<byte> name, Vector3 fallback)
	{
		RenderMaterialConstant constant;
		return new Vector4(Colour(in m, name, fallback), m.TryGetConstant(name, out constant) ? Math.Clamp(constant.Value.W, 0f, 1f) : 0f);
	}

	public readonly Vector3 ColorizeTint(Vector4 mask)
	{
		return Vector3.Lerp(Vector3.Lerp(Vector3.Lerp(Vector3.Lerp(Vector3.One, new Vector3(Layer0.X, Layer0.Y, Layer0.Z), Math.Clamp(mask.X * Layer0.W, 0f, 1f)), new Vector3(Layer1.X, Layer1.Y, Layer1.Z), Math.Clamp(mask.Y * Layer1.W, 0f, 1f)), new Vector3(Layer2.X, Layer2.Y, Layer2.Z), Math.Clamp(mask.Z * Layer2.W, 0f, 1f)), new Vector3(LayerSpecular.X, LayerSpecular.Y, LayerSpecular.Z), Math.Clamp(mask.W * LayerSpecular.W, 0f, 1f));
	}

	internal static void ResolveDecalShader(in CookedRenderMaterial m, ref StandardSurface s, bool two)
	{
		float num = Float(in m, "_Glossiness"u8, 0.5f);
		if (num < 1f)
		{
			s.Workflow = StandardWorkflow.Metallic;
			s.SurfaceMap = -1;
			s.Specular = new Vector4(Float(in m, "_Metallic"u8, 0f), 0f, 0f, num);
		}
		if (two)
		{
			ResolvePaint(in m, ref s, "_Decal1Texture"u8, PaintValues(in m, "_Decal1Glossiness"u8, "_Decal1Metallic"u8, "_Decal1Saturation"u8, "_Decal1Smoothness"u8), "_Decal2Texture"u8, PaintValues(in m, "_Decal2Glossiness"u8, "_Decal2Metallic"u8, "_Decal2Saturation"u8, "_Decal2Smoothness"u8));
		}
		else
		{
			ResolvePaint(in m, ref s, "_DecalTexture"u8, PaintValues(in m, "_DecalGlossiness"u8, "_DecalMetalic"u8, "_DecalSaturation"u8, "_DecalSmoothness"u8));
		}
		if ((s.Flags & StandardSurfaceFlags.Detail) != 0)
		{
			s.RustBits |= 7936u;
		}
	}

	private static void ResolvePaint(in CookedRenderMaterial m, ref StandardSurface s, ReadOnlySpan<byte> texture, Vector4 values, ReadOnlySpan<byte> texture2 = default(ReadOnlySpan<byte>), Vector4 values2 = default(Vector4))
	{
		s.Rust |= RustAdditions.PaintLayer;
		s.RustMaps[6] = Image(in m, texture);
		s.Layer0 = ((m.TryGetTexture(texture, out var texture3) && texture3.ScaleOffset != Vector4.Zero) ? texture3.ScaleOffset : new Vector4(1f, 1f, 0f, 0f));
		s.Layer1 = values;
		if (!texture2.IsEmpty)
		{
			s.Rust |= RustAdditions.PaintLayer2;
			s.RustMaps[7] = Image(in m, texture2);
			s.Layer2 = values2;
		}
	}

	private static Vector4 PaintValues(in CookedRenderMaterial m, ReadOnlySpan<byte> glossiness, ReadOnlySpan<byte> metallic, ReadOnlySpan<byte> saturation, ReadOnlySpan<byte> normal)
	{
		return new Vector4(Math.Clamp(Float(in m, glossiness, 0f), 0f, 1f), Math.Clamp(Float(in m, metallic, 0f), 0f, 1f), MathF.Max(Float(in m, saturation, 1f), 0f), Math.Clamp(Float(in m, normal, 0f), 0f, 1f));
	}

	private static float DetailFade(in CookedRenderMaterial m)
	{
		RenderMaterialConstant constant;
		return 1f - Math.Clamp(m.TryGetConstant("_DetailColor"u8, out constant) ? constant.Value.W : 1f, 0f, 1f);
	}

	public void ClearRust()
	{
		BaseMap = (NormalMap = -1);
		Rust = RustAdditions.None;
		RustBits = 0u;
		for (int i = 0; i < 14; i++)
		{
			RustMaps[i] = -1;
		}
		TypeParams = Vector4.Zero;
		DetailExtra = new Vector4(0f, 0f, 1f, 0f);
		DetailBlend = new Vector4(1f, 1f, 0f, 0f);
		DetailBlendMaskScaleOffset = new Vector4(1f, 1f, 0f, 0f);
		Wetness = (Shore = (Scroll = (Layer0 = (Layer1 = (Layer2 = (LayerSpecular = (VertexTerms = Vector4.Zero)))))));
		Other = OtherSurfaceFlags.None;
		Layers = default;
	}

	private static void ResolveRust(in CookedRenderMaterial m, ref StandardSurface s)
	{
		bool flag = s.Workflow == StandardWorkflow.Metallic;
		float num = Float(in m, "_MaterialType"u8, 0f);
		if ((num == 2f && m.HasKeyword("_MATERIALTYPE_ANISOTROPIC"u8)) & flag)
		{
			s.Rust |= RustAdditions.Anisotropic;
			s.TypeParams = new Vector4(Math.Clamp(Float(in m, "_Anisotropy"u8, 0f), -1f, 1f), 0f, 0f, 0f);
			s.RustMaps[0] = Image(in m, "_AnisotropyMap"u8);
			s.RustMaps[1] = Image(in m, "_TangentMap"u8);
		}
		else if (num == 3f && m.HasKeyword("_MATERIALTYPE_TRANSMISSION"u8))
		{
			Vector3 vector = Colour(in m, "_TransmissionColor"u8, Vector3.Zero) * Float(in m, "_TransmissionScale"u8, 1f);
			if (vector != Vector3.Zero)
			{
				s.Rust |= RustAdditions.Transmission;
				s.TypeParams = new Vector4(vector, Float(in m, "_TransmissionMode"u8, 1f));
				s.RustMaps[0] = Image(in m, "_TransmissionMap"u8);
				s.RustMaps[1] = Image(in m, "_TransmissionMaskMap"u8);
			}
		}
		else if (num == 4f && m.HasKeyword("_MATERIALTYPE_SUBSURFACE_SCATTERING"u8))
		{
			s.Rust |= RustAdditions.Subsurface;
			s.TypeParams = new Vector4(Colour(in m, "_TransmissionColor"u8, Vector3.Zero) * Float(in m, "_TransmissionScale"u8, 1f), Float(in m, "_SubsurfaceScale"u8, 1f));
			s.RustMaps[0] = Image(in m, "_SubsurfaceMaskMap"u8);
			s.RustMaps[1] = Image(in m, "_TransmissionMap"u8);
			s.RustMaps[9] = Image(in m, "_TransmissionMaskMap"u8);
		}
		if ((s.Flags & StandardSurfaceFlags.Detail) != 0)
		{
			int num2 = (int)Float(in m, "_DetailBlendFlags"u8, -1f);
			uint num3 = ((num2 < 0) ? 31u : ((uint)(num2 & 0x1F)));
			s.RustBits |= num3 << 8;
			float num4 = Float(in m, "_DetailOverlaySmoothness"u8, 0f);
			float num5 = (flag ? Float(in m, "_DetailOverlayMetallic"u8, 0f) : Float(in m, "_DetailOverlaySpecular"u8, 0f));
			if (m.HasKeyword("_DETAIL_MATGLOSSMAP"u8))
			{
				s.RustMaps[2] = Image(in m, flag ? "_DetailMetallicGlossMap"u8 : "_DetailSpecGlossMap"u8);
			}
			if ((num4 != 0f || num5 != 0f) && (num3 & 0x18) != 0)
			{
				s.Rust |= RustAdditions.DetailSurface;
			}
			float num6 = DetailFade(in m);
			s.DetailExtra = new Vector4(num4, num5, Float(in m, "_DetailOcclusionStrength"u8, 1f), num6);
			if (num6 != 0f)
			{
				s.RustBits |= 16384u;
			}
			s.RustMaps[3] = Image(in m, "_DetailOcclusionMap"u8);
			if (s.RustMaps[3] >= 0 && (num3 & 4) != 0 && s.DetailExtra.Z > 0f)
			{
				s.Rust |= RustAdditions.DetailOcclusion;
			}
			else
			{
				s.RustMaps[3] = -1;
			}
			float num7 = Float(in m, "_DetailBlendMaskUVSet"u8, 0f);
			bool flag2 = Float(in m, "_DetailBlendMaskVertexSource"u8, 0f) == 1f;
			if (m.HasKeyword("_DETAIL_ADDITIONAL_BLEND_SETTINGS_ON"u8) && (flag2 || num7 == 0f || num7 == 1f))
			{
				int num8 = (flag2 ? (-1) : Image(in m, "_DetailBlendMaskMap"u8));
				s.Rust |= RustAdditions.DetailBlendMask;
				s.RustMaps[4] = num8;
				if (flag2)
				{
					s.RustBits |= 536870912u;
				}
				else if (num7 == 1f && num8 >= 0)
				{
					s.RustBits |= 8388608u;
				}
				Vector4 vector2 = (m.TryGetConstant("_DetailBlendMaskTilingOffset"u8, out var constant) ? constant.Value : new Vector4(1f, 1f, 0f, 0f));
				s.DetailBlendMaskScaleOffset = ((vector2 == Vector4.Zero) ? new Vector4(1f, 1f, 0f, 0f) : vector2);
				s.DetailBlend.X = Float(in m, "_DetailBlendFactor"u8, 8f);
				s.DetailBlend.Y = Float(in m, "_DetailBlendFalloff"u8, 1f);
				if (Float(in m, "_DetailBlendMaskMapInvert"u8, 0f) != 0f)
				{
					s.RustBits |= 8192u;
				}
			}
			if (m.TryGetConstant("_DetailAlbedoMapScroll"u8, out var constant2) && (constant2.Value.X != 0f || constant2.Value.Y != 0f))
			{
				s.Rust |= RustAdditions.DetailScroll;
				s.DetailBlend.Z = constant2.Value.X;
				s.DetailBlend.W = constant2.Value.Y;
			}
			if (num3 != 31)
			{
				s.RustBits |= 16384u;
			}
			uint num9 = VertexMode(in m, "_DetailApplyVertexColor"u8, "_DetailApplyVertexColorStrength"u8, out var value);
			uint num10 = VertexMode(in m, "_DetailApplyVertexAlpha"u8, "_DetailApplyVertexAlphaStrength"u8, out var value2);
			s.RustBits |= (num9 << 24) | (num10 << 26);
			if (num10 != 0 && Float(in m, "_DetailApplyVertexAlphaToMask"u8, 1f) > 0.5f)
			{
				s.RustBits |= 268435456u;
			}
			else if (num10 == 0 && Float(in m, "_DetailApplyVertexAlphaToMask"u8, 0f) > 0.5f)
			{
				s.RustBits |= 268435456u;
				value2 = Math.Clamp(Float(in m, "_DetailApplyVertexAlphaStrength"u8, 1f), 0f, 1f);
			}
			s.VertexTerms.Z = value;
			s.VertexTerms.W = value2;
		}
		ResolveVertexTerms(in m, ref s);
		if (m.HasKeyword("_DECAL_LAYER1AND2_ON"u8))
		{
			ResolvePaint(in m, ref s, "_Decal1Texture"u8, PaintValues(in m, "_DecalGlossiness1"u8, "_DecalMetallic1"u8, "_DecalSaturation1"u8, "_DecalNormalSmoothness1"u8), "_Decal2Texture"u8, PaintValues(in m, "_DecalGlossiness2"u8, "_DecalMetallic2"u8, "_DecalSaturation2"u8, "_DecalNormalSmoothness2"u8));
		}
		if (m.HasKeyword("_PARTICLELAYER_ON"u8) && Float(in m, "_ParticleLayer"u8, 1f) > 0.5f && (s.Rust & RustAdditions.LayerBlock) == 0)
		{
			s.Rust |= RustAdditions.ParticleLayer;
			s.Layer0 = new Vector4(Colour(in m, "_ParticleLayer_AlbedoColor"u8, Vector3.One), Float(in m, "_ParticleLayer_Glossiness"u8, 0.5f));
			Vector3 value3 = (m.TryGetConstant("_ParticleLayer_WorldDirection"u8, out var constant3) ? new Vector3(constant3.Value.X, constant3.Value.Y, constant3.Value.Z) : Vector3.UnitY);
			s.Layer1 = new Vector4(value3, Float(in m, "_ParticleLayer_MapTiling"u8, 0.02f));
			s.Layer2 = new Vector4(Float(in m, "_ParticleLayer_BlendFactor"u8, 0.2f), Float(in m, "_ParticleLayer_BlendFalloff"u8, 4.5f), Float(in m, "_ParticleLayer_Thickness"u8, 0.2f), Float(in m, "_ParticleLayer_NormalScale"u8, 1f));
			s.Scroll.W = Float(in m, "_ParticleLayer_Metallic"u8, 0f);
			s.RustMaps[6] = Image(in m, "_ParticleLayer_AlbedoMap"u8);
			s.RustMaps[7] = Image(in m, "_ParticleLayer_NormalMap"u8);
			s.RustMaps[8] = Image(in m, flag ? "_ParticleLayer_MetallicGlossMap"u8 : "_ParticleLayer_SpecGlossMap"u8);
			if (!flag)
			{
				s.Rust |= RustAdditions.LayerSpecular;
				s.LayerSpecular = new Vector4(Colour(in m, "_ParticleLayer_SpecColor"u8, new Vector3(Linear(0.2f))), 0f);
			}
		}
		if (m.HasKeyword("_BIOMELAYER_ON"u8) && Float(in m, "_BiomeLayer"u8, 1f) > 0.5f)
		{
			s.Rust |= RustAdditions.BiomeTint;
			s.RustBits |= (uint)Math.Clamp((int)Float(in m, "_BiomeLayer_TintSplatIndex"u8, 0f), 0, 7);
			s.RustMaps[5] = Image(in m, "_BiomeLayer_TintMask"u8);
		}
		float num11 = Float(in m, "_WetnessLayer_Wetness"u8, 1f);
		if (Float(in m, "_WetnessLayer"u8, 0f) > 0.5f && num11 > 0f)
		{
			s.Rust |= RustAdditions.Wetness;
			s.Wetness = new Vector4(Math.Clamp(num11, 0f, 1f), Float(in m, "_WetnessLayer_WetAlbedoScale"u8, 0.7f), Float(in m, "_WetnessLayer_WetSmoothness"u8, 0.7f), 0f);
		}
		if (m.HasKeyword("_SHOREWETNESSLAYER_ON"u8) && Float(in m, "_ShoreWetnessLayer"u8, 1f) > 0.5f)
		{
			s.Rust |= RustAdditions.ShoreWetness;
			s.Wetness.W = MathF.Max(Float(in m, "_ShoreWetnessLayer_Range"u8, 5f), 0.001f);
			s.Shore = new Vector4(Float(in m, "_ShoreWetnessLayer_BlendFactor"u8, 2f), Float(in m, "_ShoreWetnessLayer_BlendFalloff"u8, 2f), Float(in m, "_ShoreWetnessLayer_WetAlbedoScale"u8, 0.8f), Float(in m, "_ShoreWetnessLayer_WetSmoothness"u8, 0.85f));
		}
		if (Float(in m, "_AlphaDither"u8, 0f) > 0.5f && m.Family == MaterialFamily.AlphaTested)
		{
			s.Rust |= RustAdditions.AlphaDither;
		}
		if (m.TryGetConstant("_MainTexScroll"u8, out var constant4) && (constant4.Value.X != 0f || constant4.Value.Y != 0f))
		{
			s.Rust |= RustAdditions.MainScroll;
			s.Scroll.X = constant4.Value.X;
			s.Scroll.Y = constant4.Value.Y;
			if (Float(in m, "_OffsetEmissionOnly"u8, 0f) > 0.5f)
			{
				s.Rust |= RustAdditions.ScrollEmissionOnly;
			}
		}
		if ((s.Flags & StandardSurfaceFlags.Emission) != 0)
		{
			int num12 = (int)Float(in m, "_EmissionMode"u8, 0f);
			bool flag3 = (num12 == 2 && m.HasKeyword("_EMISSIONMODE_BLINK"u8)) || (num12 == 3 && m.HasKeyword("_EMISSIONMODE_BLINKANDSCROLL"u8));
			bool flag4 = (num12 == 1 && m.HasKeyword("_EMISSIONMODE_SCROLL"u8)) || (num12 == 3 && m.HasKeyword("_EMISSIONMODE_BLINKANDSCROLL"u8));
			bool flag5 = m.HasKeyword("_INDEPENDENT_EMISSION_TILING_OFFSET"u8) && s.EmissionMap >= 0;
			if ((flag3 | flag4 | flag5) && (s.Rust & RustAdditions.LayerBlock) == 0)
			{
				if (flag3)
				{
					s.Rust |= RustAdditions.EmissionBlink;
					s.Layer0 = new Vector4(Float(in m, "_EmissionBlinkFrequency"u8, 0f), Float(in m, "_EmissionBlinkMin"u8, 0f), Float(in m, "_EmissionBlinkMax"u8, 1f), Float(in m, "_EmissionBlinkPower"u8, 1f));
				}
				if (flag4)
				{
					s.Rust |= RustAdditions.EmissionScroll;
					Vector4 vector3 = (m.TryGetConstant("_EmissionScrollVelocity"u8, out var constant5) ? constant5.Value : Vector4.Zero);
					Vector4 vector4 = (m.TryGetConstant("_EmissionMaskScrollVelocity"u8, out var constant6) ? constant6.Value : Vector4.Zero);
					s.Layer1 = new Vector4(vector3.X, vector3.Y, vector4.X, vector4.Y);
				}
				if (flag5 && m.TryGetTexture("_EmissionMap"u8, out var texture))
				{
					s.Rust |= RustAdditions.EmissionOwnTiling;
					s.Layer2 = ((texture.ScaleOffset == Vector4.Zero) ? new Vector4(1f, 1f, 0f, 0f) : texture.ScaleOffset);
				}
			}
			int num13 = Image(in m, "_EmissionMask"u8);
			if (num13 >= 0 && s.RustMaps[5] < 0)
			{
				s.Rust |= RustAdditions.EmissionMask;
				s.RustMaps[5] = num13;
			}
			float num14 = ((Float(in m, "_EmissionFresnel"u8, 0f) > 0.5f) ? Float(in m, "_EmissionFresnelPower"u8, 1f) : 0f);
			if (num14 > 0f)
			{
				s.Rust |= RustAdditions.EmissionFresnel;
				if (Float(in m, "_EmissionFresnelInvert"u8, 0f) > 0.5f)
				{
					s.Rust |= RustAdditions.EmissionFresnelInvert;
				}
				s.Scroll.Z = num14;
			}
		}
		int num15 = (int)MathF.Round(Float(in m, "_Refraction"u8, 0f));
		if (num15 >= 1 && num15 <= 3 && m.Family == MaterialFamily.Transparent && (s.Rust & RustAdditions.LayerBlock) == 0)
		{
			s.Rust |= RustAdditions.Refraction;
			s.RustBits |= (uint)(num15 << 4);
			s.Layer0 = new Vector4(Colour(in m, "_TransmittanceColor"u8, Vector3.One), MathF.Max(Float(in m, "_ATDistance"u8, 1f), 0.001f));
			s.Layer1 = new Vector4(MathF.Max(Float(in m, "_Ior"u8, 1.5f), 1f), MathF.Max(Float(in m, "_Thickness"u8, 1f), 0f), 0f, 0f);
		}
		int num16 = Image(in m, "_ReliefMap"u8);
		if (m.HasKeyword("_RELIEF"u8) && num16 >= 0 && (s.Rust & RustAdditions.LayerBlock) == 0)
		{
			s.Rust |= RustAdditions.Relief;
			s.RustMaps[6] = num16;
			s.Layer0 = new Vector4(Float(in m, "_ReliefScale"u8, 0.15f), 0f, 0f, 0f);
		}
		ResolveColorize(in m, ref s);
	}

	private static void ResolveVertexTerms(in CookedRenderMaterial m, ref StandardSurface s)
	{
		uint num = VertexMode(in m, "_ApplyVertexColor"u8, "_ApplyVertexColorStrength"u8, out var value);
		uint num2 = VertexMode(in m, "_ApplyVertexAlpha"u8, "_ApplyVertexAlphaStrength"u8, out var value2);
		s.RustBits |= (num << 16) | (num2 << 18);
		s.VertexTerms.X = value;
		s.VertexTerms.Y = value2;
	}

	private static uint VertexMode(in CookedRenderMaterial m, ReadOnlySpan<byte> mode, ReadOnlySpan<byte> strength, out float value)
	{
		int num = (int)MathF.Round(Float(in m, mode, 0f));
		value = Math.Clamp(Float(in m, strength, 1f), 0f, 1f);
		if ((num != 1 && num != 2) || value <= 0f)
		{
			value = 0f;
			return 0u;
		}
		return (uint)num;
	}

	internal static int Image(in CookedRenderMaterial m, ReadOnlySpan<byte> name)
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

	internal static float Float(in CookedRenderMaterial m, ReadOnlySpan<byte> name, float fallback)
	{
		if (!m.TryGetConstant(name, out var constant))
		{
			return fallback;
		}
		return constant.Value.X;
	}

	internal static Vector3 Colour(in CookedRenderMaterial m, ReadOnlySpan<byte> name, Vector3 fallback)
	{
		if (!m.TryGetConstant(name, out var constant))
		{
			return fallback;
		}
		Vector4 vector = ShaderDeclarations.Decode(in m, name, constant.Value);
		return new Vector3(vector.X, vector.Y, vector.Z);
	}

	public static float Linear(float c)
	{
		if (!(c <= 0.04045f))
		{
			return MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
		}
		return MathF.Max(c, 0f) / 12.92f;
	}

	public static float Encoded(float c)
	{
		if (!(c <= 0.0031308f))
		{
			return 1.055f * MathF.Pow(c, 5f / 12f) - 0.055f;
		}
		return MathF.Max(c, 0f) * 12.92f;
	}
}
