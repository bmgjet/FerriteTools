using System.Text;
using Ferrite.Content;
using Ferrite.Content.Format;
using Ferrite.Edit;

namespace Ferrite.Cli;

/// <summary>Overlay editing commands: replace a text / audio / texture / raw blob of matching entries and
/// materialize an overlay content folder (hardlinks for untouched files; real files for modified packs/store).</summary>
public static class EditCommands
{
    public const string Help = """
          edit-text <dir> <path> <textfile> --out <overlaydir> [--pack <fpack>] [--index N] [--exact] [--all] [--copy]
          edit-audio <dir> <path> <file.ogg|file.wav> --out <overlaydir> [same options]
          edit-texture <dir> <path> <image.png> --out <overlaydir> [same options] [--uncompressed]
          edit-blob <dir> <path> <blobfile> --out <overlaydir> [same options] [--kind K] [--force]
                                            rebuild the FGTX/FACL/FTXT container of every matching entry from an
                                            ordinary file (text utf-8, ogg vorbis / 16-bit PCM wav, PNG →
                                            compressed with mipmaps like the texture it replaces;
                                            --uncompressed: exact RGBA8) or replace the cooked blob bytes verbatim (--force skips
                                            the container magic check). <path> is a case-insensitive substring of
                                            the entry's source path; use "*" with --index to ignore the path.
                                            Default: exactly one entry must match; --all edits every match.
                                            --out writes an overlay content folder: modified packs/store files are
                                            real files, everything else is hardlinked (same volume required unless
                                            --copy). The source content folder is never modified.
""";

