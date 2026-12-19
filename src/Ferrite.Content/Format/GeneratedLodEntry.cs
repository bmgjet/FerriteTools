using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct GeneratedLodEntry
{
	public AssetId Mesh;

	public Vector4 Sphere;

	public int LevelCount;

	public int Triangles0;

	public GeneratedLodErrors Errors;

	public GeneratedLodTriangles Triangles;
}
