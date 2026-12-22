using System.Buffers.Binary;
using System.Numerics;
using Ferrite.Content.Format;
using GpuPixelFormat = Ferrite.Content.Format.GpuPixelFormat;

namespace Ferrite.Edit;

/// <summary>
/// RGBA8 to the block formats Ferrite textures use: BC1 (opaque colour), BC4 (one channel), BC5 (two channels, normal maps) and
/// BC7 (colour with alpha). Each block's colours are fitted with a line (principal axis, then least-squares refinement); BC7 blocks
/// that one line doesn't fit well are also tried as two regions (mode 1, opaque) or with the alpha on its own (mode 5).
/// </summary>
public static class BlockEncoder
{
    public static bool CanEncode(GpuPixelFormat f) => f is GpuPixelFormat.Bc1Rgb or GpuPixelFormat.Bc4 or GpuPixelFormat.Bc5 or GpuPixelFormat.Bc7;

    /// <summary>Encodes one level. BC4 takes the red channel, BC5 red and green. Sizes that aren't a multiple of 4 repeat the edge pixels.</summary>
    public static byte[] Encode(byte[] rgba, int width, int height, GpuPixelFormat format)
    {
        if (!CanEncode(format)) throw new NotSupportedException($"no encoder for {format}");
        if (rgba == null || width <= 0 || height <= 0 || rgba.Length < (long)width * height * 4) throw new ArgumentException("invalid RGBA8 pixels", nameof(rgba));
        int bw = (width + 3) / 4, bh = (height + 3) / 4, unit = GpuTextureFormat.UnitBytes(format);
        var dst = new byte[checked(bw * bh * unit)];
        void Row(int by)
        {
            Span<byte> px = stackalloc byte[64];
            for (int bx = 0; bx < bw; bx++)
            {
                for (int y = 0; y < 4; y++)
                    for (int x = 0; x < 4; x++)
                    {
                        int s = (Math.Min(by * 4 + y, height - 1) * width + Math.Min(bx * 4 + x, width - 1)) * 4;
                        rgba.AsSpan(s, 4).CopyTo(px.Slice((y * 4 + x) * 4, 4));
                    }
                var o = dst.AsSpan((by * bw + bx) * unit, unit);
                switch (format)
                {
                    case GpuPixelFormat.Bc1Rgb: Bc1(px, o); break;
                    case GpuPixelFormat.Bc4: Bc4(px, 0, o); break;
                    case GpuPixelFormat.Bc5: Bc4(px, 0, o); Bc4(px, 1, o[8..]); break;
                    default: Bc7(px, o); break;
                }
            }
        }
        if (bw * bh < 256) for (int y = 0; y < bh; y++) Row(y);
        else Parallel.For(0, bh, Row);
        return dst;
    }

    // ---- BC4: a line of 8 values between the block's extremes, or 6 values plus exact 0 and 255 ----

    static void Bc4(ReadOnlySpan<byte> px, int channel, Span<byte> o)
    {
        Span<int> v = stackalloc int[16];
        int lo = 255, hi = 0, lo6 = 255, hi6 = 0;
        for (int i = 0; i < 16; i++)
        {
            int c = v[i] = px[i * 4 + channel];
            lo = Math.Min(lo, c); hi = Math.Max(hi, c);
            if (c != 0 && c != 255) { lo6 = Math.Min(lo6, c); hi6 = Math.Max(hi6, c); }
        }
        ulong bits = Bc4Fit(v, hi, lo, out long err);
        int e0 = hi, e1 = lo;
        if (err > 0 && (lo == 0 || hi == 255) && lo6 <= hi6)
        {
            ulong b6 = Bc4Fit(v, lo6, hi6, out long err6);   // first end not above the second: 6 values, 0 and 255
            if (err6 < err) { bits = b6; e0 = lo6; e1 = hi6; }
        }
        o[0] = (byte)e0; o[1] = (byte)e1;
        for (int i = 0; i < 6; i++) o[2 + i] = (byte)(bits >> (8 * i));
    }

