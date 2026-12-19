using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct TerrainDataFormatHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public TerrainDataFlags Flags;

	public uint HeaderSize;

	public long TotalSize;

	public float SizeX;

	public float SizeY;

	public float SizeZ;

	public int HeightmapResolution;

	public int HolesResolution;

	public int AlphamapResolution;

	public int AlphamapLayers;

	public int BaseMapResolution;

	public int DetailResolution;

	public int DetailResolutionPerPatch;

	public int DetailScatterMode;

	public float WavingGrassStrength;

	public float WavingGrassAmount;

	public float WavingGrassSpeed;

	public float WavingGrassTintR;

	public float WavingGrassTintG;

	public float WavingGrassTintB;

	public float WavingGrassTintA;

	public int NameOffset;

	public int NameLength;

	public CookedSection Heights;

	public CookedSection Holes;

	public CookedSection Alphamaps;

	public CookedSection Details;

	public CookedSection Trees;

	public CookedSection Layers;

	public CookedSection TreePrototypes;

	public CookedSection DetailPrototypes;

	public CookedSection Refs;

	public CookedSection Strings;
}
