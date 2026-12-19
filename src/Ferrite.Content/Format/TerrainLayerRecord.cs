using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TerrainLayerRecord
{
	public const int MissingLayer = -2;

	public int Asset;

	public int DiffuseTexture;

	public int NormalMapTexture;

	public int MaskMapTexture;

	public int NameOffset;

	public int NameLength;

	public float TileSizeX;

	public float TileSizeY;

	public float TileOffsetX;

	public float TileOffsetY;

	public float SpecularR;

	public float SpecularG;

	public float SpecularB;

	public float SpecularA;

	public float Metallic;

	public float Smoothness;

	public float NormalScale;

	public int SmoothnessSource;

	public float DiffuseRemapMinX;

	public float DiffuseRemapMinY;

	public float DiffuseRemapMinZ;

	public float DiffuseRemapMinW;

	public float DiffuseRemapMaxX;

	public float DiffuseRemapMaxY;

	public float DiffuseRemapMaxZ;

	public float DiffuseRemapMaxW;

	public float MaskMapRemapMinX;

	public float MaskMapRemapMinY;

	public float MaskMapRemapMinZ;

	public float MaskMapRemapMinW;

	public float MaskMapRemapMaxX;

	public float MaskMapRemapMaxY;

	public float MaskMapRemapMaxZ;

	public float MaskMapRemapMaxW;
}