    static ulong Bc4Fit(ReadOnlySpan<int> v, int e0, int e1, out long err)
    {
        Span<int> pal = stackalloc int[8];
        pal[0] = e0; pal[1] = e1;
        if (e0 > e1) for (int i = 1; i < 7; i++) pal[i + 1] = ((7 - i) * e0 + i * e1) / 7;
        else { for (int i = 1; i < 5; i++) pal[i + 1] = ((5 - i) * e0 + i * e1) / 5; pal[6] = 0; pal[7] = 255; }
        ulong bits = 0; err = 0;
        for (int i = 0; i < 16; i++)
        {
            int best = 0, bd = int.MaxValue;
            for (int k = 0; k < 8; k++) { int d = Math.Abs(pal[k] - v[i]); if (d < bd) { bd = d; best = k; } }
            bits |= (ulong)best << (3 * i); err += bd * bd;
        }
        return bits;
    }

    // ---- lines through a block's colours ----

    /// <summary>The ends of the block's colours along their principal axis.</summary>
    static void Line(ReadOnlySpan<Vector4> c, out Vector4 a, out Vector4 b)
    {
        Vector4 mean = Vector4.Zero, min = c[0], max = c[0];
        foreach (var x in c) { mean += x; min = Vector4.Min(min, x); max = Vector4.Max(max, x); }
        mean /= c.Length;
        // the covariance matrix times the axis, over and over: turns the axis to the direction of most variation
        var axis = max - min;
        float most = 0f; foreach (var x in c) { var d = x - mean; if (d.LengthSquared() > most) { most = d.LengthSquared(); axis = d; } }
        if (most < 1e-3f) { a = b = mean; return; }
        for (int it = 0; it < 8; it++)
        {
            var next = Vector4.Zero;
            foreach (var x in c) { var d = x - mean; next += d * Vector4.Dot(d, axis); }
            float len = next.Length();
            if (len < 1e-6f) break;
            axis = next / len;
        }
        axis = Vector4.Normalize(axis);
        float t0 = float.MaxValue, t1 = float.MinValue;
        foreach (var x in c) { float t = Vector4.Dot(x - mean, axis); t0 = Math.Min(t0, t); t1 = Math.Max(t1, t); }
        a = Vector4.Clamp(mean + axis * t0, Vector4.Zero, new Vector4(255f)); b = Vector4.Clamp(mean + axis * t1, Vector4.Zero, new Vector4(255f));
    }

    /// <summary>The ends that fit the colours best (least squares) when each sits at its chosen weight along the line.</summary>
    static bool Refit(ReadOnlySpan<Vector4> c, ReadOnlySpan<float> w, ref Vector4 a, ref Vector4 b)
    {
        float aa = 0, ab = 0, bb = 0; Vector4 ax = Vector4.Zero, bx = Vector4.Zero;
        for (int i = 0; i < c.Length; i++) { float t = w[i], s = 1f - t; aa += s * s; ab += s * t; bb += t * t; ax += c[i] * s; bx += c[i] * t; }
        float det = aa * bb - ab * ab;
        if (Math.Abs(det) < 1e-4f) return false;
        a = Vector4.Clamp((ax * bb - bx * ab) / det, Vector4.Zero, new Vector4(255f));
        b = Vector4.Clamp((bx * aa - ax * ab) / det, Vector4.Zero, new Vector4(255f));
        return true;
    }

    // ---- BC1 (opaque, 4 colours) ----

    static int To565(Vector4 c) => (int)(c.X * 31f / 255f + 0.5f) << 11 | (int)(c.Y * 63f / 255f + 0.5f) << 5 | (int)(c.Z * 31f / 255f + 0.5f);

    static Vector4 From565(int v)
    {
        int r = v >> 11 & 31, g = v >> 5 & 63, b = v & 31;
        return new Vector4(r << 3 | r >> 2, g << 2 | g >> 4, b << 3 | b >> 2, 0f);
    }

