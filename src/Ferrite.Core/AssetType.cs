namespace Ferrite.Core;

/// <summary>
/// Asset type codes used by the Ferrite engine (ferrite-cook).
/// Source: reverse-engineered from the type enum string embedded in client.fpack
/// (secC[350479]): "Prefab=1,Scene=2,Data=3,StringPool=4,Model=5,Mesh=6,ConvexMesh=7,
/// ScriptIndex=8,Clip=9,AssetIndex=10,Texture=11,Text=12,RenderMesh=13,GpuTexture=14,
/// RenderMaterial=15,AudioClip=16,LodMeshes=17,TerrainData=18,LodGroups=19,
/// PrefabAttributes=20,TriangleMeshBvh33=21,TriangleMeshBvh34=22,VideoClip=23,
/// GeneratedLods=24,MeasuredLods=25,LodChain=26".
/// Verified 1:1 against the store folder layout and the FPAK file index (secE).
/// </summary>
public enum AssetType : ushort
{
    Prefab = 1,
    Scene = 2,
    Data = 3,
    StringPool = 4,
    Model = 5,
    Mesh = 6,
    ConvexMesh = 7,
    ScriptIndex = 8,
    Clip = 9,
    AssetIndex = 10,
    Texture = 11,
    Text = 12,
    RenderMesh = 13,
    GpuTexture = 14,
    RenderMaterial = 15,
    AudioClip = 16,
    LodMeshes = 17,
    TerrainData = 18,
    LodGroups = 19,
    PrefabAttributes = 20,
    TriangleMeshBvh33 = 21,
    TriangleMeshBvh34 = 22,
    VideoClip = 23,
    GeneratedLods = 24,
    MeasuredLods = 25,
    LodChain = 26,
}

/// <summary>Helpers mapping asset types to on-disk store folders and container magics.</summary>
public static class AssetTypeExtensions
{
    /// <summary>The store sub-folder name used for this type (null when no folder exists).</summary>
    public static string? FolderName(this AssetType type) => type switch
    {
        AssetType.Prefab => "prefab",
        AssetType.Scene => "scene",
        AssetType.Data => "data",
        AssetType.Model => "model",
        AssetType.Mesh => "mesh",
        AssetType.ConvexMesh => "convex-mesh",
        AssetType.ScriptIndex => "script-index",
        AssetType.Clip => "clip",
        AssetType.Texture => "texture",
        AssetType.Text => "text",
        AssetType.RenderMesh => "render-mesh",
        AssetType.GpuTexture => "gpu-texture",
        AssetType.RenderMaterial => "render-material",
        AssetType.AudioClip => "audio-clip",
        AssetType.PrefabAttributes => "prefab-attributes",
        AssetType.TriangleMeshBvh33 => "triangle-mesh-bvh33",
        AssetType.TriangleMeshBvh34 => "triangle-mesh-bvh34",
        AssetType.VideoClip => "video-clip",
        AssetType.LodChain => "lod-chain",
        _ => null,
    };

    /// <summary>Container magic (4 ASCII chars) used by .fblk files of this type.</summary>
    public static string ContainerMagic(this AssetType type) => type switch
    {
        AssetType.Prefab or AssetType.Scene or AssetType.Data or AssetType.Model
            or AssetType.ScriptIndex or AssetType.PrefabAttributes or AssetType.LodChain
            or AssetType.LodMeshes or AssetType.AssetIndex => "FCAB",
        AssetType.Mesh => "FMSH",
        AssetType.ConvexMesh or AssetType.TriangleMeshBvh33 or AssetType.TriangleMeshBvh34 => "FCOL",
        AssetType.Clip => "FCLP",
        AssetType.Texture => "FTEX",
        AssetType.Text => "FTXT",
        AssetType.RenderMesh => "FRMS",
        AssetType.GpuTexture => "FGTX",
        AssetType.RenderMaterial => "FMTL",
        AssetType.AudioClip => "FACL",
        AssetType.VideoClip => "FVCL",
        _ => "????",
    };
}