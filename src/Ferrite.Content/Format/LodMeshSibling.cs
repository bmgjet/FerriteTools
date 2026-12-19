using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct LodMeshSibling
{
	public AssetId Mesh;

	public int Level;

	public int Reserved;
}
