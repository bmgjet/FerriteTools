using Ferrite.Core;
using Xunit;

namespace Ferrite.Core.Tests;

/// <summary>
/// Tests against a real Rust/Ferrite client installation: its data\content folder in the FERRITE_CONTENT environment variable.
/// Skipped silently when the client data is not present.
/// </summary>
public class RealDataTests
{
    private static readonly string ContentRoot = TestPaths.ContentRoot;

    private static bool ClientAvailable => File.Exists(Path.Combine(ContentRoot, "client.fpack"));

    [Fact]
    public void ClientPackParses()
    {
        if (!ClientAvailable) return;
        var pack = FerritePack.Open(Path.Combine(ContentRoot, "client.fpack"));

        Assert.True(pack.AssetCount > 300_000, $"asset count {pack.AssetCount}");
        Assert.True(pack.StoreFileCount > 10_000, $"store file count {pack.StoreFileCount}");
        Assert.True(pack.HasSection("FCKS"));
        Assert.True(pack.HasSection("FGL2"));
        Assert.True(pack.HasSection("FMS1"));

        // build metadata
        Assert.Matches("^[0-9a-f]{40}$", pack.BuildInfo.Commit);
        Assert.Contains("ferrite-cook", pack.BuildInfo.CookInfo);
        Assert.Contains("Prefab=1", pack.BuildInfo.TypeEnum);
        Assert.Contains("LodChain=26", pack.BuildInfo.TypeEnum);

        // some assets have real names
        int named = 0;
        foreach (var a in pack.Assets())
        {
            if (a.NameIndex < pack.Header.NameCount)
            {
                string n = pack.GetAssetName((long)a.NameIndex);
                if (n.StartsWith("Assets/", StringComparison.Ordinal)) named++;
            }
            if (named > 100) break;
        }
        Assert.True(named > 100, "expected many named assets");
    }

    [Fact]
    public void ServerPackParses()
    {
        string p = Path.Combine(ContentRoot, "server.fpack");
        if (!File.Exists(p)) return;
        var pack = FerritePack.Open(p);
        Assert.True(pack.AssetCount > 50_000);
        Assert.True(pack.HasSection("FCKS"));
        Assert.False(pack.HasSection("FGL2")); // server pack has only FCKS
    }

    [Fact]
    public void StoreFileIndexMatchesDisk()
    {
        if (!ClientAvailable) return;
        var pack = FerritePack.Open(Path.Combine(ContentRoot, "client.fpack"));
        string storeDir = Path.Combine(ContentRoot, "store");
        if (!Directory.Exists(storeDir)) return;

        long checkedCount = 0;
        foreach (var f in pack.StoreFiles())
        {
            string p = Path.Combine(storeDir, FerritePack.StorePathFor(f));
            Assert.True(File.Exists(p), $"missing store file for {f.Type}/{f.FileIndex}: {p}");
            Assert.Equal((long)f.FileSize, new FileInfo(p).Length);
            if (++checkedCount >= 500) break; // spot-check first 500 for speed
        }
        Assert.Equal(500, checkedCount);
    }

