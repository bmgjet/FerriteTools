using System;
using System.Numerics;

namespace Ferrite.Content;

public static class MaterialSurface
{
	public const string FoliageShaderPath = "Assets/Content/Shaders/Standard/Foliage.shader";

	public const string FoliageBillboardShaderPath = "Assets/Content/Shaders/Standard/Foliage-Billboard.shader";

	public const string SkinShaderPath = "Assets/Content/Shaders/Standard/Skin.shader";

	public const string HairShaderPath = "Assets/Content/Shaders/Standard/Hair.shader";

	public static MaterialShaderFamily FamilyOf(ReadOnlySpan<byte> path)
	{
		if (StandardSurface.WorkflowOf(path) != StandardWorkflow.None || StandardSurface.VariantWorkflowOf(path) != StandardWorkflow.None)
		{
			return MaterialShaderFamily.Standard;
		}
		if (path.SequenceEqual("Assets/Content/Shaders/Standard/Foliage.shader"u8) || path.SequenceEqual("Assets/Content/Shaders/Standard/Foliage-Billboard.shader"u8))
		{
			return MaterialShaderFamily.Foliage;
		}
		if (path.SequenceEqual("Assets/Content/Shaders/Standard/Skin.shader"u8))
		{
			return MaterialShaderFamily.Skin;
		}
		if (path.SequenceEqual("Assets/Content/Shaders/Standard/Hair.shader"u8))
		{
			return MaterialShaderFamily.Hair;
		}
		return MaterialShaderFamily.Other;
	}

	public static bool IsLitSurface(ReadOnlySpan<byte> path)
	{
		if (FamilyOf(path) == MaterialShaderFamily.Other)
		{
			return OtherSurface.IsSurface(OtherSurface.KindOf(path));
		}
		return true;
	}

	public static bool TryResolve(in CookedRenderMaterial m, out StandardSurface s)
	{
		if (StandardSurface.TryResolve(in m, out s))
		{
			return true;
		}
		s = default;
		s.SurfaceMap = (s.OcclusionMap = (s.EmissionMap = (s.DetailMask = (s.DetailAlbedoMap = (s.DetailNormalMap = -1)))));
		s.ClearRust();
		s.DetailScaleOffset = new Vector4(1f, 1f, 0f, 0f);
		switch (FamilyOf(m.String(m.Header.ShaderPath)))
		{
		case MaterialShaderFamily.Foliage:
			Foliage(in m, ref s);
			return true;
		case MaterialShaderFamily.Skin:
			Skin(in m, ref s);
			return true;
		case MaterialShaderFamily.Hair:
			Hair(in m, ref s);
			return true;
		default:
			return OtherSurface.TryResolve(in m, out s);
		}
	}

