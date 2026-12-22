using Ferrite.Content.Format;

namespace Ferrite.Edit;

/// <summary>Smaller copies of an RGBA8 texture for its mipmaps, each averaged from the level above.</summary>
public static class MipChain
{
    static readonly float[] ToLinear = Enumerable.Range(0, 256).Select(i => { float c = i / 255f; return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f); }).ToArray();

    static byte ToSrgb(float l) => Byte((l <= 0.0031308f ? l * 12.92f : 1.055f * MathF.Pow(l, 1f / 2.4f) - 0.055f) * 255f);

    static byte Byte(float v) => (byte)Math.Clamp((int)(v + 0.5f), 0, 255);

    /// <summary>Every level down to 1x1, the full size first. Colours are averaged as light (sRGB textures), normal maps as directions, and
    /// transparent pixels don't tint their neighbours; cutout textures that keep their coverage do so here too.</summary>
    public static List<byte[]> Build(byte[] rgba, int width, int height, GpuTextureFlags flags)
    {
        bool srgb = (flags & GpuTextureFlags.Srgb) != 0, normal = (flags & GpuTextureFlags.NormalMap) != 0,
            seeThrough = (flags & GpuTextureFlags.AlphaIsTransparency) != 0, coverage = (flags & GpuTextureFlags.PreservedCoverage) != 0;
        var levels = new List<byte[]> { rgba };
        double covered = coverage ? Coverage(rgba, 1f) : 0;
        byte[] above = rgba; int w = width, h = height;
        while (w > 1 || h > 1)
        {
            int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
            var next = new byte[nw * nh * 4];
            byte[] src = above; int sw = w, sh = h;
            void Row(int y)
            {
                int y0 = (int)((long)y * sh / nh), y1 = Math.Max(y0 + 1, (int)((long)(y + 1) * sh / nh));
                for (int x = 0; x < nw; x++)
                {
                    int x0 = (int)((long)x * sw / nw), x1 = Math.Max(x0 + 1, (int)((long)(x + 1) * sw / nw));
                    float r = 0, g = 0, b = 0, a = 0, sum = 0; int n = 0;
                    for (int yy = y0; yy < y1; yy++)
                        for (int xx = x0; xx < x1; xx++, n++)
                        {
                            int p = (yy * sw + xx) * 4;
                            float t = seeThrough ? src[p + 3] + 0.01f : 1f;
                            if (normal) { r += src[p] / 127.5f - 1f; g += src[p + 1] / 127.5f - 1f; b += src[p + 2] / 127.5f - 1f; }
                            else if (srgb) { r += ToLinear[src[p]] * t; g += ToLinear[src[p + 1]] * t; b += ToLinear[src[p + 2]] * t; }
                            else { r += src[p] * t; g += src[p + 1] * t; b += src[p + 2] * t; }
                            sum += t; a += src[p + 3];
                        }
                    int q = (y * nw + x) * 4;
                    if (normal)
                    {
                        float len = MathF.Sqrt(r * r + g * g + b * b);
                        if (len < 1e-5f) { r = g = 0f; b = len = 1f; }
                        next[q] = Byte((r / len + 1f) * 127.5f); next[q + 1] = Byte((g / len + 1f) * 127.5f); next[q + 2] = Byte((b / len + 1f) * 127.5f);
                    }
                    else if (srgb) { next[q] = ToSrgb(r / sum); next[q + 1] = ToSrgb(g / sum); next[q + 2] = ToSrgb(b / sum); }
                    else { next[q] = Byte(r / sum); next[q + 1] = Byte(g / sum); next[q + 2] = Byte(b / sum); }
                    next[q + 3] = Byte(a / n);
                }
            }
            if (nw * nh < 4096) for (int y = 0; y < nh; y++) Row(y); else Parallel.For(0, nh, Row);
            levels.Add(coverage ? KeepCoverage(next, covered) : next);
            above = next; w = nw; h = nh;
        }
        return levels;
    }

    static double Coverage(byte[] px, float scale)
    {
        long n = 0;
        for (int i = 3; i < px.Length; i += 4) if (px[i] * scale >= 127.5f) n++;
        return n / (px.Length / 4.0);
    }

    // averaging thins out leaves and fences until they vanish far away: scale the alpha so as many pixels stay solid
    static byte[] KeepCoverage(byte[] px, double want)
    {
        if (want <= 0 || want >= 1) return px;
        float lo = 0.25f, hi = 4f;
        for (int i = 0; i < 12; i++) { float mid = (lo + hi) / 2f; if (Coverage(px, mid) < want) lo = mid; else hi = mid; }
        var o = (byte[])px.Clone();
        for (int i = 3; i < o.Length; i += 4) o[i] = Byte(o[i] * hi);
        return o;
    }
}