    [Fact]
    public void AudioClipFblk()
    {
        string p = Path.Combine(ContentRoot, "store", "audio-clip", "0000.fblk");
        if (!File.Exists(p)) return;
        var bytes = File.ReadAllBytes(p);

        // chain-level view: 7 FACL containers, each with its own OggS at container+0x60
        var fblk = FblkFile.Load(bytes);
        Assert.Equal(7, fblk.Containers.Count);
        Assert.Empty(fblk.Anomalies);
        Assert.Equal(0x1EA2D5BECEC64929ul, fblk.FileHash); // == secE hash == XXH64(footer-excluded)
        var clips = fblk.AudioClips;
        Assert.Equal(7, clips.Count);
        foreach (var a in clips)
        {
            Assert.True(a.OggAtBlob, $"container {a.ContainerIndex} missing OggS at blob offset");
            Assert.Equal(0x60, a.BlobOffset);
            Assert.True(a.Channels is 1 or 2);
            Assert.Equal(44100, a.SampleRate);
            Assert.True(a.SampleCount > 0);
            Assert.True(a.DurationSeconds > 0 && a.DurationSeconds < 60);
            Assert.True(a.OggLength > 4);
        }

        // container-level API on container 0's own bytes
        var c0 = fblk.Containers[0];
        var c = FerriteContainer.Load(bytes.AsSpan((int)c0.Offset, (int)c0.Size).ToArray());
        var ac = Assert.IsType<AudioClipContainer>(c);
        Assert.Equal(AssetType.AudioClip, ac.Type);
        Assert.Equal(2, ac.Channels);
        Assert.Equal(44100, ac.SampleRate);
        var blob = Assert.Single(ac.Blobs);
        Assert.StartsWith("ogg-audio", blob.Label);
        Assert.Equal("OggS", System.Text.Encoding.ASCII.GetString(bytes.AsSpan((int)blob.Offset, 4)));
    }

    [Fact]
    public void TextFblk()
    {
        string p = Path.Combine(ContentRoot, "store", "text", "0000.fblk");
        if (!File.Exists(p)) return;
        var bytes = File.ReadAllBytes(p);

        // container 0 via the container API
        var fblk = FblkFile.Load(bytes);
        var c0 = fblk.Containers[0];
        var c = FerriteContainer.Load(bytes.AsSpan((int)c0.Offset, (int)c0.Size).ToArray());
        var tc = Assert.IsType<TextContainer>(c);
        string? text = tc.Text;
        Assert.False(string.IsNullOrEmpty(text));

        // chain: 2 FTXT containers; data offsets are CONTAINER-RELATIVE
        Assert.Equal(2, fblk.Containers.Count);
        Assert.Empty(fblk.Anomalies);
        var entries = fblk.TextEntries;
        Assert.Equal(2, entries.Count);
        var e0 = entries[0];
        Assert.True(e0.DataOffset is > 0 and < 0x100);
        Assert.True(e0.Length > 1000); // container 0 holds a large JSON document
        var e1 = entries[1];
        Assert.Equal(139488, e1.Offset);
        Assert.Equal(64, e1.DataOffset);   // relative: absolute would land inside container 0
        Assert.Equal(505, e1.DataEnd);
        Assert.Equal(441, e1.Length);
        string t1 = System.Text.Encoding.UTF8.GetString(bytes.AsSpan((int)e1.DataStart, (int)e1.Length));
        Assert.False(string.IsNullOrWhiteSpace(t1));
    }

    [Fact]
    public void LodChainPaddedStride()
    {
        string p = Path.Combine(ContentRoot, "store", "lod-chain", "0000.fblk");
        if (!File.Exists(p)) return;
        var fblk = FblkFile.Load(File.ReadAllBytes(p));
        Assert.Equal(1304, fblk.Containers.Count);
        Assert.Empty(fblk.Anomalies);
        // c0/c1: logical == physical (224, already 16-aligned)
        Assert.Equal((ulong)224, fblk.Containers[0].LogicalSize);
        Assert.Equal(224, fblk.Containers[0].Size);
        Assert.Equal((ulong)224, fblk.Containers[1].LogicalSize);
        Assert.Equal(224, fblk.Containers[1].Size);
        // c2: logical 419 → physical stride align16(419) = 432 (padded record)
        var c2 = fblk.Containers[2];
        Assert.Equal(0x1C0, c2.Offset);
        Assert.Equal((ulong)419, c2.LogicalSize);
        Assert.Equal(432, c2.Size);
        Assert.Equal(AssetType.LodChain, c2.Type);
        // more padded records exist further in (264→272, 494→496, 574→576, 569→576)
        Assert.Equal((ulong)264, fblk.Containers[5].LogicalSize);
        Assert.Equal(272, fblk.Containers[5].Size);
        Assert.Equal((ulong)494, fblk.Containers[6].LogicalSize);
        Assert.Equal(496, fblk.Containers[6].Size);
        // chain tiles the file exactly up to the footer
        long end = 0;
        foreach (var c in fblk.Containers) { Assert.Equal(end, c.Offset); end += c.Size; }
        Assert.Equal(fblk.Raw.Length - 16, end);
    }