	private static void Foliage(in CookedRenderMaterial m, ref StandardSurface s)
	{
		s.Family = MaterialShaderFamily.Foliage;
		s.Flags = StandardSurfaceFlags.OwnBaseColor | StandardSurfaceFlags.OwnAlphaCutoff | StandardSurfaceFlags.OwnNormalScale;
		if (m.String(m.Header.ShaderPath).SequenceEqual("Assets/Content/Shaders/Standard/Foliage-Billboard.shader"u8))
		{
			s.Flags |= StandardSurfaceFlags.Billboard;
		}
		Vector3 vector = StandardSurface.Colour(in m, "_BaseColor"u8, Vector3.One);
		s.BaseColor = new Vector4(StandardSurface.Encoded(vector.X), StandardSurface.Encoded(vector.Y), StandardSurface.Encoded(vector.Z), 1f);
		s.AlphaCutoff = StandardSurface.Float(in m, "_OpacityMaskClip"u8, 0.33f);
		s.NormalScale = StandardSurface.Float(in m, "_NormalScale"u8, 1f);
		s.SurfaceMap = StandardSurface.Image(in m, "_TranslucencyMap"u8);
		bool flag = (s.Flags & StandardSurfaceFlags.Billboard) == 0 && StandardSurface.Float(in m, "_TwoSided"u8, 1f) < 0.5f;
		s.Specular = new Vector4(StandardSurface.Float(in m, "_Specular"u8, 0.05f), StandardSurface.Float(in m, "_Roughness"u8, 1f), flag ? 1 : 0, 0f);
		s.Emission = StandardSurface.Colour(in m, "_Translucency"u8, Vector3.One);
		if (StandardSurface.Float(in m, "_TintEnabled"u8, 0f) > 0.5f)
		{
			s.Flags |= StandardSurfaceFlags.Tint;
			s.TintBase1 = StandardSurface.Colour(in m, "_TintBase1"u8, Vector3.One);
			s.TintBase2 = StandardSurface.Colour(in m, "_TintBase2"u8, Vector3.One);
			s.TintColor1 = StandardSurface.Colour(in m, "_TintColor1"u8, Vector3.One);
			s.TintColor2 = StandardSurface.Colour(in m, "_TintColor2"u8, Vector3.One);
			s.TintMask = FoliageTint.SourceOf(in m);
			if (s.TintMask == FoliageTintMask.Texture)
			{
				s.OcclusionMap = StandardSurface.Image(in m, "_TintMask"u8);
			}
		}
		if (StandardSurface.Float(in m, "_WindEnabled"u8, 0f) > 0.5f && m.HasKeyword("_WINDENABLED_ON"u8))
		{
			s.Flags |= StandardSurfaceFlags.Wind;
			s.DetailScaleOffset = new Vector4(StandardSurface.Float(in m, "_WindFlutterFrequency"u8, 0.33f), StandardSurface.Float(in m, "_WindFlutterAmplitude"u8, 0.1f), StandardSurface.Float(in m, "_WindBranchFrequency"u8, 0.33f), StandardSurface.Float(in m, "_WindBranchAmplitude"u8, 0.05f));
			s.DetailColor = new Vector3(StandardSurface.Float(in m, "_WindHeightBendFrequency"u8, 0.16f), StandardSurface.Float(in m, "_WindHeightBendAmplitude"u8, 0.01f), StandardSurface.Float(in m, "_WindHeightBendDirAdherence"u8, 0.01f));
			s.DetailNormalScale = StandardSurface.Float(in m, "_WindHeightBendExponent"u8, 0.5f);
		}
	}

	private static void Skin(in CookedRenderMaterial m, ref StandardSurface s)
	{
		s.Family = MaterialShaderFamily.Skin;
		s.SurfaceMap = StandardSurface.Image(in m, "_SpecularMap"u8);
		s.OcclusionMap = StandardSurface.Image(in m, "_ScatterMap"u8);
		s.DetailNormalMap = StandardSurface.Image(in m, "_DetailNormalMap"u8);
		float num = StandardSurface.Float(in m, "_DetailScale"u8, 15f);
		s.DetailScaleOffset = new Vector4(num, num, 0f, 0f);
		s.DetailNormalScale = ((s.DetailNormalMap >= 0) ? StandardSurface.Float(in m, "_DetailAmount"u8, 0.3f) : 0f);
		s.Specular = new Vector4(StandardSurface.Float(in m, "_SpecularMin"u8, 0f), StandardSurface.Float(in m, "_SpecularMax"u8, 6f), StandardSurface.Float(in m, "_Roughness"u8, 1f), StandardSurface.Float(in m, "_BaseColorBrightness"u8, 0.6f));
		float z = -1f;
		if (StandardSurface.Float(in m, "_HairEnabled"u8, 0f) > 0.5f)
		{
			s.DetailMask = StandardSurface.Image(in m, "_HairPackedMapUV1"u8);
			s.DetailColor = StandardSurface.Colour(in m, "_HairBaseColorUV1"u8, new Vector3(0.0508761f));
			z = (m.TryGetConstant("_HairBaseColorUV1"u8, out var constant) ? Math.Clamp(constant.Value.W, 0f, 1f) : 1f);
		}
		s.Emission = new Vector3(StandardSurface.Float(in m, "_ScatterMin"u8, 0f), StandardSurface.Float(in m, "_ScatterMax"u8, 1f), z);
		s.OcclusionStrength = StandardSurface.Float(in m, "_OcclusionStrength"u8, 1f);
		s.Flags = StandardSurfaceFlags.OwnNormalScale;
		s.NormalScale = 1f;
		int num2 = (m.HasKeyword("_TATTOOIRRITATIONSPREAD_HIGH"u8) ? 9 : (m.HasKeyword("_TATTOOIRRITATIONSPREAD_LOW"u8) ? 5 : 0));
		s.Layer0 = new Vector4(0f, Math.Clamp(StandardSurface.Float(in m, "_TattooInkOpacity"u8, 1f), 0f, 1f), MathF.Max(StandardSurface.Float(in m, "_TattooIrritationSpreadRadius"u8, 4f), 0f), num2);
		Vector4 vector = (m.TryGetConstant("_TattooAgedInkColor"u8, out var constant2) ? constant2.Value : new Vector4(0.2156863f, 150f / 255f, 189f / 255f, 1f));
		s.Layer1 = new Vector4(StandardSurface.Linear(vector.X), StandardSurface.Linear(vector.Y), StandardSurface.Linear(vector.Z), StandardSurface.Float(in m, "_TattooAgedInkTint"u8, 0.625f));
		s.Layer2 = new Vector4(StandardSurface.Float(in m, "_TattooAgedInkDesaturation"u8, 0.5f), StandardSurface.Float(in m, "_TattooAgedInkRampStart"u8, 0f), StandardSurface.Float(in m, "_TattooAgedInkRampEnd"u8, 0.133f), (StandardSurface.Float(in m, "_TattooUv1"u8, 0f) > 0.5f) ? 1 : 0);
		s.LayerSpecular = new Vector4(MathF.Max(StandardSurface.Float(in m, "_TattooIrritationSpreadGain"u8, 1.2f), 0f), 0f, 0f, Math.Clamp(StandardSurface.Float(in m, "_TattooLightInkOpacity"u8, 0.8f), 0f, 1f));
		Vector4 vector2 = (m.TryGetConstant("_TattooIrritationColor"u8, out var constant3) ? constant3.Value : new Vector4(186f / 255f, 16f / 255f, 32f / 255f, 1f));
		s.TypeParams = new Vector4(vector2.X, vector2.Y, vector2.Z, Math.Clamp(StandardSurface.Float(in m, "_TattooIrritationOpacity"u8, 0.669f), 0f, 1f));
	}

