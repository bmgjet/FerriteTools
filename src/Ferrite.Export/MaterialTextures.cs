using System.Text;
using Ferrite.Content;
using Ferrite.Content.Format;

namespace Ferrite.Export;

/// <summary>Finds the textures of a material reference (a renderer's m_Materials entry) through its cooked RenderMaterial.</summary>
public static class MaterialTextures
{
    // colour-texture slot names, best first (RustBuild's albedo ranking: _MainTex, then rock / terrain style names)
    static readonly string[] AlbedoNames = { "_MainTex", "_BaseColorMap", "_BaseMap", "_AlbedoMap", "_Albedo", "_RockAlbedo", "_DiffuseMap", "_Diffuse" };

    /// <summary>The material's colour (albedo) texture, decoded upright and at most <paramref name="maxSize"/> on its
    /// largest side; null when the material has none or it can't be decoded.</summary>
    public static unsafe Rgba8Image Albedo(FerriteStore store, AssetId material, int maxSize = 512)
    {
        if (store == null || material.Guid.IsEmpty) return null;
        if (!store.TryFindById(RenderMaterialFormat.Id(material), out var mp, out int me) || store.ReadBlob(mp, me) is not byte[] mb) return null;
        fixed (byte* p = mb)
        {
            if (!CookedRenderMaterial.TryOpen(p, mb.Length, out CookedRenderMaterial m)) return null;
            return AlbedoId(m) is { } pick ? Decode(store, pick, maxSize) : null;
        }
    }

    /// <summary>The slot that holds a material's colour texture, or null.</summary>
    internal static RenderMaterialTexture? AlbedoId(CookedRenderMaterial m)
    {
        RenderMaterialTexture? pick = null; int rank = int.MaxValue;
        foreach (var t in m.Textures)
        {
            string n = Encoding.UTF8.GetString(m.String(t.Name));
            int r = Array.FindIndex(AlbedoNames, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            if (r < 0 && (n.Contains("albedo", StringComparison.OrdinalIgnoreCase) || n.Contains("basecolor", StringComparison.OrdinalIgnoreCase)
                || n.Contains("diffuse", StringComparison.OrdinalIgnoreCase))) r = AlbedoNames.Length;
            if (r < 0 || r >= rank) continue;
            if (t.Texture.Guid.IsEmpty && t.Reference.Guid.IsEmpty) continue;
            pick = t; rank = r;
        }
        return pick;
    }

    static readonly string[] NormalNames = { "_BumpMap", "_NormalMap", "_Normal" };

    /// <summary>The slot that holds a material's normal map, or null.</summary>
    internal static RenderMaterialTexture? NormalId(CookedRenderMaterial m)
    {
        foreach (string want in NormalNames)
            foreach (var t in m.Textures)
                if (!(t.Texture.Guid.IsEmpty && t.Reference.Guid.IsEmpty) && Encoding.UTF8.GetString(m.String(t.Name)).Equals(want, StringComparison.OrdinalIgnoreCase)) return t;
        return null;
    }

    internal static unsafe Rgba8Image Decode(FerriteStore store, RenderMaterialTexture t, int maxSize, bool normalPicture = false)
    {
        foreach (var id in new[] { t.Texture, GpuTextureFormat.Id(t.Reference), t.Reference })
        {
            if (id.Guid.IsEmpty || !store.TryFindById(id, out var tp, out int te)) continue;
            var kind = store.KindOf(tp, te);
            if (kind != CookedKind.GpuTexture && kind != CookedKind.Texture) continue;
            if (store.ReadBlob(tp, te) is not byte[] tb) continue;
            fixed (byte* b = tb)
            {
                var img = kind == CookedKind.GpuTexture ? TextureDecoder.DecodeGpuTexture(b, tb.Length, maxSize, normalPicture) : TextureDecoder.DecodeTexture(b, tb.Length);
                if (img != null && kind == CookedKind.Texture && Math.Max(img.Width, img.Height) > maxSize) img = TextureDecoder.Downscale(img, maxSize);
                if (img != null) return img;
            }
        }
        return null;
    }
}