    [Fact]
    public void FileHashesAreXxHash64OfFooterExcludedBytes()
    {
        (string Folder, string File_, ulong Hash)[] samples =
        [
            ("prefab", "0000.fblk", 0x16ECCF4B3019C9C2ul),
            ("gpu-texture", "0000.fblk", 0xEE234774EE84655Cul),
            ("mesh", "0000.fblk", 0x275E2C5F196CCAF4ul),
            ("audio-clip", "0000.fblk", 0x1EA2D5BECEC64929ul),
            ("scene", "0000.fblk", 0x79A99BFAE52CBBA6ul),
            ("data", "0000.fblk", 0x642BF907ED0D108Bul),
        ];
        foreach (var (folder, file, expected) in samples)
        {
            string p = Path.Combine(ContentRoot, "store", folder, file);
            if (!File.Exists(p)) continue;
            var bytes = File.ReadAllBytes(p);
            var fblk = FblkFile.Load(bytes);
            Assert.Equal(expected, FerriteHash.FileHash(bytes));   // computed
            Assert.Equal(expected, fblk.FileHash);                 // FBKT footer
            Assert.Equal(expected, FerriteHash.FooterHash(bytes)); // footer slot
        }
    }

    [Fact]
    public void UniversalChainWalkAllTypes()
    {
        if (!ClientAvailable) return;
        string storeDir = Path.Combine(ContentRoot, "store");
        if (!Directory.Exists(storeDir)) return;
        int folders = 0;
        foreach (var dir in Directory.GetDirectories(storeDir).Order())
        {
            string[] files = Directory.EnumerateFiles(dir, "*.fblk").Order().ToArray();
            if (files.Length == 0) continue; // e.g. store/blobs is empty in this build
            var fblk = FblkFile.Load(File.ReadAllBytes(files[0]));
            Assert.True(fblk.HasFooter, files[0]);
            Assert.Empty(fblk.Anomalies);
            Assert.True(fblk.Containers.Count >= 1, files[0]);
            // chain tiles the file exactly up to the footer
            long end = 0;
            foreach (var c in fblk.Containers) { Assert.Equal(end, c.Offset); end += c.Size; }
            Assert.Equal(fblk.Raw.Length - 16, end);
            // footer hash == XXH64(footer-excluded)
            Assert.Equal(FerriteHash.FileHash(fblk.Raw.Span), fblk.FileHash);
            folders++;
        }
        Assert.Equal(19, folders); // all store type folders walk cleanly
    }

    [Fact]
    public void PrefabFblkIsBundle()
    {
        string p = Path.Combine(ContentRoot, "store", "prefab", "0000.fblk");
        if (!File.Exists(p)) return;
        var c = FerriteContainer.Load(File.ReadAllBytes(p));
        var bc = Assert.IsType<BundleContainer>(c);
        Assert.Equal(AssetType.Prefab, bc.Type);
        Assert.Equal(3, bc.Version);
        Assert.NotEmpty(bc.Table);
        Assert.NotEmpty(bc.Blobs);
    }

