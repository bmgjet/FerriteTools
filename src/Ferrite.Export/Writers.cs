using System.Collections;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace Ferrite.Export;

/// <summary>Minimal PNG writer (8-bit RGBA or greyscale, 16-bit greyscale).</summary>
public static class PngWriter
{
    public static void WriteRgba(string path, Rgba8Image img) => Write(path, img.Width, img.Height, 6, 8, img.Pixels);

    public static byte[] EncodeRgba(Rgba8Image img)
    {
        using var ms = new MemoryStream();
        WriteStream(ms, img.Width, img.Height, 6, 8, img.Pixels);
        return ms.ToArray();
    }

    public static void WriteGray8(string path, int w, int h, byte[] px) => Write(path, w, h, 0, 8, px);

    /// <summary>16-bit greyscale; samples are host values (written big-endian as PNG requires).</summary>
    public static void WriteGray16(string path, int w, int h, ushort[] px)
    {
        var b = new byte[px.Length * 2];
        for (int i = 0; i < px.Length; i++) { b[i * 2] = (byte)(px[i] >> 8); b[i * 2 + 1] = (byte)px[i]; }
        Write(path, w, h, 0, 16, b);
    }

    static void Write(string path, int w, int h, byte colourType, byte depth, byte[] px)
    {
        using var fs = File.Create(path);
        WriteStream(fs, w, h, colourType, depth, px);
    }

    static void WriteStream(Stream fs, int w, int h, byte colourType, byte depth, byte[] px)
    {
        int bpp = (colourType == 6 ? 4 : 1) * depth / 8, stride = w * bpp;
        fs.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var ihdr = new byte[13];
        Be(ihdr, 0, (uint)w); Be(ihdr, 4, (uint)h); ihdr[8] = depth; ihdr[9] = colourType;
        Chunk(fs, "IHDR", ihdr);
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true))
                for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(px, y * stride, stride); }
            Chunk(fs, "IDAT", ms.ToArray());
        }
        Chunk(fs, "IEND", Array.Empty<byte>());
    }

    static void Be(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; Be(len, 0, (uint)data.Length); s.Write(len);
        var t = Encoding.ASCII.GetBytes(type);
        s.Write(t); s.Write(data);
        uint crc = Crc(Crc(0xFFFFFFFFu, t), data) ^ 0xFFFFFFFFu;
        var c = new byte[4]; Be(c, 0, crc); s.Write(c);
    }

    static uint[] _table;
    static uint Crc(uint crc, byte[] d)
    {
        if (_table == null)
        {
            var t = new uint[256];
            for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; t[n] = c; }
            _table = t;
        }
        foreach (byte b in d) crc = _table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}

/// <summary>Wavefront OBJ. Unity is left-handed: X is negated and the winding reversed (the usual Unity -> OBJ convention).</summary>
public static class ObjWriter
{
    public static string Write(MeshData m, string name = null)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("# Ferrite mesh ").Append(m.Name).Append(", ").Append(m.Positions.Length).Append(" vertices, ").Append(m.TriangleCount).Append(" triangles\n");
        sb.Append("o ").Append(string.IsNullOrEmpty(name) ? (string.IsNullOrEmpty(m.Name) ? "mesh" : m.Name) : name).Append('\n');
        foreach (var p in m.Positions) sb.AppendFormat(ci, "v {0:R} {1:R} {2:R}\n", -p.X, p.Y, p.Z);
        if (m.Uv0 != null) foreach (var t in m.Uv0) sb.AppendFormat(ci, "vt {0:R} {1:R}\n", t.X, t.Y);
        if (m.Normals != null) foreach (var n in m.Normals) sb.AppendFormat(ci, "vn {0:R} {1:R} {2:R}\n", -n.X, n.Y, n.Z);
        bool uv = m.Uv0 != null, nr = m.Normals != null;
        string V(int i) { int k = i + 1; return uv && nr ? $"{k}/{k}/{k}" : uv ? $"{k}/{k}" : nr ? $"{k}//{k}" : k.ToString(ci); }
        for (int s = 0; s < m.Submeshes.Count; s++)
        {
            sb.Append("g part").Append(s).Append('\n');
            var idx = m.Submeshes[s];
            for (int i = 0; i + 2 < idx.Length; i += 3) sb.Append("f ").Append(V(idx[i])).Append(' ').Append(V(idx[i + 2])).Append(' ').Append(V(idx[i + 1])).Append('\n');
        }
        return sb.ToString();
    }
}

