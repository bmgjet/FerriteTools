using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct PrefabAttributePrefab
{
	public AssetGuid Prefab;

	public ContentHash Blob;

	public int FirstObject;

	public int GameObjectCount;

	public int AttributeCount;

	public int ContextCount;

	public int ReferringCount;

	public int FirstAsset;

	public int AssetCount;

	public int Reserved;
}