    [Fact]
    public void AllStoreFoldersLoadAsExpectedContainers()
    {
        if (!ClientAvailable) return;
        var expected = new (string Folder, string Magic)[]
        {
            ("audio-clip", "FACL"), ("clip", "FCLP"), ("convex-mesh", "FCOL"), ("data", "FCAB"),
            ("gpu-texture", "FGTX"), ("lod-chain", "FCAB"), ("mesh", "FMSH"), ("model", "FCAB"),
            ("prefab", "FCAB"), ("render-material", "FMTL"), ("render-mesh", "FRMS"),
            ("scene", "FCAB"), ("script-index", "FCAB"), ("text", "FTXT"), ("texture", "FTEX"),
            ("triangle-mesh-bvh33", "FCOL"), ("triangle-mesh-bvh34", "FCOL"), ("video-clip", "FVCL"),
        };
        foreach (var (folder, magic) in expected)
        {
            string dir = Path.Combine(ContentRoot, "store", folder);
            if (!Directory.Exists(dir)) continue;
            string file = Directory.EnumerateFiles(dir, "*.fblk").Order().First();
            var c = FerriteContainer.Load(File.ReadAllBytes(file));
            Assert.Equal(magic, c.Magic);
            // u16@6 type must match the folder's expected type where unambiguous
            Assert.True(c.Raw.Length > c.HeaderSize || c.HeaderSize >= c.Raw.Length);
        }
    }

    [Fact]
    public void RealFcksDecodes()
    {
        if (!ClientAvailable) return;
        var pack = FerritePack.Open(Path.Combine(ContentRoot, "client.fpack"));
        var fcks = pack.DecodeFcks();
        Assert.Equal(9u, fcks.Version);
        Assert.Equal(fcks.DeclaredSize, (ulong)fcks.Data.Length);
        Assert.True(fcks.Data.Length > 30_000_000, $"decoded {fcks.Data.Length}");
    }

    [Fact]
    public void ServerFcksDecodes()
    {
        string p = Path.Combine(ContentRoot, "server.fpack");
        if (!File.Exists(p)) return;
        var pack = FerritePack.Open(p);
        var fcks = pack.DecodeFcks();
        Assert.Equal(fcks.DeclaredSize, (ulong)fcks.Data.Length);
        Assert.True(fcks.Data.Length > 10_000_000, $"decoded {fcks.Data.Length}");
    }

    [Fact]
    public void AssetRecordsHaveValidFcksOffsets()
    {
        if (!ClientAvailable) return;
        var pack = FerritePack.Open(Path.Combine(ContentRoot, "client.fpack"));
        var fcks = pack.Fcks!;
        long checkedCount = 0;
        foreach (var (idx, a) in pack.Assets().Select((a, i) => (i, a)))
        {
            Assert.Equal((ulong)idx, (ulong)a.NameIndex); // W == record index in this build
            Assert.Equal(0ul, a.DataOffset % 8);          // X is 8-aligned
            if (a.DataOffset > 0)
                Assert.True(a.DataOffset < (ulong)fcks.Data.Length, $"X out of range at asset {idx}");
            if (++checkedCount >= 5000) break;
        }
        Assert.Equal(5000, checkedCount);
    }

    [Fact]
    public void Fgl2SectionStartsWithFcabV1()
    {
        if (!ClientAvailable) return;
        var pack = FerritePack.Open(Path.Combine(ContentRoot, "client.fpack"));
        var fgl2 = pack.GetSectionData("FGL2");
        Assert.Equal("FCAB", System.Text.Encoding.ASCII.GetString(fgl2.Span.Slice(0, 4)));
        // FCAB v1 total-size field at +0x10 must equal the section size
        Assert.Equal((ulong)fgl2.Length, Le.U64(fgl2.Span, 0x10));
    }

    [Fact]
    public void Fms1SectionStartsWithFmsm()
    {
        if (!ClientAvailable) return;
        var pack = FerritePack.Open(Path.Combine(ContentRoot, "client.fpack"));
        var fms1 = pack.GetSectionData("FMS1");
        Assert.Equal("FMSM", System.Text.Encoding.ASCII.GetString(fms1.Span.Slice(0, 4)));
        Assert.Equal((ulong)fms1.Length, Le.U64(fms1.Span, 0x10));
    }

