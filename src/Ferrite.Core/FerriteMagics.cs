namespace Ferrite.Core;

/// <summary>
/// FourCC magic constants observed in the Ferrite engine (Rust "new-engine" branch).
/// All values are the little-endian u32 as stored in files; the ASCII rendering is given too.
/// </summary>
public static class FerriteMagics
{
    // Container magics
    public const uint FPAK = 0x4B415046; // "FPAK" - pack archive (client.fpack / server.fpack)
    public const uint FACL = 0x4C434146; // "FACL" - audio clip block (.fblk)
    public const uint FCAB = 0x42414346; // "FCAB" - generic asset bundle (.fblk)
    public const uint FGTX = 0x58544746; // "FGTX" - GPU texture (.fblk)
    public const uint FMSH = 0x48534D46; // "FMSH" - mesh (.fblk)
    public const uint FTEX = 0x58455446; // "FTEX" - texture (.fblk)
    public const uint FTXT = 0x54585446; // "FTXT" - text asset (.fblk)
    public const uint FCLP = 0x504C4346; // "FCLP" - animation clip (.fblk)
    public const uint FRMS = 0x534D5246; // "FRMS" - render mesh (.fblk)
    public const uint FMTL = 0x544C4D46; // "FMTL" - render material (.fblk)
    public const uint FCOL = 0x4C4F4346; // "FCOL" - collision mesh / BVH (.fblk)
    public const uint FVCL = 0x4C435646; // "FVCL" - video clip (.fblk)

    // Pack footer / section magics
    public const uint FPXT = 0x54585046; // "FPXT" - pack footer terminator (last 4 bytes of an FPAK)
    public const uint FCKS = 0x534B4346; // "FCKS" - pack section: cooked/key store (Brotli-compressed)
    public const uint FGL2 = 0x324C4746; // "FGL2" - pack section: game library (contains one big FCAB v1)
    public const uint FMS1 = 0x31534D46; // "FMS1" - pack section: material/shader records (FMSM)
    public const uint FMSM = 0x4D534D46; // "FMSM" - material record magic inside FMS1

    // .fblk file footer magic (16 bytes: "FBKT" + u32(0) + u64 fileHash == secE index hash; universal)
    public const uint FBKT = 0x544B4246; // "FBKT"

    /// <summary>Renders a magic constant as its 4-char ASCII tag.</summary>
    public static string Tag(uint magic) =>
        new string(new[]
        {
            (char)(magic & 0xFF),
            (char)((magic >> 8) & 0xFF),
            (char)((magic >> 16) & 0xFF),
            (char)((magic >> 24) & 0xFF),
        });

    /// <summary>Parses the first 4 bytes of a buffer as a u32 magic.</summary>
    public static uint ReadMagic(ReadOnlySpan<byte> data) => Le.U32(data, 0);

    /// <summary>Maps a container magic to the asset type it primarily carries (null for polymorphic containers).</summary>
    public static AssetType? PrimaryType(string magic) => magic switch
    {
        "FACL" => AssetType.AudioClip,
        "FGTX" => AssetType.GpuTexture,
        "FMSH" => AssetType.Mesh,
        "FTEX" => AssetType.Texture,
        "FTXT" => AssetType.Text,
        "FCLP" => AssetType.Clip,
        "FRMS" => AssetType.RenderMesh,
        "FMTL" => AssetType.RenderMaterial,
        "FVCL" => AssetType.VideoClip,
        "FCOL" => AssetType.ConvexMesh, // also Bvh33/Bvh34 via header u16@6
        "FCAB" => null,                 // polymorphic: Prefab/Scene/Data/Model/ScriptIndex/PrefabAttributes/LodChain/...
        _ => null,
    };

    /// <summary>All known container magics.</summary>
    public static readonly string[] ContainerMagics =
    [
        "FACL", "FCAB", "FGTX", "FMSH", "FTEX", "FTXT", "FCLP", "FRMS", "FMTL", "FCOL", "FVCL",
    ];
}