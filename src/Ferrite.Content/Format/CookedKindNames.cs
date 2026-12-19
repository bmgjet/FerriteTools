using System;

namespace Ferrite.Content.Format;

public static class CookedKindNames
{
	public static string Of(CookedKind kind)
	{
		return kind switch
		{
			CookedKind.Prefab => "prefab", 
			CookedKind.Scene => "scene", 
			CookedKind.Data => "data", 
			CookedKind.StringPool => "string-pool", 
			CookedKind.Model => "model", 
			CookedKind.Mesh => "mesh", 
			CookedKind.ConvexMesh => "convex-mesh", 
			CookedKind.ScriptIndex => "script-index", 
			CookedKind.Clip => "clip", 
			CookedKind.AssetIndex => "asset-index", 
			CookedKind.Texture => "texture", 
			CookedKind.Text => "text", 
			CookedKind.RenderMesh => "render-mesh", 
			CookedKind.GpuTexture => "gpu-texture", 
			CookedKind.RenderMaterial => "render-material", 
			CookedKind.AudioClip => "audio-clip", 
			CookedKind.LodMeshes => "lod-meshes", 
			CookedKind.TerrainData => "terrain-data", 
			CookedKind.LodGroups => "lod-groups", 
			CookedKind.PrefabAttributes => "prefab-attributes", 
			CookedKind.TriangleMeshBvh33 => "triangle-mesh-bvh33", 
			CookedKind.TriangleMeshBvh34 => "triangle-mesh-bvh34", 
			CookedKind.VideoClip => "video-clip", 
			CookedKind.GeneratedLods => "generated-lods", 
			CookedKind.MeasuredLods => "measured-lods", 
			CookedKind.LodChain => "lod-chain", 
			_ => null, 
		};
	}

	public static bool TryParse(string name, out CookedKind kind)
	{
		CookedKind[] values = Enum.GetValues<CookedKind>();
		foreach (CookedKind cookedKind in values)
		{
			if (Of(cookedKind) == name)
			{
				kind = cookedKind;
				return true;
			}
		}
		kind = CookedKind.None;
		return false;
	}
}