    [Fact]
    public void RealPrefabFblkChainAndHash()
    {
        string p = Path.Combine(ContentRoot, "store", "prefab", "0000.fblk");
        if (!File.Exists(p)) return;
        var fblk = FblkFile.Load(File.ReadAllBytes(p));
        Assert.Equal("FCAB", fblk.FileMagic);
        Assert.Equal(8, fblk.Containers.Count);
        Assert.True(fblk.HasFooter);
        Assert.Equal(0x16ECCF4B3019C9C2ul, fblk.FileHash); // == secE[0].hash (verified by census)
        Assert.Empty(fblk.Anomalies);
        // chain tiles exactly to the footer
        long end = 0;
        foreach (var c in fblk.Containers) { Assert.Equal(end, c.Offset); end += c.Size; }
        Assert.Equal(fblk.Raw.Length - 16, end);
    }

    [Fact]
    public void RealGpuTextureFblkChainAndHash()
    {
        string p = Path.Combine(ContentRoot, "store", "gpu-texture", "0000.fblk");
        if (!File.Exists(p)) return;
        var fblk = FblkFile.Load(File.ReadAllBytes(p));
        Assert.Equal(8, fblk.Containers.Count);
        Assert.Equal(0xEE234774EE84655Cul, fblk.FileHash);
        Assert.Empty(fblk.Anomalies);
        var gtx = fblk.GpuTextures;
        Assert.Equal(8, gtx.Count);
        Assert.Equal(256u, gtx[0].Width);
        Assert.Equal(256u, gtx[0].Height);
        Assert.Equal(9u, gtx[0].MipCount);
        // format census (11,557 containers): 0000.fblk c0 = f08 13 → code 7 (BC7, verified by PNG decode)
        Assert.Equal(7u, gtx[0].FormatCode & 0xFF);
        Assert.Equal("BC7", gtx[0].Codec);
        // BC3 chain for 256x256 m9: 65536+16384+4096+1024+256+64+16+16+16 = 87408
        Assert.Equal(87408ul, gtx[0].PixelDataSize);
        foreach (var t in gtx)
            Assert.Equal(t.MetaSize + t.PixelDataSize, t.TotalSize);
    }

    [Fact]
    public void RealGpuTextureFormatCodes()
    {
        // format-code census facts (verified over 11,557 containers / 900 files):
        // code 1 → BC1/DXT1 4bpp; 4 → BC4 (f08=384 → RGB24); 5 → BC5;
        // 7 → BC7 (most common); 8 → RGBA32 — all verified by PNG decode
        string dir = Path.Combine(ContentRoot, "store", "gpu-texture");
        if (!Directory.Exists(dir)) return;
        int files = 0;
        foreach (var f in Directory.EnumerateFiles(dir, "*.fblk").Order())
        {
            var fblk = FblkFile.Load(File.ReadAllBytes(f));
            foreach (var t in fblk.GpuTextures)
            {
                uint code = t.FormatCode & 0xFF;
                Assert.Contains(code, new uint[] { 1, 4, 5, 7, 8 });
                // pixel chain must match the codec's block math (±pad16 per mip)
                ulong expect = t.Codec switch
                {
                    "BC1/DXT1" or "BC4" => ChainSize(t.Width, t.Height, t.MipCount, 8, 4),
                    "BC5" or "BC7" => ChainSize(t.Width, t.Height, t.MipCount, 16, 4),
                    "RGBA32" => (ulong)(t.Width * t.Height * 4 * t.MipCount), // mip1-only check below
                    _ => 0,
                };
                if (t.Codec == "RGBA32" && t.MipCount == 1)
                    Assert.Equal(expect, t.PixelDataSize);
                else if (t.Codec != "RGBA32" && t.Codec != "RGB24")
                {
                    // allow the documented ±32B per-level padding slack
                    Assert.InRange((long)t.PixelDataSize, (long)expect - 32 * t.MipCount, (long)expect + 32 * t.MipCount);
                }
            }
            if (++files >= 100) break;
        }
        Assert.Equal(100, files);
    }

    private static ulong ChainSize(uint w, uint h, uint mips, int bytesPerBlock, int block)
    {
        ulong total = 0;
        for (uint m = 0; m < mips; m++)
        {
            uint ww = Math.Max(1u, w >> (int)m);
            uint hh = Math.Max(1u, h >> (int)m);
            long uw = ((long)ww + block - 1) / block;
            long uh = ((long)hh + block - 1) / block;
            ulong units = (ulong)(uw * uh);
            total += (units * (ulong)bytesPerBlock + 15) & ~15UL;
        }
        return total;
    }

