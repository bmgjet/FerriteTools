namespace Ferrite.Content;

public static class AssetSceneLabels
{
	public const string Prefix = "ferrite.server-asset-scene:";

	public static readonly string[] AutoLoadScenes = new string[3] { "AssetScene-bootstrap", "AssetScene-prefabs", "AssetScene-world" };

	[AllowAllocations("the cook labels assets and the warmup searches by label: load time")]
	public static string For(string scene)
	{
		return "ferrite.server-asset-scene:" + scene;
	}
}
