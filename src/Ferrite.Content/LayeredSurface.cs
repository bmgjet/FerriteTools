using System.Numerics;

namespace Ferrite.Content;

public struct LayeredSurface
{
	public const int Albedo = 0;

	public const int Normal = 1;

	public const int Surface = 2;

	public const int Mask = 3;

	public const int MacroMaskSlot = 12;

	public const int MacroNormalSlot = 13;

	public const int TerrainMaskSlot = 0;

	public uint Bits;

	public const int VertexColourShift = 10;

	public const uint VertexColourBits = 7168u;

	public const int VertexAlphaShift = 13;

	public const uint VertexAlphaBits = 57344u;

	public const int MapsOnUv1Shift = 16;

	public const int MaskOnUv1Shift = 19;

	public const uint MacroOnUv1 = 4194304u;

	public const int LowFrequencyShift = 23;

	public const uint DetailColour = 67108864u;

	public const float MissingDetailAlbedo = 0.214041f;

	public const uint MapsOnWorldXz = 134217728u;

	public const uint BlendUv1Bits = 8323072u;

	public const int TerrainSourceShift = 12;

	public const uint TerrainSourceDirection = 0u;

	public const uint TerrainSourceVertexAlpha = 1u;

	public const uint TerrainSourceVertexColour = 2u;

	public const uint TerrainSourceMask = 3u;

	public const uint TerrainMaskInverted = 16384u;

	public const uint TerrainMaskOnUv1 = 32768u;

	public const uint TerrainIce = 65536u;

	public BlendLayerSet Layer;

	public float MacroNormalScale;

	public uint BaseStreams;

	public Vector4 TerrainMaskScaleOffset;

	public Vector4 TerrainBlend;

	public Vector4 TerrainDirection;

	public Vector4 TerrainFades;

	public Vector2 TerrainHeightFade;

	public readonly uint TerrainSource => (Bits >> 12) & 3;

	public static int MapSlot(int layer, int map)
	{
		return layer * 4 + map;
	}
}
