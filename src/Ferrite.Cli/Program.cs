using System.Text;
using Ferrite.Core;

namespace Ferrite.Cli;

/// <summary>
/// ferrite — explorer / extractor / rewriter for Ferrite engine content (Rust "new-engine").
/// Usage: ferrite &lt;command&gt; [args] [options]   (ferrite help for details)
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;   // help / listings use … → ·
        try
        {
            return args.Length == 0 ? Help() : Dispatch(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int Dispatch(string[] args)
    {
        string cmd = args[0].ToLowerInvariant();
        var rest = args.Skip(1).ToList();
        return cmd switch
        {
            "help" or "-h" or "--h" => Help(),
            "info" => Info(rest),
            "list" => List(rest),
            "names" => Names(rest),
            "strings" => Strings(rest),
            "hexdump" or "hex" => HexDump(rest),
            "extract" => Extract(rest),
            "verify" => Verify(rest),
            "fcks" => Fcks(rest),
            "asset" => Asset(rest),
            "docs" => Docs(rest),
            "rewrite" => Rewrite(rest),
            "rehash" => Rehash(rest),
            "patch-index" => PatchIndex(rest),
            "content" => ContentCommands.Content(rest),
            "find" => ContentCommands.Find(rest),
            "export" => ContentCommands.Export(rest),
            "export-gltf" => ContentCommands.ExportGltf(rest),
            "save-script-index" => ContentCommands.SaveScriptIndex(rest),
            "edit-text" => EditCommands.EditText(rest),
            "edit-audio" => EditCommands.EditAudio(rest),
            "edit-texture" => EditCommands.EditTexture(rest),
            "edit-blob" => EditCommands.EditBlob(rest),
            _ => Unknown(cmd),
        };
    }

    // ---------- tiny option parser ----------
    private sealed class Opt
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Flags { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Positional { get; } = [];

        public static Opt Parse(List<string> args)
        {
            var o = new Opt();
            for (int i = 0; i < args.Count; i++)
            {
                string a = args[i];
                if (a.StartsWith("--"))
                {
                    string key = a[2..];
                    if (i + 1 < args.Count && !args[i + 1].StartsWith("--"))
                    {
                        o.Values[key] = args[++i];
                    }
                    else o.Flags.Add(key);
                }
                else o.Positional.Add(a);
            }
            return o;
        }

        public string? this[string key] => Values.TryGetValue(key, out var v) ? v : null;
        public bool Has(string key) => Values.ContainsKey(key) || Flags.Contains(key);
        public string Req(string key) => Values.TryGetValue(key, out var v) ? v : throw new ArgumentException($"missing required option --{key}");
        public int Int(string key, int def) => Values.TryGetValue(key, out var v) ? int.Parse(v) : def;
        public long Long(string key, long def) => Values.TryGetValue(key, out var v) ? long.Parse(v) : def;

        public static AssetType? TypeFilter(Opt o)
        {
            string? t = o["type"];
            if (t is null) return null;
            if (ushort.TryParse(t, out ushort n) && n is > 0 and <= 26) return (AssetType)n;
            if (Enum.TryParse<AssetType>(t, ignoreCase: true, out var et)) return et;
            throw new ArgumentException($"unknown type '{t}' (number 1-26 or enum name)");
        }
    }

    private static int Unknown(string cmd)
    {
        Console.Error.WriteLine($"unknown command '{cmd}'");
        Help();
        return 1;
    }

    private static int Help()
    {
        Console.WriteLine("""
        ferrite — Ferrite engine content explorer (Rust "new-engine" branch)

        usage: ferrite <command> [args] [options]

        commands:
          info <file>                       detect FPAK pack / .fblk container; dump header, sections, blobs
          list <fpack> [options]            list pack contents
              --assets|--files|--strings|--hashes|--sections|--build
              --type <N|name>               filter by asset type (Prefab..LodChain or 1..26)
              --filter <substr>             substring filter on names
              --limit <N>                   max rows (default 50; 0 = all)
              --csv                         CSV output
          names <fpack> [options]           dump asset names (--type/--filter/--limit)
          strings <file> [--min N] [--limit N]
                                            printable ASCII runs
          hexdump <file> [--offset N] [--len N]
          extract <file> <outdir>           fblk: write per-container payloads (audio → .ogg,
                                            text → .json/.txt, typed descriptions in names);
                                            --png: decode FGTX mip0 (BC1/BC4/BC5/RGBA32/RGB24)
                                            to viewable PNG; fpack: write names.txt,
                                            assets.csv, files.csv, buildinfo.txt,
                                            sections/*.bin + FCKS.dec.bin (brotli)
              [--all] (default) | --blob <container N> | --png
          fcks <fpack> [--out file]         decode the FCKS section (Brotli) to a file
          asset <fpack> <index> [--record-len N] [--no-fcks]
                                            dump one asset record + its FCKS cooked-record bytes
          verify <fpack> [storeDir] [--no-hash]
                                            cross-check secE store-file index against files on disk
                                            (storeDir defaults to <fpack dir>/store). Checks size,
                                            FBKT footer hash vs secE, and (default) recomputes
                                            XXH64(footer-excluded) vs secE. --no-hash: size+footer only
          rehash <file> [--out path]        recompute the FBKT footer hash (XXH64 of the file
                                            bytes excluding the 16-byte footer) and patch it
          patch-index <fpack> --type <N|name> --index <fileIndex> [--file <fblk>]
                                            [--hash <hex>] [--size <N>] --out <path>
                                            patch one secE store-file index entry (hash/size) in a
                                            pack copy — use after rewriting a store file
          docs [format|types|magics]        print reverse-engineered format specification
          rewrite <file> --out <path>       rewrite a file (fblk edits are chain-aware and
                                            automatically re-hash the FBKT footer):
              chain files: --container <N> selects the container to edit (others stay
                           byte-identical; container-relative header fields need no fixup)
              fblk FACL:  --audio <file> [--patch-sizes]
              fblk FTXT:  --text <file> [--patch-sizes]
              fblk FCAB:  --bundle-entry <slot> <file>   (same-size only, v1)
              any fblk:   --replace-payload <file> | --splice <offset> <length> <file>
              fpack:      --set-section <TAG> <file>
        """);
        Console.WriteLine("content folder commands (Ferrite.Content reader + Ferrite.Export):");
        Console.WriteLine(ContentCommands.Help);
        Console.WriteLine("content editing commands (Ferrite.Edit → overlay content folder):");
        Console.WriteLine(EditCommands.Help);
        return 0;
    }

    // ---------- info ----------
    private static int Info(List<string> args)
    {
        var o = Opt.Parse(args);
        string path = o.Positional.Count > 0 ? o.Positional[0] : throw new ArgumentException("usage: ferrite info <file>");
        byte[] data = File.ReadAllBytes(path);
        Console.WriteLine($"file: {path}  ({data.Length:N0} bytes)");

        if (data.Length >= 4 && Le.U32(data, 0) == FerriteMagics.FPAK)
        {
            var pack = FerritePack.FromBytes(data);
            var h = pack.Header;
            Console.WriteLine($"""

                FPAK v{h.Version} pack
                  variant(u16@6)      = {h.Variant}
                  field08(u32@8)      = {h.Field08}
                  headerSize          = 0x{h.HeaderSize:X}
                  fileSize            = {h.FileSize:N0}
                  assetTable  (secA)  = off 0x{h.AssetTableOffset:X}  count {h.AssetCount:N0}  (120 B/record)
                  hashIndex   (secB)  = off 0x{h.HashIndexOffset:X}  count {h.HashIndexCount:N0}  (16 B/entry)
                  nameOffsets (secC)  = off 0x{h.NameOffsetsOffset:X}  count {h.NameCount:N0}  (u32)
                  stringBlob  (secD)  = off 0x{h.StringBlobOffset:X}  len {h.StringBlobLength:N0}
                  fileIndex   (secE)  = off 0x{h.FileIndexOffset:X}  count {h.FileIndexCount:N0}  (24 B/entry)
                  specialStrings@0x60 = [{string.Join(", ", h.SpecialStringIndices)}]
                """);
            Console.WriteLine("build info:");
            Console.WriteLine($"  cook: {pack.BuildInfo.CookInfo}");
            Console.WriteLine($"  commit: {pack.BuildInfo.Commit}");
            Console.WriteLine($"  mode: {pack.BuildInfo.Mode}");
            Console.WriteLine("  typeEnum:");
            foreach (var kv in pack.BuildInfo.TypeEnum.Split(',', StringSplitOptions.RemoveEmptyEntries))
                Console.WriteLine($"    {kv}");
            Console.WriteLine("\ndirectory sections:");
            foreach (var s in pack.Sections)
                Console.WriteLine($"  {s.Tag}: off 0x{s.Offset:X} size {s.Size:N0} (0x{s.Size:X})");

            // type histogram of assets
            var hist = new Dictionary<AssetType, long>();
            foreach (var a in pack.Assets())
                hist[a.AssetType] = hist.GetValueOrDefault(a.AssetType) + 1;
            Console.WriteLine($"\nasset type histogram ({pack.AssetCount:N0} assets):");
            foreach (var kv in hist.OrderByDescending(x => x.Value))
                Console.WriteLine($"  {kv.Key,-20} ({(ushort)kv.Key,2}) : {kv.Value:N0}");

            // sample store files
            Console.WriteLine("\nstore file index sample (first 3 per type):");
            var perType = new Dictionary<AssetType, int>();
            foreach (var f in pack.StoreFiles())
            {
                int n = perType.GetValueOrDefault(f.Type);
                if (n < 3)
                    Console.WriteLine($"  {f.Type,-20} idx {f.FileIndex,5}  size {f.FileSize,12:N0}  hash 0x{f.FileHash:X16}  -> {FerritePack.StorePathFor(f)}");
                perType[f.Type] = n + 1;
            }
            return 0;
        }

        if (FerriteContainer.IsContainer(data))
        {
            var fblk = FblkFile.Load(data);
            Console.WriteLine($"\n.fblk file: magic={fblk.FileMagic} containers={fblk.Containers.Count}");
            if (fblk.HasFooter)
            {
                ulong computed = FerriteHash.FileHash(data);
                string mark = computed == fblk.FileHash ? "OK" : "MISMATCH";
                Console.WriteLine($"  FBKT footer: field={fblk.FooterField} hash=0x{fblk.FileHash:X16}");
                Console.WriteLine($"  XXH64(footer-excluded): 0x{computed:X16}  vs footer: {mark}");
            }
            else
                Console.WriteLine("  (no FBKT footer)");
            foreach (var a in fblk.Anomalies)
                Console.WriteLine($"  anomaly: {a}");

            int show = Math.Min(fblk.Containers.Count, 20);
            for (int i = 0; i < show; i++)
            {
                var cont = fblk.Containers[i];
                string pad = cont.Size != (long)cont.LogicalSize ? $" (logical {cont.LogicalSize})" : "";
                Console.WriteLine($"  [{cont.Index,2}] @0x{cont.Offset:X} size={cont.Size,10:N0}{pad} v{cont.Version} type={cont.Type} f08={cont.Field08} hdr=0x{cont.HeaderSize:X}");
            }
            if (fblk.Containers.Count > show)
                Console.WriteLine($"  ... +{fblk.Containers.Count - show} more containers");

            var gtx = fblk.GpuTextures;
            if (gtx.Count > 0)
            {
                Console.WriteLine($"\n  GPU textures ({gtx.Count}):");
                int n = Math.Min(gtx.Count, 12);
                for (int i = 0; i < n; i++)
                {
                    var t = gtx[i];
                    Console.WriteLine($"    [{t.ContainerIndex,2}] {t.Width}x{t.Height} mips={t.MipCount} fmt={t.Format} code=0x{t.FormatCode:X} ({t.Codec}) page={t.PageWidth}x{t.PageHeight} pixel={t.PixelDataSize:N0} meta={t.MetaSize:N0} total=0x{t.TotalSize:X}");
                }
                if (gtx.Count > n) Console.WriteLine($"    ... +{gtx.Count - n} more");
            }
            var meshes = fblk.Meshes;
            if (meshes.Count > 0)
            {
                Console.WriteLine($"\n  Meshes ({meshes.Count}):");
                int n = Math.Min(meshes.Count, 12);
                for (int i = 0; i < n; i++)
                {
                    var m = meshes[i];
                    Console.WriteLine($"    [{m.ContainerIndex,2}] tris={m.TriangleCount:N0} verts(exp)={m.ExpandedVertexCount:N0} f08={m.Field08} elem={m.ElementSize}B field68={m.Field68:N0}");
                }
                if (meshes.Count > n) Console.WriteLine($"    ... +{meshes.Count - n} more");
            }
            var audio = fblk.AudioClips;
            if (audio.Count > 0)
            {
                Console.WriteLine($"\n  Audio clips ({audio.Count}):");
                int n = Math.Min(audio.Count, 12);
                for (int i = 0; i < n; i++)
                {
                    var a = audio[i];
                    Console.WriteLine($"    [{a.ContainerIndex,2}] {a.Channels}ch {a.SampleRate}Hz samples={a.SampleCount:N0} ({a.DurationSeconds:F2}s) vol={a.Volume:F2} ogg@+0x{a.BlobOffset:X} len={a.OggLength:N0} {(a.OggAtBlob ? "OggS-ok" : "NO-OGGS!")}");
                }
                if (audio.Count > n) Console.WriteLine($"    ... +{audio.Count - n} more");
            }
            var texts = fblk.TextEntries;
            if (texts.Count > 0)
            {
                Console.WriteLine($"\n  Text entries ({texts.Count}):");
                int n = Math.Min(texts.Count, 12);
                for (int i = 0; i < n; i++)
                {
                    var t = texts[i];
                    string preview = "";
                    try
                    {
                        preview = System.Text.Encoding.UTF8.GetString(data.AsSpan((int)t.DataStart, (int)Math.Min(t.Length, 60)));
                    }
                    catch { }
                    Console.WriteLine($"    [{t.ContainerIndex,2}] text@[c+0x{t.DataOffset:X}..c+0x{t.DataEnd:X}] len={t.Length:N0}  {Trunc(preview.Replace('\n', ' '), 60)}");
                }
                if (texts.Count > n) Console.WriteLine($"    ... +{texts.Count - n} more");
            }

            // detailed header dump of the first container (clipped to its size)
            var c0 = fblk.Containers[0];
            byte[] clipped = data.AsSpan(0, (int)Math.Min(c0.Size, data.Length)).ToArray();
            var c = FerriteContainer.Load(clipped);
            Console.WriteLine($"\ncontainer[0] details ({c.Magic} version {c.Version}, {c.Type} = {(ushort)c.Type}):");
            Console.WriteLine(c.DumpFields());
            return 0;
        }

        Console.WriteLine("\nunknown format — showing first 256 bytes:");
        Console.WriteLine(Hex.Dump(data.AsSpan(0, Math.Min(256, data.Length))));
        return 0;
    }

    // ---------- list ----------
    private static int List(List<string> args)
    {
        var o = Opt.Parse(args);
        string path = o.Positional.Count > 0 ? o.Positional[0] : throw new ArgumentException("usage: ferrite list <fpack> [options]");
        var pack = FerritePack.Open(path);
        bool csv = o.Flags.Contains("csv");
        int limit = o.Int("limit", 50);
        var typeFilter = Opt.TypeFilter(o);
        string? filter = o["filter"];

        if (o.Flags.Contains("sections") || (!o.Has("assets") && !o.Has("files") && !o.Has("strings") && !o.Has("hashes") && !o.Has("build") && !o.Has("type") && !o.Has("filter")))
        {
            if (csv) Console.WriteLine("tag,offset,size");
            foreach (var s in pack.Sections)
            {
                if (csv) Console.WriteLine($"{s.Tag},{s.Offset},{s.Size}");
                else Console.WriteLine($"{s.Tag,-6} off 0x{s.Offset:X}  size {s.Size:N0}");
            }
            return 0;
        }

        if (o.Flags.Contains("build"))
        {
            Console.WriteLine(pack.BuildInfo.ToString());
            return 0;
        }

        if (o.Flags.Contains("hashes"))
        {
            if (csv) Console.WriteLine("index,hash");
            long n = 0;
            foreach (var h in pack.HashIndex())
            {
                if (limit > 0 && n >= limit) break;
                if (csv) Console.WriteLine($"{n},{h.Hash:X16}");
                else Console.WriteLine($"[{n,6}] 0x{h.Hash:X16}  -> asset {h.Index}");
                n++;
            }
            return 0;
        }

        if (o.Flags.Contains("files"))
        {
            if (csv) Console.WriteLine("type,typeId,fileIndex,fileSize,fileHash,storePath");
            long n = 0;
            foreach (var f in pack.StoreFiles())
            {
                if (typeFilter is not null && f.Type != typeFilter) continue;
                if (limit > 0 && n >= limit) break;
                if (csv) Console.WriteLine($"{f.Type},{(ushort)f.Type},{f.FileIndex},{f.FileSize},{f.FileHash:X16},{FerritePack.StorePathFor(f)}");
                else Console.WriteLine($"{f.Type,-20} idx {f.FileIndex,5}  size {f.FileSize,12:N0}  {FerritePack.StorePathFor(f)}");
                n++;
            }
            return 0;
        }

        if (o.Flags.Contains("strings"))
        {
            // dump the string blob names (secD via secC)
            long n = 0;
            for (long i = 0; i < (long)pack.Header.NameCount; i++)
            {
                string name = pack.GetAssetName(i);
                if (name.Length == 0) continue;
                if (filter is not null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                if (limit > 0 && n >= limit) break;
                Console.WriteLine($"[{i,7}] {name}");
                n++;
            }
            return 0;
        }

        // default / --assets: asset table
        if (csv) Console.WriteLine("index,type,typeId,nameIndex,dataSize,dataOffset,hash16,f00,f08,f10,f70");
        long count = 0;
        foreach (var (idx, a) in pack.Assets().Select((a, i) => (i, a)))
        {
            if (typeFilter is not null && a.AssetType != typeFilter) continue;
            if (limit > 0 && count >= limit) break;
            string name = a.NameIndex < pack.Header.NameCount ? pack.GetAssetName((long)a.NameIndex) : "";
            if (filter is not null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) break;
            if (csv)
                Console.WriteLine($"{idx},{a.AssetType},{a.Type},{a.NameIndex},{a.DataSize},{a.DataOffset},{Hex8LE(a.ContentHash)},{a.F00},{a.F08},{a.F10},{a.F70}");
            else
                Console.WriteLine($"[{idx,7}] {a.AssetType,-20} size {a.DataSize,12:N0}  name[{a.NameIndex}] {Trunc(name, 90)}");
            count++;
        }
        return 0;
    }

    private static string Trunc(string s, int n) => s.Length <= n ? s : s[..n] + "…";

    private static bool IsContainerBytesWebm(byte[] data, FblkContainer c)
        => TextureDecoder.IsFvclWebm(data.AsSpan((int)c.Offset, (int)c.Size), c.HeaderSize);

    private static string Hex8LE(ReadOnlyMemory<byte> hash)
    {
        var arr = hash.Span.Slice(0, Math.Min(8, hash.Length)).ToArray();
        Array.Reverse(arr);
        return Convert.ToHexString(arr);
    }

    // ---------- names ----------
    private static int Names(List<string> args)
    {
        var o = Opt.Parse(args);
        string path = o.Positional.Count > 0 ? o.Positional[0] : throw new ArgumentException("usage: ferrite names <fpack> [options]");
        var pack = FerritePack.Open(path);
        var typeFilter = Opt.TypeFilter(o);
        string? filter = o["filter"];
        int limit = o.Int("limit", 0);
        long n = 0;
        foreach (var (idx, a) in pack.Assets().Select((a, i) => (i, a)))
        {
            if (typeFilter is not null && a.AssetType != typeFilter) continue;
            string name = a.NameIndex < pack.Header.NameCount ? pack.GetAssetName((long)a.NameIndex) : "";
            if (filter is not null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            if (limit > 0 && n >= limit) break;
            Console.WriteLine($"[{idx,7}] {name}");
            n++;
        }
        Console.Error.WriteLine($"({n:N0} shown)");
        return 0;
    }

    // ---------- strings ----------
    private static int Strings(List<string> args)
    {
        var o = Opt.Parse(args);
        string path = o.Positional.Count > 0 ? o.Positional[0] : throw new ArgumentException("usage: ferrite strings <file> [--min N] [--limit N]");
        byte[] data = File.ReadAllBytes(path);
        int min = o.Int("min", 6);
        int limit = o.Int("limit", 200);
        long n = 0;
        foreach (var (off, s) in StringScanner.Scan(data, min))
        {
            if (limit > 0 && n >= limit) { Console.Error.WriteLine($"... (limit {limit}; use --limit 0 for all)"); break; }
            Console.WriteLine($"0x{off:X8}: {s}");
            n++;
        }
        return 0;
    }

    // ---------- hexdump ----------
    private static int HexDump(List<string> args)
    {
        var o = Opt.Parse(args);
        string path = o.Positional.Count > 0 ? o.Positional[0] : throw new ArgumentException("usage: ferrite hexdump <file> [--offset N] [--len N]");
        byte[] data = File.ReadAllBytes(path);
        long off = o.Long("offset", 0);
        int len = o.Int("len", 512);
        if (off < 0 || off >= data.Length) throw new ArgumentException("offset out of range");
        int actual = (int)Math.Min(len, data.Length - off);
        Console.WriteLine(Hex.Dump(data.AsSpan((int)off, actual), off));
        return 0;
    }

    // ---------- extract ----------
    private static int Extract(List<string> args)
    {
        var o = Opt.Parse(args);
        if (o.Positional.Count < 2) throw new ArgumentException("usage: ferrite extract <file> <outdir> [--all|--blob N]");
        string path = o.Positional[0];
        string outDir = o.Positional[1];
        Directory.CreateDirectory(outDir);
        byte[] data = File.ReadAllBytes(path);
        string baseName = Path.GetFileNameWithoutExtension(path);

        if (data.Length >= 4 && Le.U32(data, 0) == FerriteMagics.FPAK)
        {
            var pack = FerritePack.FromBytes(data);

            // buildinfo
            File.WriteAllText(Path.Combine(outDir, "buildinfo.txt"),
                $"cook: {pack.BuildInfo.CookInfo}\ncommit: {pack.BuildInfo.Commit}\nmode: {pack.BuildInfo.Mode}\n\ntype enum:\n{pack.BuildInfo.TypeEnum}\n");

            // names
            using (var w = new StreamWriter(Path.Combine(outDir, "names.txt")))
            {
                for (long i = 0; i < (long)pack.Header.NameCount; i++)
                {
                    string name = pack.GetAssetName(i);
                    if (name.Length > 0) w.WriteLine($"[{i}] {name}");
                }
            }

            // assets.csv
            using (var w = new StreamWriter(Path.Combine(outDir, "assets.csv")))
            {
                w.WriteLine("index,type,typeId,nameIndex,dataSize,dataOffset,hash16hex,f00,f08,f10,f70");
                foreach (var (idx, a) in pack.Assets().Select((a, i) => (i, a)))
                {
                    string name = a.NameIndex < pack.Header.NameCount ? pack.GetAssetName((long)a.NameIndex) : "";
                    string hash = Hex8LE(a.ContentHash);
                    w.WriteLine($"{idx},{a.AssetType},{a.Type},{a.NameIndex},{a.DataSize},{a.DataOffset},{hash},{a.F00},{a.F08},{a.F10},{a.F70} #{name.Replace(",", ";")}");
                }
            }

            // files.csv
            using (var w = new StreamWriter(Path.Combine(outDir, "files.csv")))
            {
                w.WriteLine("type,typeId,fileIndex,fileSize,fileHashHex,storePath");
                foreach (var f in pack.StoreFiles())
                    w.WriteLine($"{f.Type},{(ushort)f.Type},{f.FileIndex},{f.FileSize},{f.FileHash:X16},{FerritePack.StorePathFor(f).Replace(",", ";")}");
            }

            // sections
            string secDir = Path.Combine(outDir, "sections");
            Directory.CreateDirectory(secDir);
            foreach (var s in pack.Sections)
            {
                File.WriteAllBytes(Path.Combine(secDir, $"{s.Tag}.bin"), pack.GetSectionData(s.Tag).ToArray());
                Console.WriteLine($"section {s.Tag}: {s.Size:N0} bytes -> sections/{s.Tag}.bin");
            }
            if (pack.HasSection("FCKS"))
            {
                try
                {
                    var fcks = pack.DecodeFcks();
                    File.WriteAllBytes(Path.Combine(secDir, "FCKS.dec.bin"), fcks.Data);
                    Console.WriteLine($"section FCKS decoded (brotli v{fcks.Version}): {fcks.Data.Length:N0} bytes -> sections/FCKS.dec.bin");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"FCKS decode failed: {ex.Message}");
                }
            }

            Console.WriteLine($"extracted pack index to {outDir} (names.txt, assets.csv, files.csv, buildinfo.txt, sections/)");
            return 0;
        }

        if (FerriteContainer.IsContainer(data))
        {
            var fblk = FblkFile.Load(data);
            int? onlyBlob = o.Has("blob") ? int.Parse(o.Req("blob")) : null;

            if (fblk.Containers.Count > 1)
            {
                // chained file: extract each container (typed regions for audio/text)
                bool png = o.Flags.Contains("png");
                int written = 0;
                foreach (var cnt in fblk.Containers)
                {
                    if (onlyBlob is not null && cnt.Index != onlyBlob) continue;

                    // FGTX + --png: decode mip0 to a viewable PNG when the codec is supported
                    if (png && cnt.Magic == "FGTX" &&
                        fblk.GpuTextures.FirstOrDefault(t => t.ContainerIndex == cnt.Index) is { } gtxv &&
                        TextureDecoder.CanDecode(gtxv.Codec) &&
                        TextureDecoder.DecodeMip0(fblk, gtxv) is { } mipRgba)
                    {
                        string pngFile = Path.Combine(outDir, $"{baseName}_c{cnt.Index:00}_{gtxv.Width}x{gtxv.Height}_m{gtxv.MipCount}_{gtxv.Codec.Replace('/', '-')}.png");
                        File.WriteAllBytes(pngFile, PngWriter.Encode((int)gtxv.Width, (int)gtxv.Height, mipRgba));
                        Console.WriteLine($"container [{cnt.Index,2}] FGTX v{cnt.Version} {gtxv.Width}x{gtxv.Height} {gtxv.Codec} mip0 -> {Path.GetFileName(pngFile)}");
                        written++;
                        continue;
                    }

                    // FTEX + --png: inflate the zlib source RGBA32 payload to PNG
                    if (png && cnt.Magic == "FTEX" &&
                        TextureDecoder.InflateFtex(fblk, cnt, out uint fw, out uint fh) is { } ftexRgba)
                    {
                        string pngFile = Path.Combine(outDir, $"{baseName}_c{cnt.Index:00}_{fw}x{fh}_source.png");
                        File.WriteAllBytes(pngFile, PngWriter.Encode((int)fw, (int)fh, ftexRgba));
                        Console.WriteLine($"container [{cnt.Index,2}] FTEX v{cnt.Version} {fw}x{fh} zlib RGBA32 source -> {Path.GetFileName(pngFile)}");
                        written++;
                        continue;
                    }

                    // FVCL: EBML/WebM stream at payload+8 -> write .webm
                    if (cnt.Magic == "FVCL" && IsContainerBytesWebm(data, cnt))
                    {
                        long wOff = cnt.Offset + cnt.HeaderSize + 8;
                        string webmFile = Path.Combine(outDir, $"{baseName}_c{cnt.Index:00}.webm");
                        File.WriteAllBytes(webmFile, data.AsSpan((int)wOff, (int)(cnt.Offset + cnt.Size - wOff)).ToArray());
                        Console.WriteLine($"container [{cnt.Index,2}] FVCL v{cnt.Version} EBML/WebM -> {Path.GetFileName(webmFile)}");
                        written++;
                        continue;
                    }

                    string desc = cnt.Magic switch
                    {
                        "FGTX" => fblk.GpuTextures.FirstOrDefault(t => t.ContainerIndex == cnt.Index) is { } t
                            ? $"{t.Width}x{t.Height}_m{t.MipCount}_f{t.Format}" : "fgtx",
                        "FMSH" => fblk.Meshes.FirstOrDefault(m => m.ContainerIndex == cnt.Index) is { } m
                            ? $"tri{m.TriangleCount}" : "fmsh",
                        "FACL" => fblk.AudioClips.FirstOrDefault(a => a.ContainerIndex == cnt.Index) is { } a
                            ? $"{a.Channels}ch_{a.SampleRate}Hz" : "facl",
                        "FTXT" => fblk.TextEntries.FirstOrDefault(t => t.ContainerIndex == cnt.Index) is { } t
                            ? $"{t.Length}B" : "ftxt",
                        _ => $"v{cnt.Version}",
                    };

                    // region selection: typed payload regions for FACL (ogg) and FTXT (text),
                    // raw payload after the header otherwise
                    long rStart = cnt.Offset + cnt.HeaderSize;
                    long rEnd = cnt.Offset + cnt.Size;
                    string ext = ".bin";
                    if (cnt.Magic == "FACL" &&
                        fblk.AudioClips.FirstOrDefault(a => a.ContainerIndex == cnt.Index) is { OggAtBlob: true } av)
                    {
                        rStart = av.OggStart; rEnd = av.OggEnd; ext = ".ogg";
                    }
                    else if (cnt.Magic == "FTXT" &&
                        fblk.TextEntries.FirstOrDefault(t => t.ContainerIndex == cnt.Index) is { } tv &&
                        tv.Length > 0 && tv.DataStart >= 0 && tv.DataStart + tv.Length <= data.Length)
                    {
                        rStart = tv.DataStart; rEnd = tv.DataStart + tv.Length;
                        ext = data[rStart] is (byte)'{' or (byte)'[' ? ".json" : ".txt";
                    }
                    if (rStart < 0 || rEnd > data.Length || rStart >= rEnd)
                    {
                        rStart = cnt.Offset + cnt.HeaderSize; rEnd = cnt.Offset + cnt.Size; ext = ".bin";
                    }

                    string outFile = Path.Combine(outDir, $"{baseName}_c{cnt.Index:00}_{desc}{ext}");
                    File.WriteAllBytes(outFile, data.AsSpan((int)rStart, (int)(rEnd - rStart)).ToArray());
                    Console.WriteLine($"container [{cnt.Index,2}] {cnt.Magic} v{cnt.Version} @0x{cnt.Offset:X} size={cnt.Size:N0} region=0x{rStart:X}+{rEnd - rStart:N0} -> {Path.GetFileName(outFile)}");
                    written++;
                }
                Console.WriteLine($"extracted {written} container payload(s) to {outDir}");
                if (fblk.HasFooter)
                    Console.WriteLine($"FBKT footer: field={fblk.FooterField} hash=0x{fblk.FileHash:X16}  XXH64(footer-excluded)=0x{FerriteHash.FileHash(data):X16} {(FerriteHash.FileHash(data) == fblk.FileHash ? "OK" : "MISMATCH")}");
                return 0;
            }

            // single-container file: existing blob extraction, clipped to the container (excludes FBKT footer)
            var c0s = fblk.Containers[0];
            if (o.Flags.Contains("png") && fblk.FileMagic == "FTEX" &&
                TextureDecoder.InflateFtex(fblk, c0s, out uint sw, out uint sh) is { } sRgba)
            {
                string pngFile = Path.Combine(outDir, $"{baseName}_c00_{sw}x{sh}_source.png");
                File.WriteAllBytes(pngFile, PngWriter.Encode((int)sw, (int)sh, sRgba));
                Console.WriteLine($"FTEX {sw}x{sh} zlib RGBA32 source -> {Path.GetFileName(pngFile)}");
                if (fblk.HasFooter)
                    Console.WriteLine($"FBKT footer: field={fblk.FooterField} hash=0x{fblk.FileHash:X16}");
                return 0;
            }
            if (fblk.FileMagic == "FVCL" && IsContainerBytesWebm(data, c0s))
            {
                long wOff = c0s.Offset + c0s.HeaderSize + 8;
                string webmFile = Path.Combine(outDir, $"{baseName}_c00.webm");
                File.WriteAllBytes(webmFile, data.AsSpan((int)wOff, (int)(c0s.Offset + c0s.Size - wOff)).ToArray());
                Console.WriteLine($"FVCL EBML/WebM -> {Path.GetFileName(webmFile)}");
                if (fblk.HasFooter)
                    Console.WriteLine($"FBKT footer: field={fblk.FooterField} hash=0x{fblk.FileHash:X16}");
                return 0;
            }
            if (o.Flags.Contains("png") && fblk.FileMagic == "FGTX" &&
                fblk.GpuTextures.FirstOrDefault() is { } g1 && TextureDecoder.CanDecode(g1.Codec) &&
                TextureDecoder.DecodeMip0(fblk, g1) is { } mip1)
            {
                string pngFile = Path.Combine(outDir, $"{baseName}_c00_{g1.Width}x{g1.Height}_m{g1.MipCount}_{g1.Codec.Replace('/', '-')}.png");
                File.WriteAllBytes(pngFile, PngWriter.Encode((int)g1.Width, (int)g1.Height, mip1));
                Console.WriteLine($"FGTX {g1.Width}x{g1.Height} {g1.Codec} mip0 -> {Path.GetFileName(pngFile)}");
                if (fblk.HasFooter)
                    Console.WriteLine($"FBKT footer: field={fblk.FooterField} hash=0x{fblk.FileHash:X16}");
                return 0;
            }

            var c0 = fblk.Containers[0];
            int clipLen = (int)Math.Min(c0.Size, data.Length);
            var c = FerriteContainer.Load(data.AsSpan(0, clipLen).ToArray());
            foreach (var b in c.Blobs)
            {
                if (onlyBlob is not null && b.Index != onlyBlob) continue;
                string ext = b.Label switch
                {
                    "ogg-audio" => ".ogg",
                    "text" => ".txt",
                    _ => ".bin",
                };
                // JSON text → .json
                if (b.Label == "text")
                {
                    ReadOnlySpan<byte> slice = data.AsSpan((int)b.Offset, (int)b.Length);
                    if (slice.Length > 0 && (slice[0] == (byte)'{' || slice[0] == (byte)'[')) ext = ".json";
                }
                string outFile = Path.Combine(outDir, $"{baseName}_blob{b.Index}{ext}");
                File.WriteAllBytes(outFile, data.AsSpan((int)b.Offset, (int)b.Length).ToArray());
                Console.WriteLine($"blob [{b.Index}] {b.Label}: 0x{b.Offset:X} +{b.Length:N0} -> {Path.GetFileName(outFile)}");
            }
            Console.WriteLine($"extracted {c.Blobs.Count} blob(s) to {outDir}");
            if (fblk.HasFooter)
                Console.WriteLine($"FBKT footer: field={fblk.FooterField} hash=0x{fblk.FileHash:X16}");
            return 0;
        }

        // unknown: dump raw
        string raw = Path.Combine(outDir, $"{baseName}.raw");
        File.WriteAllBytes(raw, data);
        Console.WriteLine($"unrecognized format; wrote raw copy -> {raw}");
        return 0;
    }

    // ---------- fcks ----------
    private static int Fcks(List<string> args)
    {
        var o = Opt.Parse(args);
        string path = o.Positional.Count > 0 ? o.Positional[0] : throw new ArgumentException("usage: ferrite fcks <fpack> [--out file]");
        var pack = FerritePack.Open(path);
        if (!pack.HasSection("FCKS")) throw new InvalidOperationException("pack has no FCKS section");
        var fcks = pack.DecodeFcks();
        string outPath = o["out"] ?? Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".",
            Path.GetFileNameWithoutExtension(path) + ".fcks.dec.bin");
        File.WriteAllBytes(outPath, fcks.Data);
        Console.WriteLine($"FCKS v{fcks.Version}: compressed {pack.GetSectionData("FCKS").Length:N0} -> decoded {fcks.Data.Length:N0} bytes (declared {fcks.DeclaredSize:N0})");
        Console.WriteLine($"wrote -> {outPath}");
        return 0;
    }

    // ---------- asset ----------
    private static int Asset(List<string> args)
    {
        var o = Opt.Parse(args);
        if (o.Positional.Count < 2) throw new ArgumentException("usage: ferrite asset <fpack> <index> [--record-len N] [--no-fcks]");
        var pack = FerritePack.Open(o.Positional[0]);
        long idx = long.Parse(o.Positional[1]);
        var a = pack.GetAsset(idx);
        string name = a.NameIndex < pack.Header.NameCount ? pack.GetAssetName((long)a.NameIndex) : "";
        Console.WriteLine($"asset [{idx}]");
        Console.WriteLine($"  type:       {a.AssetType} ({a.Type}) flags=0x{a.TypeFlags:X4}");
        Console.WriteLine($"  name:       [{a.NameIndex}] {(name.Length > 0 ? name : "(empty)")}");
        Console.WriteLine($"  dataSize Y: {a.DataSize:N0}");
        Console.WriteLine($"  dataOff X:  {a.DataOffset}  (FCKS cooked-record offset; 0 = meta/no record)");
        Console.WriteLine($"  ref V:      {(a.F70 == 0xFFFFFFFF ? "none (0xFFFFFFFF)" : a.F70.ToString())}");
        Console.WriteLine($"  f0/f8/f10:  {a.F00} / {a.F08} / {a.F10}");
        Console.WriteLine($"  hash:       {Convert.ToHexString(a.ContentHash.ToArray())}");
        if (!o.Flags.Contains("no-fcks") && a.DataOffset > 0 && pack.HasSection("FCKS"))
        {
            var fcks = pack.Fcks ?? throw new InvalidOperationException("FCKS decode failed");
            long x = (long)a.DataOffset;
            int recLen = o.Int("record-len", 128);
            if (fcks.ContainsOffset(x))
            {
                int nn = (int)Math.Min(recLen, fcks.Data.Length - x);
                Console.WriteLine($"  FCKS record @0x{x:X} (first {nn} bytes):");
                Console.WriteLine(Hex.Dump(fcks.Slice(x, nn), x));
            }
            else
            {
                Console.WriteLine($"  (X=0x{x:X} outside decoded FCKS stream — unexpected)");
            }
        }
        return 0;
    }

    // ---------- verify ----------
    private static int Verify(List<string> args)
    {
        var o = Opt.Parse(args);
        string path = o.Positional.Count > 0 ? o.Positional[0] : throw new ArgumentException("usage: ferrite verify <fpack> [storeDir] [--no-hash]");
        var pack = FerritePack.Open(path);
        string storeDir = o.Positional.Count > 1
            ? o.Positional[1]
            : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".", "store");
        bool computeHash = !o.Flags.Contains("no-hash");

        if (!Directory.Exists(storeDir))
        {
            Console.WriteLine($"store dir not found: {storeDir}");
            return 1;
        }

        long ok = 0, missing = 0, sizeMismatch = 0, hashOk = 0, hashBad = 0, noFooter = 0, xxOk = 0, xxBad = 0;
        var perType = new System.Collections.Concurrent.ConcurrentDictionary<AssetType, (long total, long ok)>();
        var badFiles = new System.Collections.Concurrent.ConcurrentBag<string>();
        var files = pack.StoreFiles().ToList();
        int workers = Math.Min(Environment.ProcessorCount, 8);
        Console.WriteLine($"verifying {files.Count:N0} store files against {storeDir} ({workers} workers, XXH64 {(computeHash ? "on" : "off")})...");

        System.Threading.Tasks.Parallel.ForEach(files, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = workers }, f =>
        {
            string rel = FerritePack.StorePathFor(f);
            string p = Path.Combine(storeDir, rel);
            perType.AddOrUpdate(f.Type, (1L, 0L), (_, v) => (v.total + 1, v.ok));
            if (!File.Exists(p))
            {
                missing++;
                badFiles.Add($"MISSING  {rel}");
                return;
            }

            long len = new FileInfo(p).Length;
            bool sizeOk = len == (long)f.FileSize;
            if (!sizeOk)
            {
                sizeMismatch++;
                badFiles.Add($"SIZE     {rel}: disk {len:N0} != index {f.FileSize:N0}");
            }
            else
            {
                Interlocked.Increment(ref ok);
                perType.AddOrUpdate(f.Type, (0L, 1L), (_, v) => (v.total, v.ok + 1));
            }

            byte[] bytes = File.ReadAllBytes(p);
            if (bytes.Length >= 16 && Le.Magic4(bytes, bytes.Length - 16) == "FBKT")
            {
                ulong h = Le.U64(bytes, bytes.Length - 8);
                if (h == f.FileHash) Interlocked.Increment(ref hashOk);
                else
                {
                    Interlocked.Increment(ref hashBad);
                    badFiles.Add($"HASH     {rel}: footer 0x{h:X16} != secE 0x{f.FileHash:X16}");
                }
                if (computeHash)
                {
                    ulong computed = FerriteHash.FileHash(bytes);
                    if (computed == f.FileHash) Interlocked.Increment(ref xxOk);
                    else
                    {
                        Interlocked.Increment(ref xxBad);
                        badFiles.Add($"XXH64    {rel}: computed 0x{computed:X16} != secE 0x{f.FileHash:X16}");
                    }
                }
            }
            else Interlocked.Increment(ref noFooter);
        });

        foreach (var b in badFiles.Take(20)) Console.WriteLine(b);
        if (badFiles.Count > 20) Console.WriteLine($"... +{badFiles.Count - 20} more problems");

        Console.WriteLine($"\nverified {files.Count:N0} store-file entries against {storeDir}");
        Console.WriteLine($"  size: ok {ok:N0}   missing {missing:N0}   sizeMismatch {sizeMismatch:N0}");
        Console.WriteLine($"  FBKT hash (vs secE): ok {hashOk:N0}   bad {hashBad:N0}   noFooter {noFooter:N0}");
        if (computeHash)
            Console.WriteLine($"  XXH64(footer-excluded) vs secE: ok {xxOk:N0}   bad {xxBad:N0}");
        else
            Console.WriteLine($"  XXH64(footer-excluded) vs secE: skipped (--no-hash)");
        foreach (var kv in perType.OrderBy(x => (ushort)x.Key))
            Console.WriteLine($"  {kv.Key,-20} {kv.Value.ok,6}/{kv.Value.total,-6} ok");
        return missing + sizeMismatch + hashBad + xxBad == 0 ? 0 : 2;
    }

    // ---------- rehash ----------
    private static int Rehash(List<string> args)
    {
        var o = Opt.Parse(args);
        string path = o.Positional.Count > 0 ? o.Positional[0] : throw new ArgumentException("usage: ferrite rehash <file> [--out path]");
        byte[] data = File.ReadAllBytes(path);
        if (data.Length < 16 || Le.Magic4(data, data.Length - 16) != "FBKT")
            throw new ArgumentException("file does not end with an FBKT footer — nothing to rehash");

        ulong oldHash = FerriteHash.FooterHash(data);
        ulong computed = FerriteHash.FileHash(data);
        FerriteHash.PatchFooterHash(data);
        string outPath = o["out"] ?? path;
        File.WriteAllBytes(outPath, data);
        Console.WriteLine($"XXH64(footer-excluded) = 0x{computed:X16}");
        Console.WriteLine($"footer hash: 0x{oldHash:X16} -> 0x{FerriteHash.FooterHash(data):X16}   (was {(computed == oldHash ? "correct" : "STALE — patched")})");
        Console.WriteLine($"wrote -> {outPath}");
        return 0;
    }

    // ---------- patch-index ----------
    private static int PatchIndex(List<string> args)
    {
        var o = Opt.Parse(args);
        if (o.Positional.Count < 1) throw new ArgumentException("usage: ferrite patch-index <fpack> --type <N|name> --index <fileIndex> [--file <fblk>] [--hash <hex>] [--size <N>] --out <path>");
        string path = o.Positional[0];
        string outPath = o.Req("out");
        var type = Opt.TypeFilter(o) ?? throw new ArgumentException("--type is required (number 1-26 or enum name)");
        int fileIndex = o.Int("index", -1);
        if (fileIndex < 0) throw new ArgumentException("--index <perTypeFileIndex> is required");

        var pack = FerritePack.Open(path);
        long entryIdx = -1, i = 0;
        foreach (var f in pack.StoreFiles())
        {
            if (f.Type == type && f.FileIndex == (uint)fileIndex) { entryIdx = i; break; }
            i++;
        }
        if (entryIdx < 0) throw new ArgumentException($"no secE entry for type {type} fileIndex {fileIndex}");

        ulong? newHash = null;
        long? newSize = null;
        if (o["file"] is { } fp)
        {
            byte[] fb = File.ReadAllBytes(fp);
            newHash = FerriteHash.FileHash(fb);
            newSize = fb.Length;
            Console.WriteLine($"--file {fp}: XXH64(footer-excluded)=0x{newHash:X16} size={newSize:N0}");
        }
        if (o["hash"] is { } hs) newHash = ParseHex64(hs);
        if (o["size"] is { } sz) newSize = long.Parse(sz);
        if (newHash is null && newSize is null)
            throw new ArgumentException("nothing to patch: provide --file <fblk> and/or --hash <hex> and/or --size <N>");

        byte[] data = File.ReadAllBytes(path);
        long abs = (long)pack.Header.FileIndexOffset + entryIdx * 24;
        var entry = pack.GetStoreFile(entryIdx);
        Console.WriteLine($"secE entry [{entryIdx}] {entry.Type}/{entry.FileIndex}: size {entry.FileSize:N0} hash 0x{entry.FileHash:X16}");
        if (newSize is not null)
        {
            Le.P64(data, (int)(abs + 8), (ulong)newSize.Value);
            Console.WriteLine($"  size: {entry.FileSize:N0} -> {newSize:N0}");
        }
        if (newHash is not null)
        {
            Le.P64(data, (int)(abs + 16), newHash.Value);
            Console.WriteLine($"  hash: 0x{entry.FileHash:X16} -> 0x{newHash:X16}");
        }
        File.WriteAllBytes(outPath, data);
        Console.WriteLine($"wrote -> {outPath}");
        Console.WriteLine("remember: the store file's own FBKT footer must match too — run `ferrite rehash <file>` after editing it.");
        return 0;
    }

    private static ulong ParseHex64(string s)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return s.Length <= 16 ? Convert.ToUInt64(s, 16) : throw new ArgumentException($"'{s}' is not a 64-bit hex value");
    }

    // ---------- docs ----------
    private static int Docs(List<string> args)
    {
        var o = Opt.Parse(args);
        string what = o.Positional.Count > 0 ? o.Positional[0].ToLowerInvariant() : "format";
        switch (what)
        {
            case "types":
                Console.WriteLine("AssetType enum (ferrite-cook; found embedded in client.fpack special strings):");
                foreach (var v in Enum.GetValues<AssetType>())
                    Console.WriteLine($"  {(ushort)v,3}  {v,-20} folder: {v.FolderName() ?? "-",-24} container: {v.ContainerMagic()}");
                return 0;
            case "magics":
                Console.WriteLine("""
                    FourCC magics (reverse-engineered from RustClient.exe + data):
                      FPAK  pack archive (client.fpack / server.fpack); footer ends with FPXT
                      FPXT  pack footer terminator (last 4 bytes)
                      FBKT  .fblk file footer (16 B: magic + u32(0) + u64 XXH64 file hash)
                      FCKS  pack section: cooked/key store (Brotli; u32 version=9 @0x4, u64 uncompressed size @0x8)
                      FGL2  pack section: game library (one big FCAB v1 bundle)
                      FMS1  pack section: material/shader records (FMSM entries: GUID + floats)
                    Container magics (.fblk), each with u16@4 = version, u16@6 = AssetType:
                      FACL AudioClip   FCAB bundle    FGTX GpuTexture  FMSH Mesh
                      FTEX Texture      FTXT Text      FCLP Clip        FRMS RenderMesh
                      FMTL RenderMaterial  FCOL ConvexMesh/Bvh33/Bvh34  FVCL VideoClip
                    """);
                return 0;
            default:
                Console.WriteLine("""
                    Ferrite (Rust "new-engine") content format — reverse-engineered specification (v1, partial)
                    =====================================================================================
                    Sources: RustClient.exe (NativeAOT; validators @ 0x2E52751 FPAK, 0x2E5D670 FACL),
                    data/content/client.fpack + server.fpack, data/content/store/**.fblk, bin/ferrite-depot.json.
                    Full validator-level pseudo-C lifts (FGTX/FTEX/FMSM/FCOL/FRMS/FMTL/FCLP + FGTX
                    serializer) and the magic->function cross-reference: client_decomp/loader_semantics.md.

                    FPAK v6 pack archive (0x90-byte header):
                      +0x00 "FPAK" | +0x04 u16 version=6 | +0x06 u16 build variant
                      (client=2, server=1) | +0x08 u32 SECTION BITFIELD (bit2=FCKS,
                      bit3=FGL2, bit4=FMS1 — client=28 (0b11100, all three),
                      server=4 (0b100, FCKS only))
                      +0x0C u32 headerSize=0x90 | +0x10 u64 fileSize
                      +0x20 u64 assetTableOff | +0x28 u64 assetCount        (secA: 120 B/record)
                      +0x30 u64 hashIndexOff | +0x38 u64 hashCount          (secB: 16 B/entry)
                      +0x40 u64 nameOffsetsOff | +0x48 u64 nameCount        (secC: u32 per name)
                      +0x50 u64 stringBlobOff | +0x58 u64 stringBlobLen     (secD: concatenated strings)
                      +0x60 u32[4] special string indices (cook info, commit, mode, type enum)
                      +0x70/0x78 u64 reserved (0)
                      +0x80 u64 fileIndexOff | +0x88 u64 fileCount          (secE: 24 B/entry + 8 B trailer)
                      then: [secA][secB][secE+trailer][secC][secD][FCKS][FGL2][FMS1][directory][FPXT]

                    secA asset record (120 B):
                      +0x00..0x17 u64×3 (f0/f8/f10 — zero or small enum/counter-like for
                            some types in early records, high-entropy hashes for
                            mesh/render-mesh/lod-chain types; NOT dedup keys: assets with
                            identical content hashes can differ in these fields)
                      +0x18 64 B content hash (stable across client/server packs for same content;
                            350,158 distinct over 350,476 records — heavy dedup)
                      +0x58 u64 dataOffset X — 16-ALIGNED offset into the DECODED FCKS stream (brotli):
                            a dense ~16B-entry table region spanning 80..~3.8MB. Entries repeat a unit
                            [f32≈19.609][zeros][u32 30][16B entropy] (u32 30 near X in 91% of records).
                            X=0 for meta types (StringPool/ScriptIndex/AssetIndex/LodMeshes/
                            PrefabAttributes/TerrainData) and some others (many AudioClips).
                            Assets with identical content hash share X and V (dedup 245/245 groups).
                            Y is the logical size, NOT a length at X (ranges mostly overlap).
                      +0x60 u64 dataSize Y — logical asset size (per-type averages realistic)
                      +0x68 u32 type (low 16 = AssetType; high bits = flags, observed 0x2/0x4)
                      +0x6C u32 nameIndex W (into secC; equals record index in observed builds)
                      +0x70 u64 V — shared-content ref id (0xFFFFFFFF = none; max observed 8191; TBD)

                    secB hash index (16 B): (u64 hash, u64 index-in-asset-range) — STRUCTURE CRACKED:
                      a hash-SORTED 1:1 lookup table (67,886 entries, every index distinct, 67,882
                      distinct hashes) covering EXACTLY all assets of the source-content types:
                      Data 21,826 + Prefab 17,588 + Model 15,404 + AudioClip 11,390 + Texture 1,005
                      + Scene 353 + Text 162 + VideoClip 136 + TerrainData 17 + StringPool 1.
                      Derived types (Mesh/GpuTexture/RenderMesh/RenderMaterial/Bvh/Clip/Lod*) are
                      NOT indexed. The u64 hash is a genuine 64-bit content hash (1 collision only)
                      but is NOT xxh64/xxh3/xxh128(lo/hi) of name, content64, X/Y, or FCKS-record
                      bytes, nor murmur3/blake3-8/sha-md5-prefix/fnv1a64 of the name (0 hits over
                      ~3,000 entries × 25 candidates) — likely a hash of the fully-cooked content
                      (ferrite-cook internal) or a keyed variant. Algorithm remains open.
                    secC name offsets: u32 per name; 0 = empty; strings are NOT null-terminated —
                      length = nextOffset - offset (secC is monotonic after the first non-zero).
                    secD string blob: asset paths ("Assets/...") + 4 special build strings.
                    secE store file index (24 B): (u32 type, u32 perTypeFileIndex, u64 fileSize, u64 fileHash)
                      — verified 1:1 against data/content/store/**.fblk (19,447 entries).
                      Hash CRACKED: fileHash = XXH64 (default seed 0) over the store file's bytes
                      EXCLUDING the trailing 16-byte FBKT footer — verified for all 19,447 files
                      (0 mismatches; the FBKT footer stores the same value). RustClient.exe only
                      COMPARES footers against secE (validator @ 0x2E4F41F); the algorithm lives in
                      ferrite-cook. secB hashes are full 64-bit (not truncated to 48).

                    Footer directory: count × 24 B entries (tag[4] pad[4] offset u64 size u64),
                      then u64 directoryOffset, u32 count, "FPXT" as the final 4 bytes.
                    Sections observed: FCKS — BROTLI-compressed cooked-record store (CRACKED):
                      +0x04 u32 version=9, +0x08 u64 exact uncompressed size, +0x10 brotli stream.
                      Decoded stream = compact per-asset cooked records (referenced by secA X):
                      small refs, 16-byte entropy chunks (hashes?), LOD float params, embedded
                      names ("dismount (1)", "collisionrot2", ...). Heavy payloads live in store
                      .fblk files. (The client statically links Brotli — confirmed via API strings.)
                      FGL2 (client only; starts with an FCAB v1 whose u64@0x10 = whole section size),
                      FMS1 (client only; FMSM material records: repeated 16-byte GUIDs with
                      u64 headers and f32 parameter blocks between them; GUIDs recur across
                      records = material references; record lengths vary).
                      Section tags are OPAQUE to the engine (no magic comparisons in code — the
                      directory validator only checks offset/size bounds).

                    .fblk containers: magic + u16 version + u16 AssetType + u32 field08 + u32 headerSize@0xC
                      (FCLP: headerSize at u32@8). Per-type headers partially decoded:
                      FACL: +0x10 payloadSize (== container size — the chain stride), +0x18 sampleCount,
                            +0x20 channels, +0x24 sampleRate, +0x28 flags, +0x2C f32 volume,
                            +0x38 blob0Offset (OggS audio stream start — CONTAINER-RELATIVE, verified),
                            validator: [0x10]-[0x40] >= [0x38], [0x10]-[0x50] >= [0x48], offsets 8-aligned.
                      FTXT: +0x18 dataOffset, +0x20 dataEnd — both CONTAINER-RELATIVE (verified on
                            multi-container chains: c1 @0x220E0 has data [64, 505)); payloads are UTF-8
                            (JSON localization documents).
                      FCAB v1: u64@0x10 = payload/section size; payload follows header.
                      FCAB v3: table of (u64 id, u64 offset) pairs from 0x20 (id semantics TBD;
                            offsets valid; sizes derivable from sorted offsets — best effort).

                    .fblk FILE STRUCTURE (CRACKED — universal across all 19 store types):
                      [container 0][container 1]...[container N-1][FBKT footer 16B]
                      FBKT footer: "FBKT" + u32 (always 0 observed) + u64 fileHash =
                      XXH64(seed 0) over the file bytes EXCLUDING the footer (verified 19,447/19,447
                      against secE). EVERY type is a chain of containers tiling the file exactly to
                      the footer (universal walk verified on 38 files across all 19 types):
                      stride = u64@+0x10 (logical size); when that does not land on the next
                      container magic, align16(stride) is used instead (padded records — observed
                      for lod-chain: logical 419 → physical 432). Container counts per file:
                      script-index/prefab-attributes 1, video-clip 1-4, text 2-5, texture 4-6,
                      audio-clip 7-8, clip 7-9, scene 3, gpu-texture 1-11, render-mesh 15-18,
                      mesh 24-30, data 34-35, model 28-34, bvh33/34 31-40, render-material 67-71,
                      FCAB v3 bundles 1-63, convex-mesh up to 206, lod-chain up to 1,304.
                      ONE CONTAINER = ONE secA ASSET: model tiles exactly (15,404 containers =
                      15,404 secA Model assets); audio-clip ~7/file × 2,040 files ≈ 11,390 AudioClip
                      assets; mesh/prefab/data ≈ 0.97-0.99 ratios explained by content-hash dedup
                      (318 duplicate 64-B hashes among 350,476 secA records).
                      Container header offset fields are CONTAINER-RELATIVE — chains are
                      self-contained, so rewriting one container never touches the others.

                    FGTX container fields (verified 3858/3858 + 11,557-container format census):
                      w/h u32@0x30/0x34, mips u32@0x38 (== u64@0x68), format code u32@0x3C,
                      field08 u32@8 (flags/quality enum), 16B hash @0x18, const 2,800,000 @0x28,
                      page dims u32@0x54/0x58, header2 u64@0x60=0x90, meta u64@0x70,
                      pixel-chain u64@0x78, total u64@0x80 (==meta+pixel).
                      FORMAT CODE (u32@0x3C; low byte = codec class — VERIFIED by decoding
                      real mip0 data to PNG with `extract --png`):
                        1 → BC1/DXT1 4bpp RGB (n=2,531)
                        4 → BC4 4bpp single channel (n≈2,629; f08=384 → RGB24 24bpp exception)
                        5 → BC5 8bpp two channel (n=1,188)
                        7 → BC7 8bpp RGBA (n=4,582 — most common; raw-only in the C# decoder)
                        8 → RGBA32 uncompressed 32bpp, RGBA byte order (n=527)
                      PIXEL REGION IS END-ANCHORED: pixelStart = containerEnd − PixelDataSize
                      (the u64@0x70 meta field OVER-reports stored meta; stored meta =
                      stride − 0x90 − PixelDataSize). Verified: clean PNG decodes for all
                      five codecs at the end-anchored offset.
                      `extract --png` decodes mip0 to PNG for BC1/BC4/BC5/RGBA32/RGB24
                      (standard DXT1/4/5 palettes; the python texture2ddecoder reference is
                      non-conformant — BGRA order, thirds palette — and was used only to
                      IDENTIFY the codecs, not as byte ground truth).
                      Modifier bytes b1..b3 = quality triplet: for codec class 4 (BC4)
                      b1=b2=b3=q with q ∈ {1,2,3} (quality/precision level); all other
                      codecs carry (0,0,0). field08 + format code JOINTLY determine the
                      codec: field08 alone is ambiguous (mixed classes under f08 ∈
                      {0,1,4,16,17,33,45,49}); f08 ≥ 128 ↔ codec class 4. The client binary
                      embeds the codec name tables (Unity-style TextureFormat list
                      @0x813C200; DXT/BC/PVRTC/ETC/ASTC "_SRGB/_UNorm" list @0x84DEDEF).
                      META region (after the 0x90 header): 24-byte groups per mip:
                        [(w,h) packed u64][metaSize + Σ later-mip sizes u64][mip chain size u64]
                      — mip chain sizes match exact BC block math (pad16 per level): e.g.
                      256x256 m9 BC7 = 65536+16384+4096+1024+256+64+16+16+16 = 87,408.

                    Other container payload magics (verified by sweep):
                      FTEX (texture/): SOURCE-QUALITY textures — header 0x58 with packed
                        (w,h) u32 pair @0x18, u32@0x20 == 4 (bytes per pixel), u8@0x2A
                        compression flag (0 = raw, 1 = zlib), u64@0x30 == w*h*4, zlib offset
                        (container-relative, 0x60) @0x38, compressed size @0x40, and an
                        embedded ASCII texture NAME at u64@0x48/u64@0x50 (the asset's leaf
                        name, e.g. "SplatTexture1" — usable for asset→container mapping);
                        8 zero bytes after the header, then the stream. Inflated = h rows ×
                        (w*4 RGBX pixel bytes + 1 trailing byte). The trailing byte is 0 for
                        ~97.5% of rows; rare non-zero values (1/2/254/255) are UNEXPLAINED —
                        they are NOT row filters (values 3/4 are near-absent; applying
                        PNG-style unfilter for 1..4 introduced banding artifacts). Rows are
                        taken raw; the trailing byte is skipped. Verified: coherent dithered
                        textures decode at the client parser's row stride (w*4+1) @0x2E5FB00.
                      FVCL (video-clip): EBML/WebM stream at payload+8 (`extract` writes
                        .webm); same 8-zero-byte prefix pattern as FTEX.
                      FCOL (convex-mesh/bvh): header 0x70; u16@0x18 shape class (1 = convex →
                        type 7; 2 = BVH → type 21/22 by u16@0x1C == 2); u64@0x10 size; payload
                        region u64@0x60/0x68. Payload begins with ASCII-looking groups
                        ("NXS\x01", "CVXM", "ICE\x01", "CLHL") + u32 counts + f32 data — but
                        those tags appear in NO shipped binary (RustClient.exe, ferrite_physx.dll,
                        RustNative.dll, Rust.exe all searched): the hull payload is parsed by
                        code outside this installation (or the groups are coincidental data);
                        structure open.
                      FCAB v3/v2 bundle containers (validator @0x2E5CD5F): v3 header 0xD8
                        (requires u32@8 == 0), v2 header 0xB8; types {1,2,3,5}; u64@0x10 =
                        size; region chain of (u64 off @X, u64 cnt @X+8) pairs with fixed
                        entry sizes: 0x18 → 64B records, 0x28 → 4B, 0x38 → 12B, 0x48 → …
                        (64B records, NOT 16B (id,offset) pairs — an earlier reading of the
                        table as pairs was a framing artifact: the values previously taken as
                        "ids" were region counts/offsets, so the earlier "id = secA V field"
                        correlation is RETRACTED as a small-integer coincidence).
                      FCAB v1 subtype 24 (GeneratedLods, validator @0x2E6213F): header 0x28;
                        region 0x18/0x20 with 160B entries; u32@entry+0x28 ∈ [1,14] =
                        per-entry sub-count.
                      FCAB v1 subtype 10 (AssetIndex, validator @0x2E4A53F): header 0x58;
                        regions 0x18 → 48B, 0x28 → 4B, 0x38 → 4B, 0x48 → bytes; u64@0x40 > 0.
                      lod-chain (FCAB subtype 26) records: 24-byte hash prefix, then u32/u64
                        fields (a 65536 constant, stride-like values, a 2,100,000 budget
                        constant in some records), then parameter/float blocks; some records
                        repeat their hash pair (self-reference). Internals partially open.

                    PER-FORMAT HEADER MAPS (disassembly-verified against RustClient.exe
                    validators @0x2E5D7xx-0x2E6D5xx, cross-checked on real store data):
                      FRMS (0x108 hdr): vertex element size 2/4 by field08 bit0 (0→f16);
                        field08 bit1 invalid; bit3 requires regions @0x80/@0xE0 empty;
                        u64@0xD0 must be 0; u32@0x38 == u64@0xA0; regions (off,cnt):
                        0x78→48B, 0x88→56B, 0x98→64B, 0xB8→bytes, 0xD8→bytes, 0xE8→bytes,
                        0xF8→64B.
                      FCOL (0x70 hdr): u16@0x18 shape class (1=convex→type 7; 2=BVH→type
                        21/22 by u16@0x1C==2?); u64@0x10 size; payload region u64@0x60/0x68;
                        hull payload chunk-tags (NXS/CVXM/ICE/CLHL) are NOT referenced by the
                        client — parsed by the Rust native physics side (opaque here).
                      FMTL (0x120 hdr): regions 0xB0→72B, 0xC0→24B, 0xD0→4B, 0xE0→4B,
                        0xF0→… (off,cnt pairs).
                      FCLP (hdr = u32@8, observed 0x88): regions 0x30→20B, 0x40→4B,
                        0x50→32B, 0x60→bytes; scalars u32@0x20, u64@0x68, u32@0x70, u32@0x74.
                      FMSM (0x28 hdr, section container): region 0x18/0x20 with 64B records
                        ([u64][u64][GUID 16B][f32 params…]); FMS1 size−off == cnt*64 exactly.
                      FVCL (hdr 0x48): three (off,size) region pairs @0x18/0x28/0x38; region 0
                        offset 80 = hdr+8 = the EBML/WebM stream.

                    Entry-level observations (real data): FRMS 64B entries hold vector-like
                      f32 groups (translation/direction + identity-like rows); FMTL 72B entries
                      = [u32 type][u64×6][f32][f32][u64] (type 5 observed, f32 pair = 1.0,1.0);
                      FMSM 64B records repeat GUIDs across records (material references).
                      secB hash: retested with corrected candidates (blake3/sha/md5 8-byte
                      prefixes LE+BE, xxh128 BE splits, xxh3_64 of content, name+content
                      combos, seeded variants, leaf names) — still no match; the algorithm is
                      keyed/seeded or cooker-internal. Client composition: RustClient.exe =
                      NativeAOT C# (all container validators); Rust.exe = 4 MB launcher (no
                      format code); bin/win-x64 ships ferrite_physx/audio/ogg/gpu/video/crash/
                      fsr + RustNative + RakNet + SDL3 + steam_api64 + sqlite3 + SkiaSharp —
                      none reference the FCOL hull tags.
                      FRMS/FMTL/FCLP payloads: partially dumped (FRMS: counts @+0x10/+0x18
                        then f32/f16 vertex-like data; FMTL: sparse u32/f32 records; FCLP:
                        u32 curve headers) — serialization TBD.
                      FTEX pixel format: OPEN — zlib + row structure decoded (above), but the
                      pixel layout is not plain row-major RGBA: tried row-padding strip,
                      Morton de-swizzle (2/4/8), block transpose (2/4/8), BC7 at 1x/2x dims,
                      per-channel isolation — all yield a coherent silhouette filled with
                      high-frequency speckle (mask+noise asset or unknown pixel packing).
                    FMSH container fields (verified 2048/2048): tris = u32@0x1C/3 (u32@0x1C ==
                      u64@0x60, always %3==0 → expanded verts = 3×tris), field08 ∈ {4,6},
                      element size 2(f16)/4(f32) by field08 bit0 (client validator cmove),
                      bounds-like 6×f32 @0x20, u32@0x18 ≤ expanded (best guess: unique verts),
                      u64@0x68 ≈ 2-3× expanded (TBD).

                    Build metadata (special strings): "ferrite-cook/3 cooked-format/1 mesh-format/1
                    collision-format/1", git commit, mode ("data-only"), and the AssetType enum string.
                    """);
                return 0;
        }
    }

    // ---------- rewrite ----------
    private static int Rewrite(List<string> args)
    {
        var o = Opt.Parse(args);
        if (o.Positional.Count < 1) throw new ArgumentException("usage: ferrite rewrite <file> --out <path> [operation]");
        string path = o.Positional[0];
        string outPath = o.Req("out");
        byte[] data = File.ReadAllBytes(path);

        if (data.Length >= 4 && Le.U32(data, 0) == FerriteMagics.FPAK)
        {
            if (!o.Has("set-section")) throw new ArgumentException("fpack rewrite: use --set-section <TAG> <file>");
            string tag = o.Req("set-section").ToUpperInvariant();
            string src = o.Positional.Count > 1 ? o.Positional[1] : throw new ArgumentException("--set-section needs a data file");
            var pack = FerritePack.Open(path);
            var writer = new FerritePackWriter(pack);
            writer.ReplaceSection(tag, File.ReadAllBytes(src));
            writer.Write(outPath);
            Console.WriteLine($"wrote {outPath} (section {tag} replaced from {src})");
            return 0;
        }

        if (!FerriteContainer.IsContainer(data))
            throw new ArgumentException("unsupported file for rewrite (need FPAK or known .fblk container)");

        var fblk = FblkFile.Load(data);
        int? containerIdx = o.Has("container") ? int.Parse(o.Req("container")) : null;
        if (fblk.Containers.Count > 1 && containerIdx is null)
            throw new ArgumentException(
                $"file is a chain of {fblk.Containers.Count} containers — pass --container <N> to rewrite one container " +
                "(other containers stay byte-identical; the FBKT footer hash is re-patched automatically)");
        if (containerIdx is < 0 or >= int.MaxValue) throw new ArgumentException("--container <N> out of range");
        var sel = containerIdx is null ? fblk.Containers[0] : fblk.Containers[containerIdx.Value];
        if (containerIdx is not null && (uint)containerIdx.Value >= (uint)fblk.Containers.Count)
            throw new ArgumentException($"--container {containerIdx} not in chain (file has {fblk.Containers.Count} containers)");

        // operate on the selected container's own bytes (footer excluded)
        byte[] containerBytes = data.AsSpan((int)sel.Offset, (int)sel.Size).ToArray();
        var c = FerriteContainer.Load(containerBytes);
        byte[] resultContainer;

        if (o.Has("audio"))
        {
            if (c is not AudioClipContainer ac) throw new ArgumentException("--audio requires an FACL audio container");
            resultContainer = ContainerWriter.ReplaceAudioPayload(ac, File.ReadAllBytes(o.Req("audio")), o.Flags.Contains("patch-sizes"));
        }
        else if (o.Has("text"))
        {
            if (c is not TextContainer tc) throw new ArgumentException("--text requires an FTXT text container");
            resultContainer = ContainerWriter.ReplaceTextPayload(tc, File.ReadAllBytes(o.Req("text")), o.Flags.Contains("patch-sizes"));
        }
        else if (o.Has("bundle-entry"))
        {
            if (c is not BundleContainer bc) throw new ArgumentException("--bundle-entry requires an FCAB v3 container");
            int slot = int.Parse(o.Req("bundle-entry"));
            resultContainer = ContainerWriter.ReplaceBundleEntry(bc, slot, File.ReadAllBytes(o.Positional.Count > 1 ? o.Positional[1] : throw new ArgumentException("needs a data file")));
        }
        else if (o.Has("replace-payload"))
        {
            string src = o.Positional.Count > 1 ? o.Positional[1] : throw new ArgumentException("--replace-payload needs a data file");
            int hs = (int)Math.Min(c.HeaderSize, containerBytes.Length);
            resultContainer = ContainerWriter.ReplaceRegion(containerBytes, hs, containerBytes.Length - hs, File.ReadAllBytes(src));
        }
        else if (o.Has("splice"))
        {
            // raw file-absolute splice (size changes may break chain alignment — prefer container ops)
            long off = o.Long("offset", o.Long("splice-offset", -1));
            long length = o.Long("length", o.Long("splice-length", -1));
            if (off < 0 || length < 0)
                throw new ArgumentException("--splice requires --offset <N> --length <N>");
            string src = o.Positional.Count > 1 ? o.Positional[1] : throw new ArgumentException("--splice needs a data file");
            byte[] spliced = ContainerWriter.ReplaceRegion(data, off, length, File.ReadAllBytes(src));
            bool patched = FerriteHash.PatchFooterHash(spliced);
            File.WriteAllBytes(outPath, spliced);
            Console.WriteLine($"wrote {outPath} ({spliced.Length:N0} bytes; original {data.Length:N0}; footer hash {(patched ? "re-patched" : "not present")}");
            return 0;
        }
        else
        {
            throw new ArgumentException("rewrite operation required: --audio | --text | --bundle-entry | --splice | --replace-payload | --set-section");
        }

        // splice the (possibly resized) container back into the chain; re-patches u64@0x10 + FBKT footer hash
        byte[] result = FblkWriter.ReplaceContainer(data, sel.Index, resultContainer);
        File.WriteAllBytes(outPath, result);
        Console.WriteLine($"container [{sel.Index}] @0x{sel.Offset:X} size {sel.Size:N0} -> {resultContainer.Length:N0}");
        Console.WriteLine($"wrote {outPath} ({result.Length:N0} bytes; original {data.Length:N0}; FBKT footer hash re-patched: 0x{FerriteHash.FooterHash(result):X16})");
        Console.WriteLine("note: the pack's secE index (size+hash) still references the old file — use `ferrite patch-index` to update it.");
        return 0;
    }
}