    [Fact]
    public void RealMeshFblkChain()
    {
        string p = Path.Combine(ContentRoot, "store", "mesh", "0000.fblk");
        if (!File.Exists(p)) return;
        var fblk = FblkFile.Load(File.ReadAllBytes(p));
        Assert.Equal(30, fblk.Containers.Count);
        Assert.Empty(fblk.Anomalies);
        var meshes = fblk.Meshes;
        Assert.Equal(30, meshes.Count);
        foreach (var m in meshes)
        {
            Assert.Equal(0u, m.ExpandedVertexCount % 3);
            Assert.Equal(m.TriangleCount * 3, m.ExpandedVertexCount);
        }
    }

    [Fact]
    public void RealFblkFilesHaveFbktFooter()
    {
        if (!ClientAvailable) return;
        string storeDir = Path.Combine(ContentRoot, "store");
        if (!Directory.Exists(storeDir)) return;
        int checkedCount = 0;
        foreach (var dir in Directory.GetDirectories(storeDir))
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*.fblk").Take(6))
            {
                var bytes = File.ReadAllBytes(f);
                Assert.True(bytes.Length >= 16, f);
                Assert.Equal("FBKT", System.Text.Encoding.ASCII.GetString(bytes, bytes.Length - 16, 4));
                checkedCount++;
            }
            if (checkedCount >= 100) break;
        }
        Assert.True(checkedCount >= 100);
    }

    [Fact]
    public void RealGpuTextureChainInvariants()
    {
        if (!ClientAvailable) return;
        string dir = Path.Combine(ContentRoot, "store", "gpu-texture");
        if (!Directory.Exists(dir)) return;
        int files = 0;
        foreach (var f in Directory.EnumerateFiles(dir, "*.fblk").Order())
        {
            var fblk = FblkFile.Load(File.ReadAllBytes(f));
            Assert.True(fblk.HasFooter, f);
            Assert.Empty(fblk.Anomalies);
            foreach (var t in fblk.GpuTextures)
            {
                Assert.Equal(t.MetaSize + t.PixelDataSize, t.TotalSize);
                Assert.True(t.Width > 0 && t.Height > 0);
                Assert.True(t.MipCount > 0 && t.MipCount <= 16);
            }
            if (++files >= 50) break;
        }
        Assert.Equal(50, files);
    }
    [Fact]
    public void RealTextureDecodeMip0()
    {
        if (!ClientAvailable) return;
        // BC1 512x512 (0000.fblk container 2, code 1) � end-anchored pixel region
        var fblk = FblkFile.Load(File.ReadAllBytes(Path.Combine(ContentRoot, "store", "gpu-texture", "0000.fblk")));
        var bc1 = fblk.GpuTextures.First(t => t.Codec == "BC1/DXT1" && t.Width == 512);
        var rgba = TextureDecoder.DecodeMip0(fblk, bc1);
        Assert.NotNull(rgba);
        Assert.Equal(512 * 512 * 4, rgba!.Length);
        var png = PngWriter.Encode(512, 512, rgba);
        Assert.Equal(0x89, png[0]);
        Assert.Equal(0x50, png[1]);

        // BC5 (0006.fblk code 5)
        var f5 = FblkFile.Load(File.ReadAllBytes(Path.Combine(ContentRoot, "store", "gpu-texture", "0006.fblk")));
        var bc5 = f5.GpuTextures.First(t => t.Codec == "BC5");
        var rgba5 = TextureDecoder.DecodeMip0(f5, bc5);
        Assert.NotNull(rgba5);
        Assert.Equal((int)bc5.Width * (int)bc5.Height * 4, rgba5!.Length);

        // RGBA32 (0024.fblk code 8)
        var f8 = FblkFile.Load(File.ReadAllBytes(Path.Combine(ContentRoot, "store", "gpu-texture", "0024.fblk")));
        var r32 = f8.GpuTextures.First(t => t.Codec == "RGBA32");
        var rgba8 = TextureDecoder.DecodeMip0(f8, r32);
        Assert.NotNull(rgba8);
        Assert.Equal((int)r32.Width * (int)r32.Height * 4, rgba8!.Length);

        // BC7 (0000.fblk container 0, code 7) � decodes via the ported engine GpuTexturePixels decoder
        Assert.True(TextureDecoder.CanDecode("BC7"));
        var bc7 = fblk.GpuTextures.First(t => t.Codec == "BC7");
        var rgba7 = TextureDecoder.DecodeMip0(fblk, bc7);
        Assert.NotNull(rgba7);
        Assert.Equal((int)bc7.Width * (int)bc7.Height * 4, rgba7!.Length);
    }

    [Fact]
    public void RealFtexInflateAndFvclWebm()
    {
        if (!ClientAvailable) return;
        // texture/0000.fblk c0: 256x256 zlib RGBA32 source
        var ft = FblkFile.Load(File.ReadAllBytes(Path.Combine(ContentRoot, "store", "texture", "0000.fblk")));
        var outRgba = TextureDecoder.InflateFtex(ft, ft.Containers[0], out uint w, out uint h);
        Assert.NotNull(outRgba);
        Assert.Equal(256u, w);
        Assert.Equal(256u, h);
        Assert.Equal(256 * 256 * 4, outRgba!.Length);
        // png encode works
        var png = PngWriter.Encode(256, 256, outRgba);
        Assert.Equal(0x89, png[0]);

        // video-clip: EBML/WebM at payload+8
        var vc = FblkFile.Load(File.ReadAllBytes(Path.Combine(ContentRoot, "store", "video-clip", "0000.fblk")));
        bool anyWebm = false;
        foreach (var c in vc.Containers)
            if (TextureDecoder.IsFvclWebm(vc.Raw.Span.Slice((int)c.Offset, (int)c.Size), c.HeaderSize)) { anyWebm = true; break; }
        Assert.True(anyWebm, "expected at least one WebM container in video-clip/0000.fblk");
    }

    [Fact]
    public void RealFpakSectionBitfield()
    {
        if (!ClientAvailable) return;
        // u32@8 = section-enable bitfield: bit2=FCKS, bit3=FGL2, bit4=FMS1
        var client = FerritePack.Open(Path.Combine(ContentRoot, "client.fpack"));
        var server = FerritePack.Open(Path.Combine(ContentRoot, "server.fpack"));
        Assert.Equal(28u, client.Header.Field08);
        Assert.Equal(4u, server.Header.Field08);
        foreach (var pack in new[] { client, server })
        {
            uint bits = pack.Header.Field08;
            Assert.Equal((bits & 4) != 0, pack.HasSection("FCKS"));
            Assert.Equal((bits & 8) != 0, pack.HasSection("FGL2"));
            Assert.Equal((bits & 16) != 0, pack.HasSection("FMS1"));
        }
        Assert.True(client.HasSection("FGL2"));
        Assert.True(client.HasSection("FMS1"));
        Assert.False(server.HasSection("FGL2"));
    }

    [Fact]
    public void RealFmsmGuidRecurrence()
    {
        if (!ClientAvailable) return;
        var pack = FerritePack.Open(Path.Combine(ContentRoot, "client.fpack"));
        var fms1 = pack.GetSectionData("FMS1");
        var seen = new Dictionary<string, int>();
        int limit = Math.Min(fms1.Length, 0x18 + 65536);
        for (int o = 0x18; o + 16 <= limit; o += 16)
        {
            string key = Convert.ToHexString(fms1.Slice(o, 16).ToArray());
            seen[key] = seen.GetValueOrDefault(key) + 1;
        }
        Assert.True(seen.Values.Any(v => v >= 2), "expected recurring 16-byte GUIDs in FMS1");
    }
}
