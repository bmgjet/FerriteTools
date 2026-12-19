namespace Ferrite.Content;

public static class RustStreamBits
{
	public const int VertexColorShift = 16;

	public const int VertexAlphaShift = 18;

	public const uint DetailOnUv1 = 1048576u;

	public const uint OcclusionOnUv1 = 2097152u;

	public const uint EmissionOnUv1 = 4194304u;

	public const uint BlendMaskOnUv1 = 8388608u;

	public const int DetailVertexColorShift = 24;

	public const int DetailVertexAlphaShift = 26;

	public const uint DetailAlphaToMask = 268435456u;

	public const uint BlendMaskFromVertex = 536870912u;

	public const uint All = 1073676288u;

	public const uint ColorBits = 1057947648u;

	public const uint Uv1Bits = 15728640u;
}
