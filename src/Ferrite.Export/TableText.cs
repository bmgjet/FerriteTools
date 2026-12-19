using System.Text;
using Ferrite.Content;

namespace Ferrite.Export;

/// <summary>Readable listings of the packs' meta tables (StringPool, ScriptIndex), as RustBuild's Bundle Explorer shows them.</summary>
public static class TableText
{
    /// <summary>StringPool blob → "id  string" rows sorted by string, or null when it isn't a string pool.</summary>
    public static unsafe string StringPool(byte[] blob, out int count)
    {
        count = 0;
        if (blob == null) return null;
        fixed (byte* p = blob)
        {
            if (!StringPoolView.TryOpen(p, blob.Length, out var sp)) return null;
            count = sp.Count;
            var rows = new List<(uint id, string s)>(sp.Count);
            for (int i = 0; i < sp.Count; i++) rows.Add((sp.IdAt(i), Encoding.UTF8.GetString(sp.StringAt(i))));
            rows.Sort((a, b) => string.CompareOrdinal(a.s, b.s));
            var sb = new StringBuilder(rows.Count * 72);
            sb.Append("id".PadRight(12)).Append("string  (").Append(rows.Count.ToString("N0")).Append(" entries, ").Append(sp.PrefabCount.ToString("N0")).Append(" prefabs)\n");
            foreach (var (id, s) in rows) sb.Append(id.ToString().PadRight(12)).Append(s).Append('\n');
            return sb.ToString();
        }
    }

    /// <summary>ScriptIndex blob → "guid  order  script path" rows, or null when it isn't a script index.</summary>
    public static unsafe string ScriptIndex(byte[] blob, out int count)
    {
        count = 0;
        if (blob == null) return null;
        fixed (byte* p = blob)
        {
            if (!ScriptIndexView.TryOpen(p, blob.Length, out var si)) return null;
            count = si.Count;
            var sb = new StringBuilder(si.Count * 90);
            sb.Append("guid".PadRight(34)).Append("order".PadRight(8)).Append("script\n");
            for (int i = 0; i < si.Count; i++)
                sb.Append(si.GuidAt(i).ToString().PadRight(34)).Append(si.ExecutionOrderAt(i).ToString().PadRight(8)).Append(Encoding.UTF8.GetString(si.PathAt(i))).Append('\n');
            return sb.ToString();
        }
    }
}