	private static void Hair(in CookedRenderMaterial m, ref StandardSurface s)
	{
		s.Family = MaterialShaderFamily.Hair;
		s.Flags = StandardSurfaceFlags.OwnBaseColor | StandardSurfaceFlags.OwnAlphaCutoff | StandardSurfaceFlags.OwnNormalScale | StandardSurfaceFlags.AlphaTested;
		Vector3 vector = StandardSurface.Colour(in m, "_TipColor"u8, new Vector3(0.109804f, 0.07451f, 0.05098f));
		float num = MathF.Max(StandardSurface.Float(in m, "_Brightness"u8, 1f), 0f);
		s.BaseColor = new Vector4(vector * num, 1f);
		s.Emission = StandardSurface.Colour(in m, "_RootColor"u8, new Vector3(0.1098041f, 0.07451f, 0.047059f)) * num;
		s.OcclusionMap = StandardSurface.Image(in m, "_CompositeMap"u8);
		s.DetailColor = new Vector3(MathF.Max(StandardSurface.Float(in m, "_TipPower"u8, 1f), 0f), 0f, 0f);
		s.AlphaCutoff = StandardSurface.Float(in m, "_OpacityMaskClip"u8, 0.333f);
		s.NormalScale = 1f;
		s.SurfaceMap = StandardSurface.Image(in m, "_FlowMap"u8);
		s.Specular = new Vector4(StandardSurface.Float(in m, "_HairSpecular"u8, 0.2f), StandardSurface.Float(in m, "_HairRoughness"u8, 0.4f), StandardSurface.Float(in m, "_Scatter"u8, 1f), MathF.Max(StandardSurface.Float(in m, "_RandomValueVariation"u8, 0.25f), 0f));
		s.OcclusionStrength = StandardSurface.Float(in m, "_OcclusionAmtRootTip"u8, 0.8f);
		Vector4 vector2 = (m.TryGetConstant("_Tangent"u8, out var constant) ? constant.Value : new Vector4(0f, -1f, 0f, 0f));
		float z = (m.TryGetConstant("_TangentA"u8, out var constant2) ? constant2.Value.Z : 0.3f);
		float w = (m.TryGetConstant("_TangentB"u8, out var constant3) ? constant3.Value.Z : (-0.3f));
		s.DetailScaleOffset = new Vector4(vector2.X, vector2.Y, z, w);
	}
}
