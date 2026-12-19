using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct RenderMaterialTexture
{
	public int Name;

	public MaterialTextureSource Source;

	public byte Reserved0;

	public ushort Reserved1;

	public AssetId Reference;

	public AssetId Texture;

	public Vector4 ScaleOffset;
}
