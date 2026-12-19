using Ferrite.Content;
using Ferrite.Content.Format;

namespace Ferrite.Export;

/// <summary>RGBA8 picture, rows top-down (as image files store them).</summary>
public sealed class Rgba8Image
{
    public int Width, Height;
    public byte[] Pixels;   // Width * Height * 4
}

/// <summary>GPU (FGTX) and plain (FilteredDeflate RGBA8) textures -> viewable RGBA8.</summary>
public static class TextureDecoder
{
    /// <summary>
    /// Decodes the largest mip no bigger than <paramref name="maxSize"/> (largest side) of a GPU texture on the CPU.
    /// The sampler swizzle is applied (so masks / channel-packed maps look as shaders sample them); a BC5 (RG)
    /// normal map can be turned into a normal-map picture with <paramref name="normalPicture"/>. Ferrite stores rows
    /// bottom-up (Unity order): the result is flipped to top-down unless <paramref name="keepUnityRows"/>.
    /// </summary>
    public static unsafe Rgba8Image DecodeGpuTexture(byte* data, long length, int maxSize = 16384, bool normalPicture = true, bool keepUnityRows = false)
    {
        if (!CookedGpuTexture.TryOpen(data, length, out CookedGpuTexture t) || t.MipCount <= 0 || t.IsVolume) return null;
        var h = t.Header;
        int lvl = t.MipCount - 1;
        for (int i = 0; i < t.MipCount; i++)
            if (t.Mips[i].Width <= maxSize && t.Mips[i].Height <= maxSize) { lvl = i; break; }
        int w = t.Mips[lvl].Width, hh = t.Mips[lvl].Height;
        if (w <= 0 || hh <= 0) return null;
        ReadOnlySpan<byte> src = t.IsArray || t.IsCube ? t.Layer(lvl, 0) : t.Level(lvl);
        byte[] px = GpuTexturePixels.Decode(src, w, hh, h.Format);
        if (px == null) return null;
        bool bc5 = h.Format == GpuPixelFormat.Bc5;
        if (bc5 && normalPicture) RgToNormalPicture(px);
        else Swizzle(px, h.Format, h.SwizzleR, h.SwizzleG, h.SwizzleB, h.SwizzleA);
        var img = new Rgba8Image { Width = w, Height = hh, Pixels = px };
        if (!keepUnityRows) FlipRows(img);
        return img;
    }

    /// <summary>A plain RGBA8 texture (map data: splat, biome, height, alpha …), top-down.</summary>
    public static unsafe Rgba8Image DecodeTexture(byte* data, long length, bool keepUnityRows = false)
    {
        if (!CookedTexture.TryOpen(data, length, out CookedTexture t)) return null;
        if (t.Width <= 0 || t.Height <= 0) return null;
        long need = (long)t.Width * t.Height * 4;
        var px = new byte[Math.Max(need, t.Header.PixelBytes)];
        t.DecodePixels(px);
        if (px.Length != need) Array.Resize(ref px, (int)need);   // base level only
        var img = new Rgba8Image { Width = t.Width, Height = t.Height, Pixels = px };
        if (!keepUnityRows) FlipRows(img);
        return img;
    }

    /// <summary>The sampler swizzle on decoded RGBA8. Decoded BC4 holds its value in R; Identity on BC4 means R only (G/B 0, A 1).</summary>
    public static void Swizzle(byte[] px, GpuPixelFormat fmt, GpuSwizzle sr, GpuSwizzle sg, GpuSwizzle sb, GpuSwizzle sa)
    {
        bool bc4 = fmt == GpuPixelFormat.Bc4;
        if (!bc4 && sr == GpuSwizzle.Identity && sg == GpuSwizzle.Identity && sb == GpuSwizzle.Identity && sa == GpuSwizzle.Identity) return;
        static byte Pick(GpuSwizzle s, byte r, byte g, byte b, byte a, byte self) => s switch
        {
            GpuSwizzle.Zero => 0, GpuSwizzle.One => 255, GpuSwizzle.R => r, GpuSwizzle.G => g, GpuSwizzle.B => b, GpuSwizzle.A => a, _ => self,
        };
        for (int i = 0; i + 3 < px.Length; i += 4)
        {
            byte r = px[i], g = bc4 ? (byte)0 : px[i + 1], b = bc4 ? (byte)0 : px[i + 2], a = bc4 ? (byte)255 : px[i + 3];
            px[i] = Pick(sr, r, g, b, a, r);
            px[i + 1] = Pick(sg, r, g, b, a, g);
            px[i + 2] = Pick(sb, r, g, b, a, b);
            px[i + 3] = Pick(sa, r, g, b, a, a);
        }
    }

    /// <summary>RG tangent-space normal (BC5) -> the familiar blue normal-map picture (B = reconstructed Z).</summary>
    public static void RgToNormalPicture(byte[] px)
    {
        for (int i = 0; i + 3 < px.Length; i += 4)
        {
            float x = px[i] / 127.5f - 1f, y = px[i + 1] / 127.5f - 1f;
            float z = MathF.Sqrt(MathF.Max(0f, 1f - x * x - y * y));
            px[i + 2] = (byte)Math.Clamp((int)((z * 0.5f + 0.5f) * 255f + 0.5f), 0, 255);
            px[i + 3] = 255;
        }
    }

    public static void FlipRows(Rgba8Image img)
    {
        int stride = img.Width * 4;
        var tmp = new byte[stride];
        for (int y = 0; y < img.Height / 2; y++)
        {
            var a = img.Pixels.AsSpan(y * stride, stride);
            var b = img.Pixels.AsSpan((img.Height - 1 - y) * stride, stride);
            a.CopyTo(tmp); b.CopyTo(a); tmp.CopyTo(b);
        }
    }

    /// <summary>Box-downscale so the largest side is at most max (preview sizes).</summary>
    public static Rgba8Image Downscale(Rgba8Image img, int max)
    {
        if (img.Width <= max && img.Height <= max) return img;
        float s = (float)max / Math.Max(img.Width, img.Height);
        int w = Math.Max(1, (int)(img.Width * s)), h = Math.Max(1, (int)(img.Height * s));
        var o = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int x0 = x * img.Width / w, x1 = Math.Max(x0 + 1, (x + 1) * img.Width / w);
                int y0 = y * img.Height / h, y1 = Math.Max(y0 + 1, (y + 1) * img.Height / h);
                int r = 0, g = 0, b = 0, a = 0, n = 0;
                for (int yy = y0; yy < y1; yy++)
                    for (int xx = x0; xx < x1; xx++) { int p = (yy * img.Width + xx) * 4; r += img.Pixels[p]; g += img.Pixels[p + 1]; b += img.Pixels[p + 2]; a += img.Pixels[p + 3]; n++; }
                int q = (y * w + x) * 4;
                o[q] = (byte)(r / n); o[q + 1] = (byte)(g / n); o[q + 2] = (byte)(b / n); o[q + 3] = (byte)(a / n);
            }
        return new Rgba8Image { Width = w, Height = h, Pixels = o };
    }
}
