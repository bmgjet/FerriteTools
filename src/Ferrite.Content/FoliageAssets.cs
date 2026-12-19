using Ferrite.Content.Format;

namespace Ferrite.Content;

public static class FoliageAssets
{
	public static readonly AssetGuid FoliageSpawnScript = AssetGuid.Parse("c1cf4aeadb6d44932b099d70766f0fdd");

	public static readonly AssetGuid FoliagePlacementScript = AssetGuid.Parse("add6da7b9c96a49e289bbb9f1e380854");

	public const string ProceduralFoliage = "assets/prefabs/world/foliage.procmap.v3.prefab";

	public static readonly string[] Prefabs = new string[3] { "assets/prefabs/world/foliage.procmap.v3.prefab", "assets/prefabs/world/foliage.tropical.v3.prefab", "assets/prefabs/world/foliage.v3.prefab" };

	public static AssetId NearMesh(in AssetId mesh)
	{
		return GeneratedLodFormat.Derived("near"u8, in mesh, 0);
	}
}