public static class WavWriter
{
    /// <summary>16-bit PCM little-endian samples (interleaved) -> .wav.</summary>
    public static void WritePcm16(string path, byte[] pcm, int rate, int channels)
    {
        using var bw = new BinaryWriter(File.Create(path));
        bw.Write("RIFF"u8); bw.Write(36 + pcm.Length); bw.Write("WAVE"u8);
        bw.Write("fmt "u8); bw.Write(16); bw.Write((short)1); bw.Write((short)channels); bw.Write(rate);
        bw.Write(rate * channels * 2); bw.Write((short)(channels * 2)); bw.Write((short)16);
        bw.Write("data"u8); bw.Write(pcm.Length); bw.Write(pcm);
    }
}

/// <summary>Tiny JSON writer for dictionaries / lists / primitives (what the exporters build).</summary>
public static class Json
{
    public static string Write(object o, int maxChars = int.MaxValue)
    {
        var sb = new StringBuilder();
        W(sb, o, 0, maxChars);
        return sb.ToString();
    }

    static void W(StringBuilder sb, object o, int d, int max)
    {
        if (sb.Length > max) return;
        string ind = new(' ', d * 2);
        switch (o)
        {
            case null: sb.Append("null"); return;
            case string s: Str(sb, s); return;
            case bool b: sb.Append(b ? "true" : "false"); return;
            case float f: sb.Append(float.IsFinite(f) ? f.ToString("R", CultureInfo.InvariantCulture) : "null"); return;
            case double db: sb.Append(double.IsFinite(db) ? db.ToString("R", CultureInfo.InvariantCulture) : "null"); return;
            case Vector2 v2: sb.Append('[').Append(F(v2.X)).Append(", ").Append(F(v2.Y)).Append(']'); return;
            case Vector3 v3: sb.Append('[').Append(F(v3.X)).Append(", ").Append(F(v3.Y)).Append(", ").Append(F(v3.Z)).Append(']'); return;
            case Vector4 v4: sb.Append('[').Append(F(v4.X)).Append(", ").Append(F(v4.Y)).Append(", ").Append(F(v4.Z)).Append(", ").Append(F(v4.W)).Append(']'); return;
            case Enum e: Str(sb, e.ToString()); return;
            case IDictionary dict:
            {
                sb.Append("{\n");
                int k = 0;
                foreach (DictionaryEntry e in dict)
                {
                    if (k++ > 0) sb.Append(",\n");
                    sb.Append(ind).Append("  "); Str(sb, Convert.ToString(e.Key, CultureInfo.InvariantCulture)); sb.Append(": ");
                    W(sb, e.Value, d + 1, max);
                    if (sb.Length > max) { sb.Append("\n…"); return; }
                }
                sb.Append('\n').Append(ind).Append('}');
                return;
            }
            case IList list:
            {
                bool tall = list.Count > 16 || (list.Count > 0 && list[0] is IDictionary or IList);
                sb.Append(tall ? "[\n" : "[");
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) sb.Append(tall ? ",\n" : ", ");
                    if (tall) sb.Append(ind).Append("  ");
                    W(sb, list[i], d + 1, max);
                    if (sb.Length > max) { sb.Append("\n…"); return; }
                }
                if (tall) sb.Append('\n').Append(ind);
                sb.Append(']');
                return;
            }
            case IFormattable fm: sb.Append(fm.ToString(null, CultureInfo.InvariantCulture)); return;
            default: Str(sb, o.ToString()); return;
        }
    }

    static string F(float f) => float.IsFinite(f) ? f.ToString("R", CultureInfo.InvariantCulture) : "null";

    static void Str(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (char c in s)
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); break;
            }
        sb.Append('"');
    }
}
