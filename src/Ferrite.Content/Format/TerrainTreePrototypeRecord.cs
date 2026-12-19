using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TerrainTreePrototypeRecord
{
	public int Prefab;

	public float BendFactor;

	public int NavMeshLod;
}
