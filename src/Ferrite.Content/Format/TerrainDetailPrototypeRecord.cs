using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TerrainDetailPrototypeRecord
{
	public int Prototype;

	public int PrototypeTexture;

	public int UsePrototypeMesh;

	public int UseInstancing;

	public int UseDensityScaling;

	public int RenderMode;

	public float MinWidth;

	public float MaxWidth;

	public float MinHeight;

	public float MaxHeight;

	public int NoiseSeed;

	public float NoiseSpread;

	public float Density;

	public float HoleEdgePadding;

	public float HealthyR;

	public float HealthyG;

	public float HealthyB;

	public float HealthyA;

	public float DryR;

	public float DryG;

	public float DryB;

	public float DryA;

	public float AlignToGround;

	public float PositionJitter;

	public float TargetCoverage;
}