    static void Bc1(ReadOnlySpan<byte> px, Span<byte> o)
    {
        Span<Vector4> c = stackalloc Vector4[16];
        for (int i = 0; i < 16; i++) c[i] = new Vector4(px[i * 4], px[i * 4 + 1], px[i * 4 + 2], 0f);
        Line(c, out var a, out var b);
        Span<Vector4> pal = stackalloc Vector4[4];
        Span<float> w = stackalloc float[16];
        float bestErr = float.MaxValue; int best0 = 0, best1 = 0; uint bestBits = 0;
        for (int pass = 0; pass < 3; pass++)
        {
            int e0 = To565(b), e1 = To565(a);
            if (e0 < e1) (e0, e1) = (e1, e0);   // first end above the second: the opaque 4-colour mode
            pal[0] = From565(e0); pal[1] = From565(e1); pal[2] = (pal[0] * 2f + pal[1]) / 3f; pal[3] = (pal[0] + pal[1] * 2f) / 3f;
            int used = e0 == e1 ? 1 : 4;        // equal ends mean the 3-colour mode: only its first colour is safe
            float err = 0f; uint bits = 0;
            for (int i = 0; i < 16; i++)
            {
                int k = 0; float d = float.MaxValue;
                for (int j = 0; j < used; j++) { float q = (pal[j] - c[i]).LengthSquared(); if (q < d) { d = q; k = j; } }
                bits |= (uint)k << (2 * i); err += d;
                w[i] = k switch { 0 => 1f, 1 => 0f, 2 => 2f / 3f, _ => 1f / 3f };
            }
            if (err < bestErr) { bestErr = err; best0 = e0; best1 = e1; bestBits = bits; }
            if (err < 1f || !Refit(c, w, ref a, ref b)) break;
        }
        BinaryPrimitives.WriteUInt16LittleEndian(o, (ushort)best0); BinaryPrimitives.WriteUInt16LittleEndian(o[2..], (ushort)best1); BinaryPrimitives.WriteUInt32LittleEndian(o[4..], bestBits);
    }

    // ---- BC7, mode 6: one line of 16 colours between two RGBA ends of 7 bits a channel plus a shared lowest bit each ----

