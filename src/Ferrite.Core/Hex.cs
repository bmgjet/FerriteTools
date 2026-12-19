using System.Text;

namespace Ferrite.Core;

/// <summary>Hex + ASCII dump utility (classic 16-bytes-per-line layout).</summary>
public static class Hex
{
    public static string Dump(ReadOnlySpan<byte> data, long baseOffset = 0, int width = 16)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < data.Length; i += width)
        {
            int n = Math.Min(width, data.Length - i);
            sb.Append((baseOffset + i).ToString("X8")).Append(": ");
            for (int j = 0; j < width; j++)
            {
                if (j < n) sb.Append(data[i + j].ToString("X2"));
                else sb.Append("  ");
                sb.Append(j == 7 ? " " : " ");
            }
            sb.Append("  ");
            for (int j = 0; j < n; j++)
            {
                byte b = data[i + j];
                sb.Append(b is >= 32 and < 127 ? (char)b : '.');
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }
}

/// <summary>Printable-ASCII string scanner.</summary>
public static class StringScanner
{
    /// <summary>Finds runs of printable ASCII of at least <paramref name="minLength"/>.</summary>
    public static IEnumerable<(long Offset, string Value)> Scan(byte[] data, int minLength = 6)
    {
        int start = -1;
        for (int i = 0; i <= data.Length; i++)
        {
            bool printable = i < data.Length && data[i] is >= 0x20 and < 0x7F;
            if (printable)
            {
                if (start < 0) start = i;
            }
            else if (start >= 0)
            {
                if (i - start >= minLength)
                    yield return (start, System.Text.Encoding.ASCII.GetString(data, start, i - start));
                start = -1;
            }
        }
    }
}