    static (List<string> pos, Dictionary<string, string> opt, HashSet<string> flags) ParseArgs(List<string> args)
    {
        var pos = new List<string>();
        var opt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Count; i++)
        {
            string a = args[i];
            if (a == "--") continue;
            if (a.StartsWith("--"))
            {
                string k = a[2..];
                if (k is "all" or "copy" or "force" or "exact" or "uncompressed") { flags.Add(k); continue; }
                if (i + 1 >= args.Count) throw new ArgumentException($"--{k} needs a value");
                opt[k] = args[++i];
            }
            else pos.Add(a);
        }
        return (pos, opt, flags);
    }

    static CookedKind? ParseKind(string k)
    {
        if (string.IsNullOrEmpty(k)) return null;
        if (Enum.TryParse<CookedKind>(k, true, out var v)) return v;
        throw new ArgumentException($"unknown kind '{k}'");
    }

    static bool PackMatches(string packFilter, ContentPack pack)
    {
        if (string.IsNullOrEmpty(packFilter)) return true;
        string file = Path.GetFileName(pack.Path);
        return file.Equals(packFilter, StringComparison.OrdinalIgnoreCase)
            || Path.GetFileNameWithoutExtension(file).Equals(packFilter, StringComparison.OrdinalIgnoreCase);
    }

    static List<(ContentPack pack, int index, string path)> FindMatches(EditSession session, List<string> pos,
        Dictionary<string, string> opt, HashSet<string> flags, CookedKind? commandKind)
    {
        string path = pos[1];
        bool exact = flags.Contains("exact");
        bool wildcard = path == "*";
        CookedKind? kind = ParseKind(opt.GetValueOrDefault("kind"));
        if (commandKind is { } ck && kind is { } k && k != ck)
            throw new ArgumentException($"this command only edits {ck} entries (got --kind {k})");
        kind = commandKind ?? kind;
        string? packFilter = opt.GetValueOrDefault("pack");
        int? index = opt.TryGetValue("index", out var idxText) ? int.Parse(idxText) : null;
        if (index is < 0) throw new ArgumentException("--index must be >= 0");
        bool needPath = wildcard ? false : exact;
        var hits = new List<(ContentPack, int, string)>();
        foreach (var p in session.Store.Packs)
        {
            if (!PackMatches(packFilter, p)) continue;
            for (int i = 0; i < p.EntryCount; i++)
            {
                var e = p.Entries[i];
                if (e.IsTombstone || e.BlobLength <= 0) continue;
                if (kind is not null && e.Kind != kind) continue;
                if (index is not null && i != index) continue;
                string ep = session.Store.PathOf(p, i) ?? "";
                if (!wildcard)
                {
                    bool hit = needPath ? ep.Equals(path, StringComparison.OrdinalIgnoreCase)
                                        : ep.Contains(path, StringComparison.OrdinalIgnoreCase);
                    if (!hit) continue;
                }
                hits.Add((p, i, ep));
            }
        }
        return hits;
    }

    static int Run(List<string> rest, string command, CookedKind? commandKind)
    {
        var (pos, opt, flags) = ParseArgs(rest);
        if (pos.Count < 3) throw new ArgumentException($"usage: {command} <dir> <path> <file> --out <overlaydir> [--pack <fpack>] [--index N] [--exact] [--all] [--copy]"
            + (command == "edit-blob" ? " [--kind K] [--force]" : ""));
        string dir = pos[0];
        string? outDir = opt.GetValueOrDefault("out");
        if (string.IsNullOrEmpty(outDir)) throw new ArgumentException("missing required option --out <overlaydir>");
        string inputFile = pos[2];
        if (!File.Exists(inputFile)) throw new FileNotFoundException($"input file not found: {inputFile}", inputFile);
        byte[] input = File.ReadAllBytes(inputFile);
        bool all = flags.Contains("all");
        bool copy = flags.Contains("copy");
        bool force = flags.Contains("force");

        using var session = EditSession.Open(dir);
        var hits = FindMatches(session, pos, opt, flags, commandKind);
        if (hits.Count == 0) throw new ArgumentException($"no matching {(commandKind?.ToString() ?? "entry")} for '{pos[1]}'");
        if (hits.Count > 1 && !all)
        {
            var preview = string.Join("\n", hits.Take(10).Select(h => $"  {Path.GetFileName(h.pack.Path)}[{h.index}] {h.path} ({session.GetEntry(h.pack, h.index).Kind})"));
            throw new ArgumentException($"{hits.Count} entries match '{pos[1]}'; pass --pack/--index to select one, or --all to edit all:\n{preview}");
        }

        int edited = 0;
        foreach (var (p, i, path) in hits)
        {
            var before = session.GetEntry(p, i);
            string where = before.IsBucket ? $"bucket {before.Kind}/{before.BlobFile}.fblk" : "blobs";
            try
            {
                switch (command)
                {
                    case "edit-text": session.ReplaceText(p, i, input); break;
                    case "edit-audio": session.ReplaceAudio(p, i, input); break;
                    case "edit-texture": session.ReplaceTexture(p, i, input, flags.Contains("uncompressed")); break;
                    default: session.ReplaceBlob(p, i, input, validateMagic: !force); break;
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"{Path.GetFileName(p.Path)}[{i}] {path} ({before.Kind}): {ex.Message}", ex);
            }
            edited++;
            var after = session.GetEntry(p, i);
            Console.WriteLine($"  edited {Path.GetFileName(p.Path)}[{i}] {path}  {before.Kind}  {before.BlobLength:N0} -> {after.BlobLength:N0} bytes  ({where})");
        }

        var summary = session.Materialize(outDir, allowCopy: copy);
        Console.WriteLine($"edited {edited} entr{(edited == 1 ? "y" : "ies")}");
        Console.WriteLine($"overlay -> {Path.GetFullPath(outDir)}");
        Console.WriteLine($"  real files written: {summary.PacksWritten} pack(s), {summary.StoreFilesWritten} store file(s); untouched: {summary.FilesLinked} hardlink(s), {summary.FilesCopied} copied");
        Console.WriteLine("  the original content folder was not modified; open the overlay folder to load the edited content.");
        return 0;
    }

    public static int EditText(List<string> rest) => Run(rest, "edit-text", CookedKind.Text);
    public static int EditAudio(List<string> rest) => Run(rest, "edit-audio", CookedKind.AudioClip);
    public static int EditTexture(List<string> rest) => Run(rest, "edit-texture", CookedKind.GpuTexture);
    public static int EditBlob(List<string> rest) => Run(rest, "edit-blob", null);
}
