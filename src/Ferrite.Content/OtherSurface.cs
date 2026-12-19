using System;
using System.Numerics;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public static class OtherSurface
{
	public const long UnlitParticleShader = 211L;

	public const int TerrainSplat0Slot = 6;

	public const int TerrainSplat1Slot = 7;

	public const int TerrainBiomeSlot = 8;

	public const float DefaultFlareMultiplier = 1f;

	public const float VeilShare = 0.09f;

	public const float LensingIntensity = 0.02f;

	public static bool FurShells = EnvironmentSwitches.Get("FERRITE_FUR") != "0";

	public static bool BlendLayersByVertexColour = true;

	public static bool TerrainLayerByDirection = true;

	public static bool TerrainLayerByVertex = true;

	private static readonly AssetGuid IceSheetsBaked = AssetGuid.Parse("81318b8228876164abee51db59ce0c44");

	private static readonly AssetGuid ShoreIce = AssetGuid.Parse("52e15f4ce5dabef4db82b6efa67e423a");

	private static ReadOnlySpan<byte> TodSkyShaders => "Assets/Standard Assets/Third Party/Time of Day/Assets/Shaders/"u8;

	public static bool IsZoneWall(ReadOnlySpan<byte> path)
	{
		return path.SequenceEqual("Assets/Content/Effects/BRZone/BRZone.shader"u8);
	}

	public static OtherKind KindOf(ReadOnlySpan<byte> path)
	{
		int num = path.LastIndexOf((byte)47);
		ReadOnlySpan<byte> readOnlySpan = path.Slice(num + 1);
		if (path.StartsWith("Assets/Content/Developer/devDebugHighlight"u8) || path.StartsWith("Assets/Content/Developer/devNoZ"u8) || path.StartsWith("Assets/Scripts/Debugging/"u8) || path.StartsWith("Assets/Content/Shaders/Tools/"u8) || path.StartsWith("Assets/Content/Shaders/GL/"u8) || path.StartsWith("Assets/Scripts/ImageEffects/"u8) || path.StartsWith("Assets/Content/Image Effects/"u8) || path.StartsWith("Assets/Content/Shaders/Terrain/TerrainHole"u8) || readOnlySpan.SequenceEqual("WaterDepthMask.shader"u8) || readOnlySpan.StartsWith("FoliageDisplace"u8) || readOnlySpan.SequenceEqual("DeferredNormalsOnly.shader"u8) || readOnlySpan.SequenceEqual("ForegroundFog.shader"u8) || readOnlySpan.SequenceEqual("CloudDisplay.shader"u8) || readOnlySpan.SequenceEqual("ProjectorCausticsScroll.shader"u8) || readOnlySpan.StartsWith("UIBackgroundBlur"u8) || readOnlySpan.SequenceEqual("OptimisedBlur.shader"u8) || readOnlySpan.SequenceEqual("UIBlurredSprite.shader"u8) || path.StartsWith(TodSkyShaders) || IsZoneWall(path))
		{
			return OtherKind.Hidden;
		}
		if (readOnlySpan.SequenceEqual("Standard-Terrain.shader"u8))
		{
			return OtherKind.TerrainMesh;
		}
		if (readOnlySpan.SequenceEqual("CritterMovement.shader"u8) || readOnlySpan.SequenceEqual("EnvironmentFishCritter.shader"u8) || readOnlySpan.SequenceEqual("CritterJellyfish.shader"u8))
		{
			return OtherKind.Critter;
		}
		if (readOnlySpan.SequenceEqual("Wire.shader"u8))
		{
			return OtherKind.Wire;
		}
		if (readOnlySpan.SequenceEqual("RustFlare.shader"u8) || readOnlySpan.SequenceEqual("RustFlareOrb.shader"u8))
		{
			return OtherKind.Flare;
		}
		if (readOnlySpan.StartsWith("pixelate"u8) && path.StartsWith("Assets/Content/Shaders/FX/"u8))
		{
			return OtherKind.Pixelate;
		}
		if (readOnlySpan.StartsWith("TMP_SDF"u8) && path.StartsWith("Assets/TextMesh Pro/"u8))
		{
			return OtherKind.SdfText;
		}
		if (readOnlySpan.SequenceEqual("screenImageShader.shader"u8) || readOnlySpan.SequenceEqual("screenInterferenceShader.shader"u8) || readOnlySpan.SequenceEqual("UI-Pixelate.shader"u8))
		{
			return OtherKind.Screen;
		}
		if (readOnlySpan.StartsWith("Cliff"u8) && path.StartsWith("Assets/Content/Shaders/Nature/"u8))
		{
			return OtherKind.Cliff;
		}
		if (readOnlySpan.SequenceEqual("Generic.shader"u8))
		{
			return OtherKind.Lit;
		}
		if (readOnlySpan.SequenceEqual("DiscoFloorShader.shader"u8))
		{
			return OtherKind.DiscoFloor;
		}
		if (readOnlySpan.SequenceEqual("NeonSign.shader"u8))
		{
			return OtherKind.Neon;
		}
		if (CarvingStyleOf(readOnlySpan) != CarvingStyle.None)
		{
			return OtherKind.Carving;
		}
		if (readOnlySpan.SequenceEqual("AnimalFur.shader"u8))
		{
			if (!FurShells)
			{
				return OtherKind.Lit;
			}
			return OtherKind.Fur;
		}
		if (readOnlySpan.StartsWith("Standard Refraction"u8) || readOnlySpan.SequenceEqual("TransparentWithDetail.shader"u8) || readOnlySpan.SequenceEqual("GlassTransparent.shader"u8) || readOnlySpan.SequenceEqual("Simple Water.shader"u8) || readOnlySpan.SequenceEqual("Mirror Simple Water.shader"u8) || readOnlySpan.SequenceEqual("WaterWindow.shader"u8))
		{
			return OtherKind.Glass;
		}
		if (readOnlySpan.SequenceEqual("Lightbulb.shader"u8) || readOnlySpan.SequenceEqual("XMasLight.shader"u8) || readOnlySpan.SequenceEqual("Standard-SpecularGlare.shader"u8) || readOnlySpan.SequenceEqual("CarvablePumpkinInterior.shader"u8))
		{
			return OtherKind.Emissive;
		}
		if (readOnlySpan.SequenceEqual("Standard Impact Glass.shader"u8))
		{
			return OtherKind.Standard;
		}
		if (readOnlySpan.SequenceEqual("StandardWithDecal.shader"u8) || readOnlySpan.SequenceEqual("StandardWithTwoDecal.shader"u8) || readOnlySpan.SequenceEqual("Standard-Livestock.shader"u8) || readOnlySpan.SequenceEqual("mirror.shader"u8) || readOnlySpan.SequenceEqual("PaintballPellets.shader"u8) || readOnlySpan.SequenceEqual("Standard-SnowArea.shader"u8) || readOnlySpan.SequenceEqual("FloatingIceSheets.shader"u8) || readOnlySpan.SequenceEqual("StandardMap.shader"u8) || readOnlySpan.SequenceEqual("Standard-Wire.shader"u8) || IsDeveloperCoordinates(path))
		{
			return OtherKind.Standard;
		}
		return OtherKind.None;
	}

	public static CarvingStyle CarvingStyleOf(ReadOnlySpan<byte> name)
	{
		if (name.SequenceEqual("CarvablePumpkin.shader"u8))
		{
			return CarvingStyle.PumpkinSkin;
		}
		if (name.SequenceEqual("CarvablePumpkinLOD.shader"u8))
		{
			return CarvingStyle.PumpkinLod;
		}
		if (name.SequenceEqual("Stone Sculpture.shader"u8))
		{
			return CarvingStyle.Stone;
		}
		if (name.SequenceEqual("Ice Parallax Triplanar.shader"u8))
		{
			return CarvingStyle.Ice;
		}
		return CarvingStyle.None;
	}

	public static bool IsPaintable(ReadOnlySpan<byte> path, out bool two)
	{
		two = path.SequenceEqual("Assets/Content/Shaders/Custom/StandardWithTwoDecal.shader"u8);
		if (!two)
		{
			return path.SequenceEqual("Assets/Content/Shaders/Custom/StandardWithDecal.shader"u8);
		}
		return true;
	}

	public static bool IsDeveloperCoordinates(ReadOnlySpan<byte> path)
	{
		if (!path.StartsWith("Assets/Content/Developer/devLocalCoord"u8))
		{
			return path.StartsWith("Assets/Content/Developer/devWorldCoord"u8);
		}
		return true;
	}

	private static void UnlitParticle(in CookedRenderMaterial m, ref StandardSurface s)
	{
		s.Other = OtherSurfaceFlags.Screen;
		Vector3 value = StandardSurface.Colour(in m, "_Color"u8, Vector3.One);
		if (m.HasKeyword("_EMISSION"u8) && SameTexture(in m, "_EmissionMap"u8, "_MainTex"u8) && m.TryGetConstant("_EmissionColor"u8, out var constant))
		{
			value += Vector3.Max(new Vector3(constant.Value.X, constant.Value.Y, constant.Value.Z), Vector3.Zero);
		}
		s.BaseColor = new Vector4(value, 1f);
	}

	private static bool SameTexture(in CookedRenderMaterial m, ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
	{
		AssetId assetId = default;
		AssetId assetId2 = default;
		ReadOnlySpan<RenderMaterialTexture> textures = m.Textures;
		for (int i = 0; i < textures.Length; i++)
		{
			ref readonly RenderMaterialTexture reference = ref textures[i];
			ReadOnlySpan<byte> span = m.String(reference.Name);
			if (span.SequenceEqual(a))
			{
				assetId = reference.Reference;
			}
			else if (span.SequenceEqual(b))
			{
				assetId2 = reference.Reference;
			}
		}
		if (!assetId.IsEmpty)
		{
			return assetId == assetId2;
		}
		return false;
	}

	public static bool IsWaterMask(ReadOnlySpan<byte> path)
	{
		return path.Slice(path.LastIndexOf((byte)47) + 1).SequenceEqual("WaterDepthMask.shader"u8);
	}

	public static bool IsUnlitParticle(in CookedRenderMaterial m)
	{
		if (m.Header.ShaderOrigin == MaterialShaderOrigin.UnityBuiltin)
		{
			return m.Header.Shader.ObjectId == 211;
		}
		return false;
	}

	public static bool IsSurface(OtherKind kind)
	{
		switch (kind)
		{
		case OtherKind.Standard:
		case OtherKind.Emissive:
		case OtherKind.Glass:
		case OtherKind.Lit:
		case OtherKind.Cliff:
		case OtherKind.TerrainMesh:
		case OtherKind.Critter:
		case OtherKind.Wire:
		case OtherKind.Fur:
		case OtherKind.DiscoFloor:
		case OtherKind.Carving:
			return true;
		default:
			return false;
		}
	}

	public static bool TryResolve(in CookedRenderMaterial m, out StandardSurface s)
	{
		s = default;
		s.SurfaceMap = (s.OcclusionMap = (s.EmissionMap = (s.DetailMask = (s.DetailAlbedoMap = (s.DetailNormalMap = -1)))));
		s.ClearRust();
		s.DetailScaleOffset = new Vector4(1f, 1f, 0f, 0f);
		if (IsUnlitParticle(in m))
		{
			UnlitParticle(in m, ref s);
			return true;
		}
		OtherKind otherKind = KindOf(m.String(m.Header.ShaderPath));
		if (!IsSurface(otherKind))
		{
			switch (otherKind)
			{
			case OtherKind.Hidden:
				s.Other = (OtherSurfaceFlags)(1 | (IsWaterMask(m.String(m.Header.ShaderPath)) ? 1024 : 0));
				return true;
			case OtherKind.Flare:
			{
				s.Other = OtherSurfaceFlags.Flare;
				TryFlare(in m, out var flare);
				s.Layer0 = flare.Tint;
				s.Layer1 = flare.Visibility;
				s.Layer2 = flare.Shimmer;
				s.RustBits = (flare.Orb ? 1u : 0u);
				return true;
			}
			case OtherKind.Screen:
				s.Other = OtherSurfaceFlags.Screen;
				s.BaseColor = new Vector4(StandardSurface.Colour(in m, "_TintColor"u8, Vector3.One) * MathF.Max(StandardSurface.Float(in m, "_ColorMultiplier"u8, 1f), 0f), 1f);
				return true;
			case OtherKind.SdfText:
			{
				s.Other = OtherSurfaceFlags.SdfText;
				TrySdfText(in m, out var text);
				text.Into(ref s);
				s.Flags = StandardSurfaceFlags.OwnBaseMap;
				s.BaseMap = AtlasIndex(in m);
				s.NormalMap = -1;
				return true;
			}
			case OtherKind.Pixelate:
			{
				s.Other = OtherSurfaceFlags.Pixelate;
				Vector2 vector = (m.TryGetConstant("_CellSize"u8, out var constant) ? new Vector2(constant.Value.X, constant.Value.Y) : new Vector2(0.02f));
				s.Layer0 = new Vector4(Math.Clamp(vector.X, 0.001f, 1f), Math.Clamp(vector.Y, 0.001f, 1f), 0f, 0f);
				return true;
			}
			case OtherKind.Neon:
			{
				s.Other = OtherSurfaceFlags.Neon;
				NeonValues neonValues = default;
				neonValues.Inner = new Vector4(StandardSurface.Colour(in m, "_TubeInner"u8, Vector3.One), Alpha(in m, "_TubeInner"u8));
				neonValues.Outer = new Vector4(StandardSurface.Colour(in m, "_TubeOuter"u8, Vector3.Zero), Alpha(in m, "_TubeOuter"u8));
				neonValues.Light = new Vector4(MathF.Max(StandardSurface.Float(in m, "_EmissionScale"u8, 8f), 0f), StandardSurface.Float(in m, "_Power"u8, 0f), (m.Header.RenderQueue > 3000) ? 1 : 0, 0f);
				neonValues.Into(ref s);
				return true;
			}
			default:
				return false;
			}
		}
		switch (otherKind)
		{
		case OtherKind.Lit:
			Lit(in m, ref s);
			break;
		case OtherKind.Fur:
			Lit(in m, ref s);
			Fur(in m).Into(ref s);
			s.Other |= OtherSurfaceFlags.Fur;
			break;
		case OtherKind.Cliff:
			Cliff(in m, ref s);
			break;
		case OtherKind.Carving:
			Carving(in m, ref s);
			break;
		case OtherKind.TerrainMesh:
			StandardSurface.Resolve(in m, StandardWorkflow.Metallic, variant: true, ref s);
			s.Flags |= StandardSurfaceFlags.TerrainSurface;
			TerrainMaps(in m, ref s);
			break;
		default:
		{
			StandardWorkflow workflow = ((!IsFrostedGlass(m.String(m.Header.ShaderPath)) && (StandardSurface.Image(in m, "_SpecGlossMap"u8) < 0 || StandardSurface.Image(in m, "_MetallicGlossMap"u8) >= 0)) ? StandardWorkflow.Metallic : StandardWorkflow.Specular);
			StandardSurface.Resolve(in m, workflow, variant: true, ref s);
			switch (otherKind)
			{
			case OtherKind.Emissive:
				Emissive(in m, ref s);
				break;
			case OtherKind.Glass:
				Glass(in m, ref s);
				break;
			case OtherKind.DiscoFloor:
			{
				s.RustBits &= 3237019647u;
				s.Rust = RustAdditions.DiscoFloor;
				s.RustMaps[6] = StandardSurface.Image(in m, "_BoxAlbedo"u8);
				s.RustMaps[7] = StandardSurface.Image(in m, "_LightAlbedo"u8);
				s.RustMaps[8] = StandardSurface.Image(in m, "_LightTex"u8);
				s.RustMaps[5] = StandardSurface.Image(in m, "_LightMask"u8);
				s.Layer0 = new Vector4(StandardSurface.Float(in m, "_BoxDepth"u8, 80f), StandardSurface.Float(in m, "_LightDepth"u8, 70f), StandardSurface.Float(in m, "_ParallaxScale"u8, 350f), StandardSurface.Float(in m, "_Power"u8, 0f));
				float num = StandardSurface.Float(in m, "_EmissionScale"u8, 0f);
				s.Layer1 = ((num < 0f) ? Vector4.Zero : new Vector4(num, MathF.Max(StandardSurface.Float(in m, "_LightEmissionScale"u8, 0f), 0f), 0f, 0f));
				break;
			}
			case OtherKind.Critter:
			{
				s.ClearRust();
				TryCritter(in m, out var c);
				c.Into(ref s);
				s.Other |= OtherSurfaceFlags.Critter;
				break;
			}
			case OtherKind.Wire:
				s.ClearRust();
				s.VertexTerms = WireShape(in m);
				s.Other |= OtherSurfaceFlags.Wire;
				break;
			default:
			{
				bool two;
				if (IsDeveloperCoordinates(m.String(m.Header.ShaderPath)))
				{
					PositionUv(in m, ref s);
				}
				else if (IsPaintable(m.String(m.Header.ShaderPath), out two))
				{
					StandardSurface.ResolveDecalShader(in m, ref s, two);
				}
				break;
			}
			}
			break;
		}
		}
		s.Other |= OtherSurfaceFlags.Reduced;
		return true;
	}

	private static void TerrainMaps(in CookedRenderMaterial m, ref StandardSurface s)
	{
		int num = StandardSurface.Image(in m, "_TerrainOverride_Control0"u8);
		if (StandardSurface.Float(in m, "_Terrain_Type"u8, 0f) != 0f && num >= 0)
		{
			s.ClearRust();
			s.RustMaps[6] = num;
			s.RustMaps[7] = StandardSurface.Image(in m, "_TerrainOverride_Control1"u8);
			s.RustMaps[8] = StandardSurface.Image(in m, "_TerrainOverride_Biome"u8);
			s.Other |= OtherSurfaceFlags.TerrainMaps;
		}
	}

	public static Vector4 WireShape(in CookedRenderMaterial m)
	{
		return new Vector4(StandardSurface.Float(in m, "_Radius"u8, 0.01f), StandardSurface.Float(in m, "_PixelScale"u8, 0.001f), StandardSurface.Float(in m, "_Drop"u8, 1.01f), StandardSurface.Float(in m, "_WireThickness"u8, 0.04f));
	}

	public static bool TryFlare(in CookedRenderMaterial m, out FlareValues flare)
	{
		flare = default;
		ReadOnlySpan<byte> readOnlySpan = m.String(m.Header.ShaderPath);
		if (KindOf(readOnlySpan) != OtherKind.Flare)
		{
			return false;
		}
		Vector3 value = StandardSurface.Colour(in m, "_TintColor"u8, Vector3.One);
		flare.Tint = new Vector4(value, StandardSurface.Float(in m, "_ColorMultiplier"u8, 1f));
		flare.Visibility = (m.TryGetConstant("_VisibleFraction_DotMin_DotMax_Rotate"u8, out var constant) ? constant.Value : Vector4.Zero);
		flare.Shimmer = (m.TryGetConstant("_PShimmer_TShimmer_Seed_LightScale"u8, out var constant2) ? constant2.Value : new Vector4(0f, 0f, 0f, -1f));
		flare.Orb = readOnlySpan.EndsWith("RustFlareOrb.shader"u8);
		return true;
	}

	public static bool TryCritter(in CookedRenderMaterial m, out CritterValues c)
	{
		c = default;
		ReadOnlySpan<byte> readOnlySpan = m.String(m.Header.ShaderPath);
		if (KindOf(readOnlySpan) != OtherKind.Critter)
		{
			return false;
		}
		Vector2 value = Range(in m, "_MoveY"u8);
		Vector2 vector = Range(in m, "_BodyBobY"u8);
		Vector2 value2 = Range(in m, "_MoveXLeft"u8);
		Vector2 vector2 = Range(in m, "_MoveZLeft"u8);
		Vector2 value3 = Range(in m, "_MoveXRight"u8);
		Vector2 vector3 = Range(in m, "_MoveZRight"u8);
		c.MoveY = new Vector4(value, vector.X, vector.Y);
		c.MoveLeft = new Vector4(value2, vector2.X, vector2.Y);
		c.MoveRight = new Vector4(value3, vector3.X, vector3.Y);
		c.Rates = new Vector4(StandardSurface.Float(in m, "_MoveXSpeed"u8, 1f), StandardSurface.Float(in m, "_MoveYSpeed"u8, 1f), StandardSurface.Float(in m, "_RestingBodyBobY"u8, 0f), StandardSurface.Float(in m, "_ColorMaskStrength"u8, 1f));
		c.Swim = new Vector4(StandardSurface.Float(in m, "_AnimationScale"u8, 0f), StandardSurface.Float(in m, "_AnimationSpeed"u8, 0f), StandardSurface.Float(in m, "_Yaw"u8, 0f) * (float)Math.PI / 180f, StandardSurface.Float(in m, "_Roll"u8, 0f) * (float)Math.PI / 180f);
		Vector2 value4 = Range(in m, "_MoveSecondaryXLeft"u8);
		Vector2 vector4 = Range(in m, "_MoveSecondaryXRight"u8);
		c.SecondaryX = new Vector4(value4, vector4.X, vector4.Y);
		Vector2 value5 = Range(in m, "_MoveSecondaryY"u8);
		Vector2 vector5 = Range(in m, "_MoveSecondaryZ"u8);
		c.SecondaryYZ = new Vector4(value5, vector5.X, vector5.Y);
		Vector2 value6 = Range(in m, "_RestingX"u8);
		Vector2 vector6 = Range(in m, "_RestingY"u8);
		c.Resting = new Vector4(value6, vector6.X, vector6.Y);
		c.Pulsing = readOnlySpan.EndsWith("CritterJellyfish.shader"u8);
		if (c.Pulsing)
		{
			c.Pulse = new Vector4(StandardSurface.Float(in m, "_PulseAmount"u8, 0f), StandardSurface.Float(in m, "_PulseAttack"u8, 0.1f), StandardSurface.Float(in m, "_PulseHold"u8, 0f), StandardSurface.Float(in m, "_PulseTipScale"u8, 0f));
			c.PulseMotion = new Vector4(StandardSurface.Float(in m, "_SurgeAmount"u8, 0f), StandardSurface.Float(in m, "_LagAmount"u8, 0f), StandardSurface.Float(in m, "_LagFalloff"u8, 1f), StandardSurface.Float(in m, "_SwayTipAmount"u8, 0f));
			c.Subsurface = true;
			c.SubsurfaceParams = new Vector4(StandardSurface.Colour(in m, "_TransmissionColor"u8, Vector3.Zero) * StandardSurface.Float(in m, "_TransmissionScale"u8, 1f), StandardSurface.Float(in m, "_SubsurfaceScale"u8, 1f) * StandardSurface.Float(in m, "_SwarmSubsurface"u8, 1f));
			c.SubsurfaceMask = TextureIndex(in m, "_SubsurfaceMaskMap"u8);
			c.TransmissionMap = TextureIndex(in m, "_TransmissionMap"u8);
			c.TransmissionMask = TextureIndex(in m, "_TransmissionMaskMap"u8);
		}
		c.Animal = new Vector4(0f, StandardSurface.Float(in m, "_MoveToggle"u8, 1f), StandardSurface.Float(in m, "_Seed"u8, 0f), 0f);
		c.MotionMask = TextureIndex(in m, "_WingMask"u8);
		c.ColorMask = TextureIndex(in m, "_ColorMask"u8);
		return true;
	}

	private static Vector2 Range(in CookedRenderMaterial m, ReadOnlySpan<byte> name)
	{
		if (!m.TryGetConstant(name, out var constant))
		{
			return Vector2.Zero;
		}
		return new Vector2(constant.Value.X, constant.Value.Y);
	}

	private static int TextureIndex(in CookedRenderMaterial m, ReadOnlySpan<byte> name)
	{
		ReadOnlySpan<RenderMaterialTexture> textures = m.Textures;
		for (int i = 0; i < textures.Length; i++)
		{
			if (m.String(textures[i].Name).SequenceEqual(name))
			{
				MaterialTextureSource source = textures[i].Source;
				if ((source != MaterialTextureSource.Image && source != MaterialTextureSource.DataTexture) || textures[i].Texture.IsEmpty)
				{
					return -1;
				}
				return i;
			}
		}
		return -1;
	}

	public static bool TrySdfText(in CookedRenderMaterial m, out SdfTextValues text)
	{
		text = default;
		ReadOnlySpan<byte> readOnlySpan = m.String(m.Header.ShaderPath);
		if (KindOf(readOnlySpan) != OtherKind.SdfText)
		{
			return false;
		}
		text.Face = new Vector4(StandardSurface.Colour(in m, "_FaceColor"u8, Vector3.One), Alpha(in m, "_FaceColor"u8));
		text.Outline = new Vector4(StandardSurface.Colour(in m, "_OutlineColor"u8, Vector3.Zero), Alpha(in m, "_OutlineColor"u8));
		text.Underlay = new Vector4(StandardSurface.Colour(in m, "_UnderlayColor"u8, Vector3.Zero), Alpha(in m, "_UnderlayColor"u8));
		text.FaceShape = new Vector4(StandardSurface.Float(in m, "_FaceDilate"u8, 0f), StandardSurface.Float(in m, "_OutlineWidth"u8, 0f), StandardSurface.Float(in m, "_OutlineSoftness"u8, 0f), StandardSurface.Float(in m, "_ScaleRatioA"u8, 1f));
		text.UnderlayShape = new Vector4(StandardSurface.Float(in m, "_UnderlayOffsetX"u8, 0f), StandardSurface.Float(in m, "_UnderlayOffsetY"u8, 0f), StandardSurface.Float(in m, "_UnderlayDilate"u8, 0f), StandardSurface.Float(in m, "_UnderlaySoftness"u8, 0f));
		text.Atlas = new Vector4(StandardSurface.Float(in m, "_ScaleRatioC"u8, 1f), MathF.Max(StandardSurface.Float(in m, "_GradientScale"u8, 5f), 1f), MathF.Max(StandardSurface.Float(in m, "_TextureWidth"u8, 512f), 1f), MathF.Max(StandardSurface.Float(in m, "_TextureHeight"u8, 512f), 1f));
		if (m.HasKeyword("UNDERLAY_ON"u8) || m.HasKeyword("UNDERLAY_INNER"u8))
		{
			text.Bits |= 1u;
		}
		if (m.HasKeyword("BEVEL_ON"u8))
		{
			text.Bits |= 4u;
		}
		if (m.HasKeyword("GLOW_ON"u8))
		{
			text.Bits |= 8u;
		}
		if (readOnlySpan.EndsWith("TMP_SDF-Surface.shader"u8))
		{
			text.Bits |= 2u;
		}
		if (StandardSurface.Float(in m, "_CullMode"u8, 0f) < 0.5f)
		{
			text.Bits |= 16u;
		}
		return true;
	}

	private static float Alpha(in CookedRenderMaterial m, ReadOnlySpan<byte> name)
	{
		if (!m.TryGetConstant(name, out var constant))
		{
			return 1f;
		}
		return Math.Clamp(constant.Value.W, 0f, 1f);
	}

	private static int AtlasIndex(in CookedRenderMaterial m)
	{
		ReadOnlySpan<RenderMaterialTexture> textures = m.Textures;
		for (int i = 0; i < textures.Length; i++)
		{
			if (m.String(textures[i].Name).SequenceEqual("_MainTex"u8))
			{
				MaterialTextureSource source = textures[i].Source;
				if ((source != MaterialTextureSource.Image && source != MaterialTextureSource.DataTexture) || textures[i].Texture.IsEmpty)
				{
					return -1;
				}
				return i;
			}
		}
		return -1;
	}

	private static void Emissive(in CookedRenderMaterial m, ref StandardSurface s)
	{
		if ((s.Flags & StandardSurfaceFlags.Emission) == 0)
		{
			Vector3 vector = StandardSurface.Colour(in m, "_EmissionColor"u8, Vector3.Zero);
			if (!(vector == Vector3.Zero))
			{
				s.Flags |= StandardSurfaceFlags.Emission;
				s.Emission = vector;
				s.EmissionMap = StandardSurface.Image(in m, "_EmissionMap"u8);
			}
		}
	}

	private static void Carving(in CookedRenderMaterial m, ref StandardSurface s)
	{
		ReadOnlySpan<byte> span = m.String(m.Header.ShaderPath);
		CarvingStyle carvingStyle = CarvingStyleOf(span.Slice(span.LastIndexOf((byte)47) + 1));
		StandardSurface.Resolve(in m, StandardWorkflow.Metallic, variant: true, ref s);
		s.ClearRust();
		CarvingValues carvingValues = new CarvingValues
		{
			Style = carvingStyle,
			Map0 = -1,
			Map1 = -1,
			Map2 = -1,
			Map3 = -1,
			Map4 = -1
		};
		if (CarvingValues.IsPumpkin(carvingStyle))
		{
			carvingValues.V0 = new Vector4(StandardSurface.Float(in m, "_DisplacementAmount"u8, 0.055f), StandardSurface.Float(in m, "_FleshTiling"u8, 1f), StandardSurface.Float(in m, "_FleshGlossiness"u8, 0.5f), StandardSurface.Float(in m, "_NormalAmount"u8, 1f));
			Vector3 vector = (s.Emission = StandardSurface.Colour(in m, "_EmissionColor"u8, Vector3.Zero));
			s.EmissionMap = ((vector != Vector3.Zero) ? StandardSurface.Image(in m, "_EmissionMap"u8) : (-1));
			carvingValues.V1 = new Vector4(vector, StandardSurface.Float(in m, "_EmissionFlickerSpeed"u8, 0f));
			carvingValues.V2 = new Vector4(StandardSurface.Colour(in m, "_HoleLODTint"u8, Vector3.One), 0f);
			carvingValues.V3 = new Vector4(Saved(in m, "_Center"u8), StandardSurface.Float(in m, "_Radius"u8, 0f));
			carvingValues.Map0 = StandardSurface.Image(in m, "_FleshTexAlbedo"u8);
			carvingValues.Map1 = StandardSurface.Image(in m, "_FleshTexNormal"u8);
			carvingValues.Map2 = StandardSurface.Image(in m, "_FleshTexMetallic"u8);
			carvingValues.Map3 = StandardSurface.Image(in m, "_FleshTexEmission"u8);
			carvingValues.Map4 = StandardSurface.Image(in m, "_EmissionRampTex"u8);
		}
		else
		{
			s.Flags = (s.Flags & ~StandardSurfaceFlags.Emission) | StandardSurfaceFlags.OwnBaseMap;
			s.BaseMap = (s.NormalMap = (s.SurfaceMap = (s.OcclusionMap = (s.EmissionMap = -1))));
			s.Workflow = StandardWorkflow.Metallic;
			s.Specular = new Vector4(0f, 0f, 0f, 1f);
			s.Emission = Vector3.Zero;
			if (carvingStyle == CarvingStyle.Stone)
			{
				carvingValues.V0 = new Vector4(StandardSurface.Float(in m, "_BaseTiling"u8, 1f), StandardSurface.Float(in m, "_NoiseMapTiling"u8, 1f), StandardSurface.Float(in m, "_DustAmount"u8, 0f), StandardSurface.Float(in m, "_DustUpPower"u8, 1f));
				carvingValues.V1 = new Vector4(StandardSurface.Colour(in m, "_FlatTint"u8, Vector3.One), StandardSurface.Float(in m, "_BottomDarkenStart"u8, 0f));
				carvingValues.V2 = new Vector4(StandardSurface.Colour(in m, "_ChiselTint"u8, Vector3.One), StandardSurface.Float(in m, "_BottomDarkenEnd"u8, 0.5f));
				carvingValues.V3 = new Vector4(StandardSurface.Colour(in m, "_EdgeSharpColor"u8, Vector3.One), StandardSurface.Float(in m, "_BottomDarkenStrength"u8, 0f));
				carvingValues.V4 = new Vector4(StandardSurface.Colour(in m, "_EdgeSoftColor"u8, Vector3.One), StandardSurface.Float(in m, "_BottomDarkenPower"u8, 1f));
				carvingValues.V5 = new Vector4(StandardSurface.Colour(in m, "_GrainColor"u8, Vector3.One), StandardSurface.Float(in m, "_GrainStrength"u8, 0f));
				carvingValues.V6 = new Vector4(StandardSurface.Colour(in m, "_BottomDarkenColor"u8, Vector3.One), StandardSurface.Float(in m, "_DustTiling"u8, 1f));
				carvingValues.V7 = new Vector4(StandardSurface.Colour(in m, "_DustColor"u8, Vector3.One), StandardSurface.Float(in m, "_AOStrength"u8, 1f));
				carvingValues.V8 = new Vector4(StandardSurface.Float(in m, "_EdgeSharpIntensity"u8, 0f), StandardSurface.Float(in m, "_EdgeSharpScale"u8, 1f), StandardSurface.Float(in m, "_EdgeSoftIntensity"u8, 0f), StandardSurface.Float(in m, "_EdgeSoftScale"u8, 1f));
				carvingValues.V9 = new Vector4(StandardSurface.Float(in m, "_FlatBumpScale"u8, 1f), StandardSurface.Float(in m, "_ChiselBumpScale"u8, 1f), 0f, 0f);
				carvingValues.Map0 = StandardSurface.Image(in m, "_MainTex"u8);
				carvingValues.Map1 = StandardSurface.Image(in m, "_FlatNormalMap"u8);
				carvingValues.Map2 = StandardSurface.Image(in m, "_GlossMap"u8);
				carvingValues.Map3 = StandardSurface.Image(in m, "_NoiseMap"u8);
			}
			else
			{
				carvingValues.V0 = new Vector4(StandardSurface.Float(in m, "_BaseTiling"u8, 1f), StandardSurface.Float(in m, "_InteriorTiling"u8, 1f), StandardSurface.Float(in m, "_ParallaxDepth"u8, 0f), StandardSurface.Float(in m, "_InnerGlowStrength"u8, 0f));
				carvingValues.V1 = new Vector4(StandardSurface.Colour(in m, "_InnerGlowColor"u8, Vector3.Zero), StandardSurface.Float(in m, "_InnerGlowFalloff"u8, 1f));
				carvingValues.V2 = new Vector4(Saved(in m, "_CoreCenter"u8), StandardSurface.Float(in m, "_FresnelPower"u8, 4f));
				carvingValues.V3 = new Vector4(Saved(in m, "_CoreRadius"u8), StandardSurface.Float(in m, "_BumpScale"u8, 1f));
				carvingValues.V4 = new Vector4(StandardSurface.Colour(in m, "_FresnelColor"u8, Vector3.One), StandardSurface.Float(in m, "_Cloudiness"u8, 0f));
				carvingValues.V5 = new Vector4(StandardSurface.Colour(in m, "_CarvedColor"u8, Vector3.One), StandardSurface.Float(in m, "_Glossiness"u8, 0.5f));
				carvingValues.V6 = new Vector4(StandardSurface.Colour(in m, "_CavityColor"u8, Vector3.One), StandardSurface.Float(in m, "_CavityOcclusion"u8, 0f));
				carvingValues.V7 = new Vector4(StandardSurface.Colour(in m, "_Color"u8, Vector3.One), StandardSurface.Float(in m, "_Opacity"u8, 1f));
				carvingValues.Map0 = StandardSurface.Image(in m, "_MainTex"u8);
				carvingValues.Map1 = StandardSurface.Image(in m, "_BumpMap"u8);
				carvingValues.Map2 = StandardSurface.Image(in m, "_MetallicGlossMap"u8);
				carvingValues.Map3 = StandardSurface.Image(in m, "_InteriorMap"u8);
			}
		}
		s.Flags &= ~StandardSurfaceFlags.Emission;
		carvingValues.Into(ref s);
		s.Other |= OtherSurfaceFlags.Carving;
	}

	private static Vector3 Saved(in CookedRenderMaterial m, ReadOnlySpan<byte> name)
	{
		if (!m.TryGetConstant(name, out var constant))
		{
			return Vector3.Zero;
		}
		return new Vector3(constant.Value.X, constant.Value.Y, constant.Value.Z);
	}

	private static void Glass(in CookedRenderMaterial m, ref StandardSurface s)
	{
		if (m.Family != MaterialFamily.Transparent)
		{
			return;
		}
		if (IsFrostedGlass(m.String(m.Header.ShaderPath)))
		{
			FrostedGlass(in m, ref s);
			return;
		}
		float w = (m.TryGetConstant("_RefractionIntensity"u8, out var constant) ? constant.Value.X : (StandardSurface.Float(in m, "_Lensing"u8, 0.1f) * 0.25f));
		Vector3 value = StandardSurface.Colour(in m, "_RefractionColor"u8, Vector3.One);
		s.Rust |= RustAdditions.RefractionOffset;
		s.Layer0 = new Vector4(value, w);
		if (m.TryGetConstant("_FogColor"u8, out var constant2))
		{
			s.Rust |= RustAdditions.RefractionFog;
			Vector4 vector = ShaderDeclarations.Decode(in m, "_FogColor"u8, constant2.Value);
			s.Layer1 = new Vector4(vector.X, vector.Y, vector.Z, Math.Clamp(constant2.Value.W, 0f, 1f));
			s.Layer2 = new Vector4(StandardSurface.Float(in m, "_FogStart"u8, 0f), StandardSurface.Float(in m, "_FogEnd"u8, 0f), 0f, 0f);
		}
	}

	private static void PositionUv(in CookedRenderMaterial m, ref StandardSurface s)
	{
		s.Rust &= ~RustAdditions.LayerBlock;
		s.Rust |= RustAdditions.PositionUv;
		Vector3 value = (m.TryGetConstant("_BaseScale"u8, out var constant) ? new Vector3(constant.Value.X, constant.Value.Y, constant.Value.Z) : Vector3.One);
		Vector3 value2 = (m.TryGetConstant("_BaseOffset"u8, out var constant2) ? new Vector3(constant2.Value.X, constant2.Value.Y, constant2.Value.Z) : Vector3.Zero);
		s.Layer0 = new Vector4(value, 0f);
		s.Layer1 = new Vector4(value2, 0f);
		s.Layer2 = Vector4.Zero;
	}

	public static bool IsFrostedGlass(ReadOnlySpan<byte> shaderPath)
	{
		return shaderPath.Slice(shaderPath.LastIndexOf((byte)47) + 1).StartsWith("Standard Refraction Glass AR"u8);
	}

	private static void FrostedGlass(in CookedRenderMaterial m, ref StandardSurface s)
	{
		s.BaseMap = StandardSurface.Image(in m, "_MainTex"u8);
		s.NormalMap = StandardSurface.Image(in m, "_BumpMap"u8);
		s.SurfaceMap = StandardSurface.Image(in m, "_SpecGlossMap"u8);
		s.OcclusionMap = (s.EmissionMap = (s.DetailMask = (s.DetailAlbedoMap = (s.DetailNormalMap = -1))));
		s.Flags |= StandardSurfaceFlags.OwnBaseMap;
		s.Flags &= ~(StandardSurfaceFlags.Detail | StandardSurfaceFlags.DetailLerp | StandardSurfaceFlags.Emission | StandardSurfaceFlags.DetailOnUv1 | StandardSurfaceFlags.OcclusionOnUv1 | StandardSurfaceFlags.EmissionOnUv1);
		s.Rust = RustAdditions.None;
		s.RustBits = 0u;
		for (int i = 0; i < 14; i++)
		{
			s.RustMaps[i] = -1;
		}
		Vector3 value = StandardSurface.Colour(in m, "_RefractionColor"u8, Vector3.One);
		Vector3 value2 = StandardSurface.Colour(in m, "_FrostTint"u8, new Vector3(0.823f, 0.888f, 1f));
		Vector3 value3 = Vector3.Lerp(Vector3.One, value2, Math.Clamp(StandardSurface.Float(in m, "_FrostTintAmount"u8, 0f), 0f, 1f));
		Vector3 value4 = StandardSurface.Colour(in m, "_SpecColor"u8, new Vector3(StandardSurface.Linear(0.2f))) + new Vector3(StandardSurface.Float(in m, "_SpecBias"u8, -0.92f));
		s.Specular = new Vector4(Vector3.Clamp(value4, new Vector3(0.02f), new Vector3(0.2f)), s.Specular.W);
		Vector3 vector = StandardSurface.Colour(in m, "_AbsorptionColor"u8, new Vector3(StandardSurface.Linear(0.75f), StandardSurface.Linear(0.92f), StandardSurface.Linear(0.85f)));
		float y = MathF.Max(StandardSurface.Float(in m, "_AbsorptionDensity"u8, 0f), 0f);
		value *= new Vector3(MathF.Pow(vector.X, y), MathF.Pow(vector.Y, y), MathF.Pow(vector.Z, y));
		s.Rust |= RustAdditions.RefractionOffset | RustAdditions.RefractionFrost;
		s.Layer0 = new Vector4(value, m.TryGetConstant("_Lensing"u8, out var constant) ? (MathF.Max(constant.Value.X, 0f) * 0.02f) : 0.025f);
		s.Layer1 = new Vector4(Math.Clamp(StandardSurface.Float(in m, "_Frost"u8, 0f), 0f, 1f), MathF.Max(StandardSurface.Float(in m, "_AbsorptionFrost"u8, 0f), 0f), Math.Clamp(StandardSurface.Float(in m, "_ThicknessMapStrength"u8, 0f), 0f, 1f), MathF.Max(StandardSurface.Float(in m, "_ThicknessPower"u8, 1f), 0f));
		s.Layer2 = new Vector4(value3, 0.09f * (1f - Math.Clamp(StandardSurface.Float(in m, "_Transparency"u8, 1f), 0f, 1f)));
		s.RustMaps[6] = ((s.Layer1.Z > 0f && (s.Layer1.Y > 0f || s.Layer0.W > 0f)) ? StandardSurface.Image(in m, "_ThicknessMap"u8) : (-1));
	}

	private static void Lit(in CookedRenderMaterial m, ref StandardSurface s)
	{
		s.Family = MaterialShaderFamily.Standard;
		s.Workflow = StandardWorkflow.Specular;
		s.Flags = StandardSurfaceFlags.OwnBaseColor | StandardSurfaceFlags.OwnNormalScale | StandardSurfaceFlags.OwnBaseMap;
		Vector3 value = StandardSurface.Colour(in m, "_BaseColor"u8, Vector3.One);
		float w = (m.TryGetConstant("_BaseColor"u8, out var constant) ? constant.Value.W : 1f);
		s.BaseColor = new Vector4(value, w);
		s.BaseMap = StandardSurface.Image(in m, "_BaseColorMap"u8);
		s.NormalMap = StandardSurface.Image(in m, "_NormalMap"u8);
		s.NormalScale = StandardSurface.Float(in m, "_NormalScale"u8, 1f);
		float num = 0.08f * Math.Clamp(StandardSurface.Float(in m, "_Specular"u8, 0.5f), 0f, 1f);
		s.Specular = new Vector4(num, num, num, 1f - Math.Clamp(StandardSurface.Float(in m, "_Roughness"u8, 1f), 0f, 1f));
		s.OcclusionMap = StandardSurface.Image(in m, "_OcclusionMap"u8);
		s.OcclusionStrength = 1f;
		if (StandardSurface.Float(in m, "_OpacityMask"u8, 0f) > 0.5f && m.HasKeyword("_OPACITYMASK_ON"u8))
		{
			s.Flags |= StandardSurfaceFlags.OwnAlphaCutoff | StandardSurfaceFlags.AlphaTested;
			s.AlphaCutoff = StandardSurface.Float(in m, "_OpacityMaskClip"u8, 0.333f);
		}
	}

	private static void Cliff(in CookedRenderMaterial m, ref StandardSurface s)
	{
		s.Family = MaterialShaderFamily.Standard;
		s.Workflow = StandardWorkflow.Metallic;
		s.Flags = StandardSurfaceFlags.OwnBaseColor | StandardSurfaceFlags.OwnNormalScale | StandardSurfaceFlags.OwnBaseMap;
		s.BaseMap = StandardSurface.Image(in m, "_Diffuse"u8);
		if (s.BaseMap < 0)
		{
			s.BaseMap = StandardSurface.Image(in m, "_BaseColorMap"u8);
		}
		int num = ((s.BaseMap < 0) ? StandardSurface.Image(in m, "_RockAlbedo"u8) : (-1));
		s.BaseColor = ((s.BaseMap >= 0 || num >= 0) ? Vector4.One : new Vector4(0.5f, 0.5f, 0.5f, 1f));
		s.NormalMap = StandardSurface.Image(in m, "_Normal"u8);
		if (s.NormalMap < 0)
		{
			s.NormalMap = StandardSurface.Image(in m, "_NormalMap"u8);
		}
		if (s.NormalMap < 0)
		{
			s.NormalMap = StandardSurface.Image(in m, "_GlobalNormal"u8);
		}
		s.NormalScale = 1f;
		if (num >= 0)
		{
			s.Flags |= StandardSurfaceFlags.Detail | StandardSurfaceFlags.DetailLerp;
			s.DetailAlbedoMap = num;
			s.DetailNormalMap = StandardSurface.Image(in m, "_RockNormal"u8);
			s.DetailScaleOffset = ((m.TryGetTexture("_RockAlbedo"u8, out var texture) && texture.ScaleOffset != Vector4.Zero) ? texture.ScaleOffset : new Vector4(1f, 1f, 0f, 0f));
			s.DetailColor = Vector3.One;
			s.DetailNormalScale = 1f;
			s.RustBits |= 768u;
			int num2 = StandardSurface.Image(in m, "_CliffDataMap"u8);
			if (num2 >= 0)
			{
				s.Rust |= RustAdditions.Cliff;
				s.RustMaps[6] = num2;
				Vector3 value = StandardSurface.Colour(in m, "_CavityTinting"u8, Vector3.One);
				s.Layer0 = new Vector4(Vector3.Clamp(value, Vector3.Zero, Vector3.One), Math.Max(StandardSurface.Float(in m, "_CavityMaskPower"u8, 1f), 0f));
				s.Layer1 = new Vector4(Math.Max(StandardSurface.Float(in m, "_CavityMaskBrightness"u8, 1f), 0f), Math.Max(StandardSurface.Float(in m, "_PeaksBrightness"u8, 1f), 0f), Math.Max(StandardSurface.Float(in m, "_PeaksMaskPower"u8, 1f), 0f), Math.Max(StandardSurface.Float(in m, "_PeaksMaskBrightness"u8, 1f), 0f));
			}
		}
		s.Specular = new Vector4(0f, 0f, 0f, 0.2f);
		s.OcclusionStrength = 1f;
		if (StandardSurface.Float(in m, "_BiomeLayer"u8, 0f) > 0.5f && m.HasKeyword("_BIOMELAYER_ON"u8))
		{
			s.Rust |= RustAdditions.BiomeTint;
			s.RustBits |= (uint)Math.Clamp((int)MathF.Round(StandardSurface.Float(in m, "_BiomeLayer_TintSplatIndex"u8, 3f)), 0, 7);
		}
	}

	public static FurValues Fur(in CookedRenderMaterial m)
	{
		return new FurValues
		{
			Density = Math.Clamp(StandardSurface.Float(in m, "_Density"u8, 0.75f), 0f, 1f),
			Length = MathF.Max(StandardSurface.Float(in m, "_Length"u8, 1f), 0.001f),
			TipThinning = MathF.Max(StandardSurface.Float(in m, "_TipThinning"u8, 0.4545f), 0f),
			StrandSoftness = Math.Clamp(StandardSurface.Float(in m, "_StrandSoftness"u8, 0.05f), 0.001f, 1f),
			StrandDither = (StandardSurface.Float(in m, "_StrandDither"u8, 0f) > 0.5f),
			FuzzColor = StandardSurface.Colour(in m, "_FuzzColor"u8, Vector3.One),
			FuzzIntensity = MathF.Max(StandardSurface.Float(in m, "_FuzzIntensity"u8, 0f), 0f),
			FuzzScatter = Math.Clamp(StandardSurface.Float(in m, "_FuzzScatter"u8, 0f), 0f, 1f),
			RootShadow = Math.Clamp(StandardSurface.Float(in m, "_RootShadow"u8, 0.5f), 0f, 1f),
			Wind = (StandardSurface.Float(in m, "_Wind"u8, 0f) > 0.5f),
			WindWaves = new Vector4(StandardSurface.Float(in m, "_WindAmplitude1"u8, 0f), StandardSurface.Float(in m, "_WindAmplitude2"u8, 0f), StandardSurface.Float(in m, "_WindFrequency"u8, 0.33f), StandardSurface.Float(in m, "_WindNoiseScale"u8, 1f)),
			WindPhase = StandardSurface.Float(in m, "_WindPhase"u8, 1f)
		};
	}

	public static void ResolveLayers(in CookedRenderMaterial m, ref StandardSurface s)
	{
		ReadOnlySpan<byte> span = m.String(m.Header.ShaderPath);
		ReadOnlySpan<byte> span2 = span.Slice(span.LastIndexOf((byte)47) + 1);
		if (span2.StartsWith("Standard-Blend4Way"u8))
		{
			if (BlendLayersByVertexColour)
			{
				BlendLayers(in m, ref s, packed: false, byVertexColour: true);
			}
		}
		else if (span2.StartsWith("Standard-PackedMaskBlend"u8))
		{
			BlendLayers(in m, ref s, packed: true, byVertexColour: false);
		}
		else if (span2.StartsWith("Standard-BlendLayer"u8))
		{
			DetailBlendLayer(in m, ref s);
		}
		else if ((s.Flags & StandardSurfaceFlags.TerrainSurface) == 0)
		{
			TerrainLayer(in m, ref s);
		}
		if ((s.Other & (OtherSurfaceFlags.BlendLayers | OtherSurfaceFlags.TerrainLayer)) != 0)
		{
			s.Layers.BaseStreams = s.RustBits & 0xF00000;
			s.RustBits = 0u;
			s.Rust = RustAdditions.None;
		}
	}

	private static void BlendLayers(in CookedRenderMaterial m, ref StandardSurface s, bool packed, bool byVertexColour)
	{
		Span<byte> buffer = stackalloc byte[64];
		bool flag = s.Workflow == StandardWorkflow.Specular;
		int num = (packed ? StandardSurface.Image(in m, "_MacroPackedMaskMap"u8) : (-1));
		bool flag2 = false;
		for (int i = 0; i < 3; i++)
		{
			byte digit = (byte)(49 + i);
			if ((Prop(in m, buffer, digit, ""u8, out var value) && !(value > 0.5f)) || !m.HasKeyword(Keyword(buffer, digit, "_BLENDLAYER"u8, "_ON"u8)))
			{
				continue;
			}
			float num2 = (Prop(in m, buffer, digit, "_UVSet"u8, out var value2) ? value2 : 0f);
			float num3 = (Prop(in m, buffer, digit, "_BlendMaskUVSet"u8, out var value3) ? value3 : 0f);
			if ((num2 != 0f && num2 != 1f) || (num3 != 0f && num3 != 1f))
			{
				continue;
			}
			int num4 = Map(in m, buffer, digit, "_BlendMaskMap"u8, out var scaleOffset);
			bool flag3 = Prop(in m, buffer, digit, "_BlendMaskMapInvert"u8, out var value4) && value4 > 0.5f;
			if (num4 >= 0 || flag3 != packed)
			{
				ref BlendLayerValues reference = ref s.Layers.Layer[i];
				if (num2 == 1f)
				{
					s.Layers.Bits |= (uint)(1 << 16 + i);
				}
				if (num4 >= 0 && num3 == 1f)
				{
					s.Layers.Bits |= (uint)(1 << 19 + i);
				}
				int num5 = Map(in m, buffer, digit, "_AlbedoMap"u8, out var scaleOffset2);
				reference.ScaleOffset = ((scaleOffset2 == Vector4.Zero) ? new Vector4(1f, 1f, 0f, 0f) : scaleOffset2);
				s.RustMaps[LayeredSurface.MapSlot(i, 0)] = num5;
				s.RustMaps[LayeredSurface.MapSlot(i, 1)] = Map(in m, buffer, digit, "_NormalMap"u8, out var scaleOffset3);
				s.RustMaps[LayeredSurface.MapSlot(i, 3)] = num4;
				reference.MaskScaleOffset = ((scaleOffset == Vector4.Zero) ? new Vector4(1f, 1f, 0f, 0f) : scaleOffset);
				ReadOnlySpan<byte> keyword = Keyword(buffer, digit, "_LAYER"u8, flag ? "_SPECGLOSSMAP"u8 : "_METALLICGLOSSMAP"u8);
				bool flag4 = m.HasKeyword(keyword);
				s.RustMaps[LayeredSurface.MapSlot(i, 2)] = (flag4 ? Map(in m, buffer, digit, flag ? "_SpecGlossMap"u8 : "_MetallicGlossMap"u8, out scaleOffset3) : (-1));
				Vector3 value5 = StandardSurface.Colour(in m, Name(buffer, digit, "_Color"u8), Vector3.One);
				reference.Color = new Vector4(value5, Prop(in m, buffer, digit, "_NormalMapScale"u8, out var value6) ? value6 : 1f);
				reference.Blend = new Vector4(1f + (Prop(in m, buffer, digit, "_BlendFactor"u8, out var value7) ? value7 : ((float)((i == 0) ? 16 : 8))), Prop(in m, buffer, digit, "_BlendFalloff"u8, out var value8) ? value8 : 1f, Prop(in m, buffer, digit, "_Glossiness"u8, out var value9) ? value9 : 0.5f, Prop(in m, buffer, digit, "_Metallic"u8, out var value10) ? value10 : 0f);
				reference.Scale = reference.Blend.X;
				reference.Specular = StandardSurface.Colour(in m, Name(buffer, digit, "_SpecColor"u8), new Vector3(StandardSurface.Linear(0.2f)));
				s.Layers.Bits |= (uint)(1 << i);
				if ((num4 >= 0) & flag3)
				{
					s.Layers.Bits |= (uint)(1 << 3 + i);
				}
				if (num >= 0)
				{
					s.Layers.Bits |= (uint)(1 << 6 + i);
				}
				if (byVertexColour)
				{
					s.Layers.Bits |= (uint)(1 << 10 + i);
				}
				flag2 = true;
			}
		}
		int num6 = (packed ? StandardSurface.Image(in m, "_MacroNormalMap"u8) : (-1));
		if (flag2 || num6 >= 0)
		{
			if (flag2 && num >= 0)
			{
				s.RustMaps[12] = num;
			}
			if (num6 >= 0)
			{
				s.RustMaps[13] = num6;
				s.Layers.Bits |= 512u;
				s.Layers.MacroNormalScale = StandardSurface.Float(in m, "_MacroNormalScale"u8, 1f);
			}
			if (((s.Layers.Bits & 0x1C0) != 0 || num6 >= 0) && StandardSurface.Float(in m, "_MacroUVSet"u8, 0f) == 1f)
			{
				s.Layers.Bits |= 4194304u;
			}
			s.Other |= OtherSurfaceFlags.BlendLayers;
		}
	}

	private static void DetailBlendLayer(in CookedRenderMaterial m, ref StandardSurface s)
	{
		if (StandardSurface.Float(in m, "_DetailBlendLayer"u8, 1f) < 0.5f)
		{
			return;
		}
		float num = StandardSurface.Float(in m, "_UVSec"u8, 0f);
		float num2 = StandardSurface.Float(in m, "_DetailBlendMaskUVSet"u8, 0f);
		if ((num != 0f && num != 1f) || (num2 != 0f && num2 != 1f))
		{
			return;
		}
		int num3 = StandardSurface.Image(in m, "_DetailAlbedoMap"u8);
		int num4 = StandardSurface.Image(in m, "_DetailNormalMap"u8);
		int num5 = StandardSurface.Image(in m, "_DetailBlendMaskMap"u8);
		bool flag = StandardSurface.Float(in m, "_DetailBlendMaskMapInvert"u8, 0f) > 0.5f;
		if ((num3 < 0 && num4 < 0) || (num5 < 0 && !flag))
		{
			return;
		}
		bool flag2 = s.Workflow == StandardWorkflow.Specular;
		ref BlendLayerValues reference = ref s.Layers.Layer[0];
		reference.ScaleOffset = ((m.TryGetTexture("_DetailAlbedoMap"u8, out var texture) && texture.ScaleOffset != Vector4.Zero) ? texture.ScaleOffset : new Vector4(1f, 1f, 0f, 0f));
		reference.MaskScaleOffset = ((m.TryGetTexture("_DetailBlendMaskMap"u8, out var texture2) && texture2.ScaleOffset != Vector4.Zero) ? texture2.ScaleOffset : new Vector4(1f, 1f, 0f, 0f));
		s.RustMaps[LayeredSurface.MapSlot(0, 0)] = num3;
		s.RustMaps[LayeredSurface.MapSlot(0, 1)] = num4;
		s.RustMaps[LayeredSurface.MapSlot(0, 3)] = num5;
		ref int reference2 = ref s.RustMaps[LayeredSurface.MapSlot(0, 2)];
		int num6;
		if (flag2)
		{
			num6 = StandardSurface.Image(in m, "_DetailSpecGlossMap"u8);
		}
		else
		{
			num6 = (m.HasKeyword("_DETAIL_METALLICGLOSSMAP"u8) ? StandardSurface.Image(in m, "_DetailMetallicGlossMap"u8) : (-1));
		}
		reference2 = num6;
		Vector3 value = StandardSurface.Colour(in m, "_DetailColor"u8, Vector3.One);
		if (num3 < 0)
		{
			value *= 0.214041f;
		}
		reference.Color = new Vector4(value, StandardSurface.Float(in m, "_DetailNormalMapScale"u8, 1f));
		float num7 = (m.TryGetConstant("_DetailColor"u8, out var constant) ? constant.Value.W : 1f);
		reference.Scale = 1f + StandardSurface.Float(in m, "_DetailBlendFactor"u8, 1f);
		reference.Blend = new Vector4(reference.Scale * num7, StandardSurface.Float(in m, "_DetailBlendFalloff"u8, 1f), StandardSurface.Float(in m, "_DetailGlossiness"u8, 0.5f), StandardSurface.Float(in m, "_DetailMetallic"u8, 0f));
		reference.Specular = StandardSurface.Colour(in m, "_DetailSpecColor"u8, new Vector3(StandardSurface.Linear(0.2f)));
		s.Layers.Bits |= (uint)(0x4000001 | ((StandardSurface.Float(in m, "_DetailBlendMaskVertexSource"u8, 0f) > 0.5f) ? 1024 : 8192));
		if (StandardSurface.Float(in m, "_DetailUseWorldXZ"u8, 0f) > 0.5f)
		{
			s.Layers.Bits |= 134217728u;
		}
		else if (num == 1f)
		{
			s.Layers.Bits |= 65536u;
		}
		if (num5 >= 0)
		{
			if (flag)
			{
				s.Layers.Bits |= 8u;
			}
			if (num2 == 1f)
			{
				s.Layers.Bits |= 524288u;
			}
			if (StandardSurface.Float(in m, "_DetailBlendMaskAddLowFreq"u8, 0f) > 0.5f)
			{
				s.Layers.Bits |= 8388608u;
			}
		}
		s.Other |= OtherSurfaceFlags.BlendLayers;
	}

	public static bool IsIce(AssetGuid material)
	{
		if (!(material == IceSheetsBaked))
		{
			return material == ShoreIce;
		}
		return true;
	}

	private static void TerrainLayer(in CookedRenderMaterial m, ref StandardSurface s)
	{
		if (!(StandardSurface.Float(in m, "_TerrainLayer"u8, 1f) > 0.5f) || !m.HasKeyword("_TERRAINLAYER_ON"u8))
		{
			return;
		}
		int num = (m.HasKeyword("_TERRAINLAYER_BLEND_MASK"u8) ? 3 : (m.HasKeyword("_TERRAINLAYER_BLEND_VERTEXALPHA"u8) ? 1 : (m.HasKeyword("_TERRAINLAYER_BLEND_VERTEXCOLOR"u8) ? 2 : ((int)MathF.Round(StandardSurface.Float(in m, "_TerrainLayer_BlendType"u8, 0f))))));
		if (((num == 1 || num == 2) && !TerrainLayerByVertex) || (num == 0 && !TerrainLayerByDirection))
		{
			return;
		}
		int num2 = -1;
		if (num == 3)
		{
			num2 = StandardSurface.Image(in m, "_TerrainLayer_BlendMask"u8);
			float num3 = StandardSurface.Float(in m, "_TerrainLayer_BlendMaskUVSet"u8, 0f);
			if (num2 < 0 || (num3 != 0f && num3 != 1f))
			{
				return;
			}
			m.TryGetTexture("_TerrainLayer_BlendMask"u8, out var texture);
			s.Layers.TerrainMaskScaleOffset = ((texture.ScaleOffset == Vector4.Zero) ? new Vector4(1f, 1f, 0f, 0f) : texture.ScaleOffset);
			s.RustMaps[0] = num2;
			if (StandardSurface.Float(in m, "_TerrainLayer_BlendMaskInvert"u8, 0f) > 0.5f)
			{
				s.Layers.Bits |= 16384u;
			}
			if (num3 == 1f)
			{
				s.Layers.Bits |= 32768u;
			}
		}
		s.Layers.Bits |= num switch
		{
			3 => 3u, 
			1 => 1u, 
			2 => 2u, 
			_ => 0u, 
		} << 12;
		Vector3 value = (m.TryGetConstant("_TerrainLayer_WorldDirection"u8, out var constant) ? new Vector3(constant.Value.X, constant.Value.Y, constant.Value.Z) : Vector3.UnitY);
		if (value.LengthSquared() < 1E-08f)
		{
			value = Vector3.UnitY;
		}
		s.Layers.TerrainBlend = new Vector4(StandardSurface.Float(in m, "_TerrainLayer_BlendFactor"u8, 2f), StandardSurface.Float(in m, "_TerrainLayer_BlendFalloff"u8, 1f), StandardSurface.Float(in m, "_TerrainLayer_CoatBlendFactor"u8, 1f), StandardSurface.Float(in m, "_TerrainLayer_CoatBlendFalloff"u8, 5f));
		s.Layers.TerrainDirection = new Vector4(Vector3.Normalize(value), StandardSurface.Float(in m, "_TerrainLayer_CoatThickness"u8, 0.001f));
		s.Layers.TerrainFades = new Vector4(StandardSurface.Float(in m, "_TerrainLayer_DistanceFadeStart"u8, 0f), MathF.Max(StandardSurface.Float(in m, "_TerrainLayer_DistanceFadeRange"u8, 1000f), 0.001f), StandardSurface.Float(in m, "_TerrainLayer_SteepnessFadeStart"u8, 1f), MathF.Max(StandardSurface.Float(in m, "_TerrainLayer_SteepnessFadeRange"u8, 1f), 0.001f));
		s.Layers.TerrainHeightFade = new Vector2(StandardSurface.Float(in m, "_TerrainLayer_HeightFadeStart"u8, 2f), MathF.Max(StandardSurface.Float(in m, "_TerrainLayer_HeightFadeRange"u8, 1000f), 0.001f));
		if (IsIce(m.Header.Material.Guid))
		{
			s.Layers.Bits |= 65536u;
		}
		s.Other |= OtherSurfaceFlags.TerrainLayer;
	}

	private static ReadOnlySpan<byte> Name(Span<byte> buffer, byte digit, ReadOnlySpan<byte> suffix)
	{
		return Keyword(buffer, digit, "_BlendLayer"u8, suffix);
	}

	private static ReadOnlySpan<byte> Keyword(Span<byte> buffer, byte digit, ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> suffix)
	{
		prefix.CopyTo(buffer);
		buffer[prefix.Length] = digit;
		suffix.CopyTo(buffer.Slice(prefix.Length + 1));
		return buffer.Slice(0, prefix.Length + 1 + suffix.Length);
	}

	private static bool Prop(in CookedRenderMaterial m, Span<byte> buffer, byte digit, ReadOnlySpan<byte> suffix, out float value)
	{
		bool flag = m.TryGetConstant(Name(buffer, digit, suffix), out var constant);
		value = (flag ? constant.Value.X : 0f);
		return flag;
	}

	private static int Map(in CookedRenderMaterial m, Span<byte> buffer, byte digit, ReadOnlySpan<byte> suffix, out Vector4 scaleOffset)
	{
		ReadOnlySpan<byte> name = Name(buffer, digit, suffix);
		scaleOffset = (m.TryGetTexture(name, out var texture) ? texture.ScaleOffset : Vector4.Zero);
		return StandardSurface.Image(in m, name);
	}
}