    static readonly int[] Weights = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };

    /// <summary>The nearest end that can be stored: 7 bits a channel, and one lowest bit for all four.</summary>
    static Vector4 Quantize(Vector4 v, bool opaque)
    {
        Vector4 best = default; float bd = float.MaxValue;
        for (int p = opaque ? 1 : 0; p < 2; p++)   // an opaque block needs the bit set: 255 is odd
        {
            var q = new Vector4(Q(v.X, p), Q(v.Y, p), Q(v.Z, p), Q(v.W, p));
            float d = (q - v).LengthSquared();
            if (d < bd) { bd = d; best = q; }
        }
        return best;
        static float Q(float x, int p) => Math.Clamp((int)MathF.Round((x - p) / 2f), 0, 127) * 2 + p;
    }

    static void Bc7(ReadOnlySpan<byte> px, Span<byte> o)
    {
        Span<Vector4> c = stackalloc Vector4[16];
        bool opaque = true;
        for (int i = 0; i < 16; i++) { c[i] = new Vector4(px[i * 4], px[i * 4 + 1], px[i * 4 + 2], px[i * 4 + 3]); opaque &= px[i * 4 + 3] == 255; }
        Line(c, out var a, out var b);
        Span<float> w = stackalloc float[16];
        Span<int> idx = stackalloc int[16], bestIdx = stackalloc int[16];
        Span<Vector4> pal = stackalloc Vector4[16];
        float bestErr = float.MaxValue; Vector4 best0 = default, best1 = default;
        for (int pass = 0; pass < 3; pass++)
        {
            var e0 = Quantize(a, opaque); var e1 = Quantize(b, opaque);
            for (int k = 0; k < 16; k++) pal[k] = Floor((e0 * (64 - Weights[k]) + e1 * Weights[k] + new Vector4(32f)) / 64f);
            float err = 0f;
            for (int i = 0; i < 16; i++)
            {
                int at = 0; float d = float.MaxValue;
                for (int k = 0; k < 16; k++) { float q = (pal[k] - c[i]).LengthSquared(); if (q < d) { d = q; at = k; } }
                idx[i] = at; err += d; w[i] = Weights[at] / 64f;
            }
            if (err < bestErr) { bestErr = err; best0 = e0; best1 = e1; idx.CopyTo(bestIdx); }
            if (err < 1f || !Refit(c, w, ref a, ref b)) break;
        }
        var bits = new Bits();
        // hard edges between colours, or alpha that doesn't follow the colour
        if (bestErr > 200f && (opaque ? Mode1(c, bestErr, ref bits) : Mode5(c, bestErr, ref bits))) { bits.Write(o); return; }

        if (bestIdx[0] >= 8)   // the first pixel's index is stored without its top bit: turn the line round
        {
            (best0, best1) = (best1, best0);
            for (int i = 0; i < 16; i++) bestIdx[i] = 15 - bestIdx[i];
        }
        bits = new Bits();
        bits.Put(1 << 6, 7);
        for (int ch = 0; ch < 4; ch++) { bits.Put((int)best0[ch] >> 1, 7); bits.Put((int)best1[ch] >> 1, 7); }
        bits.Put((int)best0.X & 1, 1); bits.Put((int)best1.X & 1, 1);
        for (int i = 0; i < 16; i++) bits.Put(bestIdx[i], i == 0 ? 3 : 4);
        bits.Write(o);
    }

    struct Bits
    {
        ulong _lo, _hi; int _at;
        public void Put(int v, int n) { for (int i = 0; i < n; i++, _at++) if ((v >> i & 1) != 0) { if (_at < 64) _lo |= 1UL << _at; else _hi |= 1UL << (_at - 64); } }
        public readonly void Write(Span<byte> o) { BinaryPrimitives.WriteUInt64LittleEndian(o, _lo); BinaryPrimitives.WriteUInt64LittleEndian(o[8..], _hi); }
    }

    /// <summary>Fits colours to a line of <paramref name="weights"/>' steps between two ends of a given precision; returns the squared error.</summary>
    static float Fit(ReadOnlySpan<Vector4> c, ReadOnlySpan<int> weights, bool sixBitsShared, Span<int> idx, out Vector4 best0, out Vector4 best1)
    {
        Line(c, out var a, out var b);
        Span<Vector4> pal = stackalloc Vector4[8];
        Span<float> w = stackalloc float[16];
        Span<int> now = stackalloc int[16];
        float best = float.MaxValue; best0 = best1 = default;
        for (int pass = 0; pass < 3; pass++)
        {
            Vector4 e0, e1;
            if (!sixBitsShared) { e0 = Seven(a); e1 = Seven(b); }
            else
            {
                // both ends share the lowest bit
                Vector4 p0 = Six(a, 0), p1 = Six(b, 0), q0 = Six(a, 1), q1 = Six(b, 1);
                bool one = (q0 - a).LengthSquared() + (q1 - b).LengthSquared() < (p0 - a).LengthSquared() + (p1 - b).LengthSquared();
                e0 = one ? q0 : p0; e1 = one ? q1 : p1;
            }
            for (int k = 0; k < weights.Length; k++) pal[k] = Floor((e0 * (64 - weights[k]) + e1 * weights[k] + new Vector4(32f)) / 64f);
            float err = 0f;
            for (int i = 0; i < c.Length; i++)
            {
                int at = 0; float d = float.MaxValue;
                for (int k = 0; k < weights.Length; k++) { float q = (pal[k] - c[i]).LengthSquared(); if (q < d) { d = q; at = k; } }
                now[i] = at; err += d; w[i] = weights[at] / 64f;
            }
            if (err < best) { best = err; best0 = e0; best1 = e1; now[..c.Length].CopyTo(idx); }
            if (err < 1f || !Refit(c, w[..c.Length], ref a, ref b)) break;
        }
        return best;
    }

    // stored ends widened to 8 bits as the decoder does
    static float Widen7(int v) => v << 1 | v >> 6;
    static Vector4 Seven(Vector4 v) { static float Q(float x) => Widen7(Math.Clamp((int)(x * 127f / 255f + 0.5f), 0, 127)); return new(Q(v.X), Q(v.Y), Q(v.Z), 0f); }
    static Vector4 Six(Vector4 v, int p) { float Q(float x) => Widen7(Math.Clamp((int)MathF.Round((x * 127f / 255f - p) / 2f), 0, 63) * 2 + p); return new(Q(v.X), Q(v.Y), Q(v.Z), 0f); }

    /// <summary>Mode 1: the block split in two regions, each with its own line of 8 opaque colours. False when no split beats <paramref name="limit"/>.</summary>
    static bool Mode1(ReadOnlySpan<Vector4> px, float limit, ref Bits bits)
    {
        Span<Vector4> part = stackalloc Vector4[16];
        Span<Vector4> c = stackalloc Vector4[16];
        for (int i = 0; i < 16; i++) c[i] = px[i] with { W = 0f };
        // the splits whose regions lie closest to a line each
        Span<int> top = stackalloc int[4]; Span<float> cost = stackalloc float[4];
        cost.Fill(float.MaxValue);
        for (int s = 0; s < 64; s++)
        {
            float off = OffLine(c, Splits[s], 0, part) + OffLine(c, Splits[s], 1, part);
            for (int k = 0; k < 4; k++)
                if (off < cost[k])
                {
                    for (int j = 3; j > k; j--) { cost[j] = cost[j - 1]; top[j] = top[j - 1]; }
                    cost[k] = off; top[k] = s; break;
                }
        }
        Span<int> idx = stackalloc int[16], bestIdx = stackalloc int[16], sub = stackalloc int[16];
        Span<Vector4> ends = stackalloc Vector4[4], bestEnds = stackalloc Vector4[4];
        float best = limit; int split = -1;
        foreach (int s in top)
        {
            float err = 0f;
            for (int r = 0; r < 2; r++)
            {
                int n = Take(c, Splits[s], r, part);
                err += Fit(part[..n], Weights3, true, sub, out ends[r * 2], out ends[r * 2 + 1]);
                for (int i = 0, k = 0; i < 16; i++) if ((Splits[s] >> i & 1) == r) idx[i] = sub[k++];
            }
            if (err < best) { best = err; split = s; idx.CopyTo(bestIdx); ends.CopyTo(bestEnds); }
        }
        if (split < 0) return false;
        for (int r = 0; r < 2; r++)
            if (bestIdx[r == 0 ? 0 : SecondAnchor[split]] >= 4)
            {
                (bestEnds[r * 2], bestEnds[r * 2 + 1]) = (bestEnds[r * 2 + 1], bestEnds[r * 2]);
                for (int i = 0; i < 16; i++) if ((Splits[split] >> i & 1) == r) bestIdx[i] = 7 - bestIdx[i];
            }
        bits = new Bits();
        bits.Put(1 << 1, 2); bits.Put(split, 6);
        for (int ch = 0; ch < 3; ch++) for (int e = 0; e < 4; e++) bits.Put((int)bestEnds[e][ch] >> 2, 6);
        for (int r = 0; r < 2; r++) bits.Put((int)bestEnds[r * 2].X >> 1 & 1, 1);
        for (int i = 0; i < 16; i++) bits.Put(bestIdx[i], i == 0 || i == SecondAnchor[split] ? 2 : 3);
        return true;
    }

    static int Take(ReadOnlySpan<Vector4> c, int split, int region, Span<Vector4> part)
    {
        int n = 0;
        for (int i = 0; i < 16; i++) if ((split >> i & 1) == region) part[n++] = c[i];
        return n;
    }

    /// <summary>How far a region's colours lie from their best line (squared).</summary>
    static float OffLine(ReadOnlySpan<Vector4> c, int split, int region, Span<Vector4> part)
    {
        int n = Take(c, split, region, part);
        Vector4 mean = Vector4.Zero; for (int i = 0; i < n; i++) mean += part[i]; mean /= n;
        Vector4 axis = Vector4.Zero; float all = 0f, most = 0f;
        for (int i = 0; i < n; i++) { part[i] -= mean; float d = part[i].LengthSquared(); all += d; if (d > most) { most = d; axis = part[i]; } }
        if (most < 1e-3f) return 0f;
        for (int it = 0; it < 3; it++)
        {
            var next = Vector4.Zero; for (int i = 0; i < n; i++) next += part[i] * Vector4.Dot(part[i], axis);
            float len = next.Length(); if (len < 1e-6f) break; axis = next / len;
        }
        float on = 0f, l2 = axis.LengthSquared(); for (int i = 0; i < n; i++) { float t = Vector4.Dot(part[i], axis); on += t * t / l2; }
        return Math.Max(0f, all - on);
    }

    /// <summary>Mode 5: a line of 4 colours, and 4 alpha values of its own per pixel. False when that doesn't beat <paramref name="limit"/>.</summary>
    static bool Mode5(ReadOnlySpan<Vector4> px, float limit, ref Bits bits)
    {
        Span<Vector4> c = stackalloc Vector4[16];
        float lo = 255f, hi = 0f;
        for (int i = 0; i < 16; i++) { c[i] = px[i] with { W = 0f }; lo = Math.Min(lo, px[i].W); hi = Math.Max(hi, px[i].W); }
        Span<int> ci = stackalloc int[16], ai = stackalloc int[16], pal = stackalloc int[4];
        float err = Fit(c, Weights2, false, ci, out var e0, out var e1);
        int a0 = (int)lo, a1 = (int)hi;
        for (int k = 0; k < 4; k++) pal[k] = ((64 - Weights2[k]) * a0 + Weights2[k] * a1 + 32) >> 6;
        for (int i = 0; i < 16; i++)
        {
            int at = 0; float d = float.MaxValue;
            for (int k = 0; k < 4; k++) { float q = pal[k] - px[i].W; if (q * q < d) { d = q * q; at = k; } }
            ai[i] = at; err += d;
        }
        if (err >= limit) return false;
        if (ci[0] >= 2) { (e0, e1) = (e1, e0); for (int i = 0; i < 16; i++) ci[i] = 3 - ci[i]; }
        if (ai[0] >= 2) { (a0, a1) = (a1, a0); for (int i = 0; i < 16; i++) ai[i] = 3 - ai[i]; }
        bits = new Bits();
        bits.Put(1 << 5, 6); bits.Put(0, 2);
        for (int ch = 0; ch < 3; ch++) { bits.Put((int)e0[ch] >> 1, 7); bits.Put((int)e1[ch] >> 1, 7); }
        bits.Put(a0, 8); bits.Put(a1, 8);
        for (int i = 0; i < 16; i++) bits.Put(ci[i], i == 0 ? 1 : 2);
        for (int i = 0; i < 16; i++) bits.Put(ai[i], i == 0 ? 1 : 2);
        return true;
    }

    static readonly int[] Weights3 = { 0, 9, 18, 27, 37, 46, 55, 64 }, Weights2 = { 0, 21, 43, 64 };

    /// <summary>BC7's 64 two-region splits: bit i set = pixel i belongs to the second region.</summary>
    static readonly ushort[] Splits =
    {
        0xCCCC, 0x8888, 0xEEEE, 0xECC8, 0xC880, 0xFEEC, 0xFEC8, 0xEC80,
        0xC800, 0xFFEC, 0xFE80, 0xE800, 0xFFE8, 0xFF00, 0xFFF0, 0xF000,
        0xF710, 0x008E, 0x7100, 0x08CE, 0x008C, 0x7310, 0x3100, 0x8CCE,
        0x088C, 0x3110, 0x6666, 0x366C, 0x17E8, 0x0FF0, 0x718E, 0x399C,
        0xAAAA, 0xF0F0, 0x5A5A, 0x33CC, 0x3C3C, 0x55AA, 0x9696, 0xA55A,
        0x73CE, 0x13C8, 0x324C, 0x3BDC, 0x6996, 0xC33C, 0x9966, 0x0660,
        0x0272, 0x04E4, 0x4E40, 0x2720, 0xC936, 0x936C, 0x39C6, 0x639C,
        0x9336, 0x9CC6, 0x817E, 0xE718, 0xCCF0, 0x0FCC, 0x7744, 0xEE22,
    };

    /// <summary>The pixel of the second region whose index is stored one bit shorter, per split.</summary>
    static readonly byte[] SecondAnchor =
    {
        15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15,
        15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2,
        15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6,
        6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15,
    };

    static Vector4 Floor(Vector4 v) => new(MathF.Floor(v.X), MathF.Floor(v.Y), MathF.Floor(v.Z), MathF.Floor(v.W));
}
