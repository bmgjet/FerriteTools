using System.Numerics;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct RenderMaterialHeader
{
	public uint Magic;

	public ushort Version;

	public CookedKind Kind;

	public RenderMaterialFlags Flags;

	public uint HeaderSize;

	public long TotalSize;

	public AssetId Material;

	public AssetId Shader;

	public AssetId Parent;

	public MaterialFamily Family;

	public MaterialShaderOrigin ShaderOrigin;

	public byte CullMode;

	public byte Reserved0;

	public int RenderQueue;

	public int CustomRenderQueue;

	public Vector4 BaseColor;

	public Vector4 BaseMapScaleOffset;

	public int BaseMap;

	public int NormalMap;

	public float AlphaCutoff;

	public float NormalScale;

	public int Name;

	public int ShaderName;

	public int ShaderPath;

	public int InvalidKeywordCount;

	public CookedSection Textures;

	public CookedSection Constants;

	public CookedSection Keywords;

	public CookedSection Tags;

	public CookedSection DisabledPasses;

	public CookedSection StringOffsets;

	public CookedSection StringData;
}
