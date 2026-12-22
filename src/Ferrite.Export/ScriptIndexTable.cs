using Ferrite.Content;

namespace Ferrite.Export;

/// <summary>
/// The table that names MonoBehaviour scripts. Some Ferrite builds ship without it; then scripts lose their names. A copy
/// saved from a client that has one (<see cref="Save"/>, <c>ferrite save-script-index</c>) is used instead: the file named by the
/// FERRITE_SCRIPTINDEX environment variable, else <c>ferrite_scriptindex.bin</c> beside the program. The table is the
/// game's own data, so FerriteTools doesn't carry one.
/// </summary>
public static class ScriptIndexTable
{
    public const string FileName = "ferrite_scriptindex.bin";
    public const string EnvironmentVariable = "FERRITE_SCRIPTINDEX";

    /// <summary>The store's own table, else a valid spare file, else null.</summary>
    public static byte[] Read(FerriteStore store) => Read(store, out _);

    /// <param name="spareFile">the file the table came from, or null when the store has its own (or there is none)</param>
    public static byte[] Read(FerriteStore store, out string spareFile)
    {
        spareFile = null;
        if (store?.ReadTable(AssetId.ScriptIndex) is { } own && IsValid(own)) return own;
        foreach (string f in new[] { Environment.GetEnvironmentVariable(EnvironmentVariable), Path.Combine(AppContext.BaseDirectory, FileName) })
        {
            if (string.IsNullOrEmpty(f) || !File.Exists(f)) continue;
            byte[] spare = File.ReadAllBytes(f);
            if (IsValid(spare)) { spareFile = f; return spare; }
        }
        return null;
    }

    /// <summary>Saves the store's table as a spare for clients without one.</summary>
    public static void Save(FerriteStore store, string file)
    {
        byte[] own = store.ReadTable(AssetId.ScriptIndex);
        if (!IsValid(own)) throw new InvalidDataException("this content folder has no script index to save");
        File.WriteAllBytes(file, own);
    }

    static unsafe bool IsValid(byte[] blob)
    {
        if (blob == null || blob.Length == 0) return false;
        fixed (byte* p = blob) return ScriptIndexView.TryOpen(p, blob.Length, out var si) && si.Count > 0;
    }
}
