using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TerrainTreeRecord
{
	public float X;

	public float Y;

	public float Z;

	public float WidthScale;

	public float HeightScale;

	public float Rotation;

	public byte ColorR;

	public byte ColorG;

	public byte ColorB;

	public byte ColorA;

	public byte LightmapR;

	public byte LightmapG;

	public byte LightmapB;

	public byte LightmapA;

	public int PrototypeIndex;
}
