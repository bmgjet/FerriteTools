using System.Text;
using Ferrite.Core;
using Xunit;

namespace Ferrite.Core.Tests;

public class HashTests
{
    // Vectors generated with the reference python xxhash library.
    [Theory]
    [InlineData("", 0xEF46DB3751D8E999)]
    [InlineData("a", 0xD24EC4F1A98C6E5B)]
    [InlineData("123456789", 0x8CB841DB40E6AE83)]
    public void XxHash64KnownVectors(string s, ulong expected)
    {
        Assert.Equal(expected, FerriteHash.Hash(System.Text.Encoding.UTF8.GetBytes(s)));
    }

    [Fact]
    public void XxHash64PatternAndSeed()
    {
        var pattern = new byte[100];
        for (int i = 0; i < pattern.Length; i++) pattern[i] = (byte)i;
        Assert.Equal(0x6AC1E58032166597ul, FerriteHash.Hash(pattern));
        Assert.Equal(0x819D2B726001D507ul, FerriteHash.Hash(pattern, 42));
    }

    [Fact]
    public void FileHashExcludesFooter()
    {
        // hash of file-minus-footer differs from hash of the whole file
        var data = Synth.BuildFgtxChain();
        ulong withFooter = FerriteHash.Hash(data);
        ulong without = FerriteHash.FileHash(data);
        Assert.NotEqual(withFooter, without);
        // PatchFooterHash writes the computed value into the footer slot
        bool patched = FerriteHash.PatchFooterHash(data);
        Assert.True(patched);
        Assert.Equal(without, FerriteHash.FooterHash(data));
        // no footer → no patch
        var noFooter = new byte[64];
        Assert.False(FerriteHash.PatchFooterHash(noFooter));
    }
}

public class PackTests
{
    [Fact]
    public void ParseSyntheticPack()
    {
        var pack = FerritePack.FromBytes(Synth.BuildPack());

        Assert.Equal(6, pack.Header.Version);
        Assert.Equal(2, pack.AssetCount);
        Assert.Equal(2, pack.StoreFileCount);
        Assert.Equal(3ul, pack.Header.NameCount);

        var a0 = pack.GetAsset(0);
        Assert.Equal(AssetType.Prefab, a0.AssetType);
        Assert.Equal(0u, a0.NameIndex);
        Assert.Equal(100ul, a0.DataSize);
        Assert.Equal(0xFFFFFFFFul, a0.F70);
        Assert.Equal(64, a0.ContentHash.Length);

        var a1 = pack.GetAsset(1);
        Assert.Equal(AssetType.Text, a1.AssetType);
        Assert.Equal(2u, a1.NameIndex);
        Assert.Equal("world", pack.GetAssetName(2));
        Assert.Equal("", pack.GetAssetName(0));
        Assert.Equal("", pack.GetAssetName(1));

        var sf = pack.GetStoreFile(0);
        Assert.Equal(AssetType.Prefab, sf.Type);
        Assert.Equal(0u, sf.FileIndex);
        Assert.Equal(144144ul, sf.FileSize);
        Assert.Equal(0x1234ul, sf.FileHash);

        var h = pack.GetHashIndex(0);
        Assert.Equal(0xABCDul, h.Hash);
        Assert.Equal(1ul, h.Index);

        Assert.True(pack.HasSection("TEST"));
        Assert.True(pack.HasSection("FCKS"));
        Assert.Equal(2, pack.Sections.Count);
        Assert.Equal(32, pack.GetSectionData("TEST").Length);
        Assert.Equal(0xA0, pack.GetSectionData("TEST").Span[0]);

        Assert.Equal("", pack.BuildInfo.CookInfo); // special indices are 0 → empty names
    }

    [Fact]
    public void FcksDecodeRoundTrip()
    {
        var pack = FerritePack.FromBytes(Synth.BuildPack());
        var fcks = pack.Fcks!;
        Assert.Equal(9u, fcks.Version);
        Assert.Equal(4096ul, fcks.DeclaredSize);
        Assert.Equal(4096, fcks.Data.Length);
        Assert.Equal(0x00, fcks.Data[0]);
        Assert.Equal(0xFF, fcks.Data[255]);
        Assert.Equal(0x00, fcks.Data[256]);
        Assert.Equal(0xFF, fcks.Data[4095]);
        Assert.True(fcks.ContainsOffset(100));
        Assert.False(fcks.ContainsOffset(4096));
        Assert.Same(fcks, pack.Fcks); // property caches
    }

    [Fact]
    public void StorePathFor()
    {
        var e = new StoreFileEntry(AssetType.GpuTexture, 3269, 100, 0);
        Assert.Equal(Path.Combine("gpu-texture", "3269.fblk"), FerritePack.StorePathFor(e));
    }

    [Fact]
    public void WriterWithoutReplacementsIsByteIdentical()
    {
        var bytes = Synth.BuildPack();
        var pack = FerritePack.FromBytes(bytes);
        var writer = new FerritePackWriter(pack);
        Assert.Equal(bytes, writer.ToBytes());
    }

    [Fact]
    public void WriterReplacesSectionAndRebuildsFooter()
    {
        var pack = FerritePack.FromBytes(Synth.BuildPack());
        var writer = new FerritePackWriter(pack);
        byte[] replacement = new byte[48];
        replacement[0] = 0xFF;
        writer.ReplaceSection("TEST", replacement);

        byte[] result = writer.ToBytes();
        var pack2 = FerritePack.FromBytes(result); // re-parse validates structure + footer

        Assert.Equal(48, pack2.GetSectionData("TEST").Length);
        Assert.Equal(0xFF, pack2.GetSectionData("TEST").Span[0]);
        Assert.Equal((ulong)result.Length, pack2.Header.FileSize);
        Assert.Equal(2, pack2.AssetCount);
        Assert.Equal(2, pack2.StoreFileCount);
        Assert.Equal("world", pack2.GetAssetName(2));
        Assert.Equal(2, pack2.Sections.Count);
        Assert.Equal("TEST", pack2.Sections[1].Tag);
        Assert.Equal("FCKS", pack2.Sections[0].Tag);
    }

    [Fact]
    public void BadMagicThrows()
    {
        var bytes = Synth.BuildPack();
        bytes[0] = (byte)'X';
        Assert.Throws<InvalidDataException>(() => FerritePack.FromBytes(bytes));
    }

    [Fact]
    public void MissingFooterThrows()
    {
        var bytes = Synth.BuildPack();
        bytes[^4] = (byte)'X';
        Assert.Throws<InvalidDataException>(() => FerritePack.FromBytes(bytes));
    }
}

public class ContainerTests
{
    [Fact]
    public void AudioClipParseAndExtract()
    {
        var c = FerriteContainer.Load(Synth.BuildAudioClip());
        var ac = Assert.IsType<AudioClipContainer>(c);
        Assert.Equal("FACL", ac.Magic);
        Assert.Equal(AssetType.AudioClip, ac.Type);
        Assert.Equal(2, ac.Channels);
        Assert.Equal(44100, ac.SampleRate);
        Assert.Equal(0x60, ac.Blob0Offset);
        var blob = Assert.Single(ac.Blobs);
        Assert.Equal("ogg-audio", blob.Label);
        Assert.Equal(0x60, blob.Offset);
        Assert.Equal(0x100, blob.Length);
    }

    [Fact]
    public void AudioClipRewriteSameSize()
    {
        var data = Synth.BuildAudioClip();
        var ac = (AudioClipContainer)FerriteContainer.Load(data);
        var newOgg = new byte[0x100];
        Encoding.ASCII.GetBytes("OggX").CopyTo(newOgg, 0);
        byte[] result = ContainerWriter.ReplaceAudioPayload(ac, newOgg);
        Assert.Equal(data.Length, result.Length);
        var c2 = FerriteContainer.Load(result);
        var ac2 = Assert.IsType<AudioClipContainer>(c2);
        Assert.Equal(0x60, ac2.Blob0Offset);
        Assert.Equal("OggX", Encoding.ASCII.GetString(result.AsSpan(0x60, 4)));
        Assert.Equal(data.AsSpan(0, 0x60).ToArray(), result.AsSpan(0, 0x60).ToArray()); // header intact
    }

    [Fact]
    public void TextParseAndExtract()
    {
        const string json = "{\"hello\":\"world\"}";
        var c = FerriteContainer.Load(Synth.BuildText(json));
        var tc = Assert.IsType<TextContainer>(c);
        Assert.Equal(AssetType.Text, tc.Type);
        Assert.Equal(json, tc.Text);
        var blob = Assert.Single(tc.Blobs);
        Assert.Equal("text", blob.Label);
        Assert.Equal(json, Encoding.UTF8.GetString(tc.Raw.Span.Slice((int)blob.Offset, (int)blob.Length)));
    }

    [Fact]
    public void TextRewrite()
    {
        var data = Synth.BuildText("{\"a\":1}");
        var tc = (TextContainer)FerriteContainer.Load(data);
        byte[] result = ContainerWriter.ReplaceTextPayload(tc, "{\"b\":22}"u8.ToArray());
        var c2 = (TextContainer)FerriteContainer.Load(result);
        Assert.Equal("{\"b\":22}", c2.Text);
    }

    [Fact]
    public void BundleV3TableAndBlobs()
    {
        var c = FerriteContainer.Load(Synth.BuildBundle());
        var bc = Assert.IsType<BundleContainer>(c);
        Assert.Equal(AssetType.Prefab, bc.Type);
        Assert.Equal(2, bc.Table.Count);
        Assert.Equal(1ul, bc.Table[0].Id);
        Assert.Equal(0xE0ul, bc.Table[0].Offset);
        Assert.Equal(2, bc.Blobs.Count);
        Assert.Equal(16, bc.Blobs[0].Length);
        Assert.Equal(0x30, bc.Blobs[1].Length);
    }

    [Fact]
    public void GenericContainerForOtherMagics()
    {
        // FGTX-style header
        var data = new byte[0x100];
        Synth.PutTag(data, 0, "FGTX");
        Le.P16(data, 4, 1);
        Le.P16(data, 6, 14);
        Le.P32(data, 8, 13);
        Le.P32(data, 0xC, 0x90);
        var c = FerriteContainer.Load(data);
        var g = Assert.IsType<GenericContainer>(c);
        Assert.Equal("FGTX", g.Magic);
        Assert.Equal(AssetType.GpuTexture, g.Type);
        Assert.Equal(0x90u, g.HeaderSize);
        Assert.Single(g.Blobs);
        Assert.Equal("raw-payload", g.Blobs[0].Label);
    }

    [Fact]
    public void FclpHeaderSizeFromField08()
    {
        var data = new byte[0x100];
        Synth.PutTag(data, 0, "FCLP");
        Le.P16(data, 4, 2);
        Le.P16(data, 6, 9);
        Le.P32(data, 8, 0x88);  // header size for FCLP lives at u32@8
        Le.P32(data, 0xC, 0);
        var c = FerriteContainer.Load(data);
        Assert.Equal(0x88u, c.HeaderSize);
        Assert.Equal(AssetType.Clip, c.Type);
    }

    [Fact]
    public void FblkFileFgtxChain()
    {
        var fblk = FblkFile.Load(Synth.BuildFgtxChain());
        Assert.Equal("FGTX", fblk.FileMagic);
        Assert.Equal(2, fblk.Containers.Count);
        Assert.True(fblk.HasFooter);
        Assert.Equal(0u, fblk.FooterField);
        Assert.Equal(0xCAFEBABE12345678ul, fblk.FileHash);
        Assert.Empty(fblk.Anomalies);

        var gtx = fblk.GpuTextures;
        Assert.Equal(2, gtx.Count);
        Assert.Equal(256u, gtx[0].Width);
        Assert.Equal(256u, gtx[0].Height);
        Assert.Equal(9u, gtx[0].MipCount);
        Assert.Equal(13u, gtx[0].Format);
        Assert.Equal(7u, gtx[0].FormatCode & 0xFF);       // synth writes codec class 7
        Assert.Equal("BC7", gtx[0].Codec);
        Assert.Equal(512u, gtx[1].Width);
        Assert.Equal(10u, gtx[1].MipCount);
        Assert.Equal(17u, gtx[1].Format);
        // invariant: total == meta + pixel
        foreach (var t in gtx)
            Assert.Equal(t.MetaSize + t.PixelDataSize, t.TotalSize);
        // container chain tiles the file exactly
        long end = 0;
        foreach (var cnt in fblk.Containers) { Assert.Equal(end, cnt.Offset); end += cnt.Size; }
        Assert.Equal(fblk.Raw.Length - 16, end);
    }

    [Fact]
    public void FblkFileFmshChain()
    {
        var fblk = FblkFile.Load(Synth.BuildFmshChain());
        Assert.Equal("FMSH", fblk.FileMagic);
        Assert.Equal(2, fblk.Containers.Count);
        Assert.Equal(0x1122334455667788ul, fblk.FileHash);
        Assert.Empty(fblk.Anomalies);

        var meshes = fblk.Meshes;
        Assert.Equal(2, meshes.Count);
        Assert.Equal(263u, meshes[0].TriangleCount);      // 789 / 3
        Assert.Equal(789u, meshes[0].ExpandedVertexCount);
        Assert.Equal(2, meshes[0].ElementSize);           // f08=4 → bit0=0 → f16
        Assert.Equal(4u, meshes[1].TriangleCount);        // 12 / 3
        Assert.Equal(6u, meshes[1].Field08);
        Assert.Equal(2, meshes[1].ElementSize);
    }

    [Fact]
    public void FblkFileSingleContainerAudioChain()
    {
        // FACL audio + FBKT footer: u64@0x10 == container size → walks as a 1-container chain
        var audio = Synth.BuildAudioClip();
        var withFooter = new byte[audio.Length + 16];
        audio.CopyTo(withFooter, 0);
        Synth.PutFooter(withFooter, audio.Length, 0xAABBCCDDEEFF0011);

        var fblk = FblkFile.Load(withFooter);
        Assert.Equal("FACL", fblk.FileMagic);
        var cnt = Assert.Single(fblk.Containers);
        Assert.Equal(0, cnt.Offset);
        Assert.Equal(audio.Length, cnt.Size);
        Assert.Equal((ulong)audio.Length, cnt.LogicalSize);
        Assert.True(fblk.HasFooter);
        Assert.Equal(0xAABBCCDDEEFF0011ul, fblk.FileHash);
        Assert.Empty(fblk.Anomalies);
        // typed audio view: blob0Offset is container-relative, OggS verified
        var av = Assert.Single(fblk.AudioClips);
        Assert.Equal(0x60, av.BlobOffset);
        Assert.True(av.OggAtBlob);
        Assert.Equal(2, av.Channels);
        Assert.Equal(44100, av.SampleRate);
        Assert.Equal(audio.Length - 0x60, av.OggLength);
    }

    [Fact]
    public void FblkFilePaddedStrideChain()
    {
        // lod-chain style: logical size 419, physical stride align16(419) = 432
        const int logical = 419;
        const int stride = 432; // (419 + 15) & ~15
        int total = stride * 2 + 16;
        var data = new byte[total];
        for (int i = 0; i < 2; i++)
        {
            int off = i * stride;
            Synth.PutTag(data, off, "FCAB");
            Le.P16(data, off + 4, 1);
            Le.P16(data, off + 6, 26); // LodChain
            Le.P32(data, off + 8, 0);
            Le.P32(data, off + 0xC, 0x20);
            Le.P64(data, off + 0x10, (ulong)logical); // logical size < physical stride
            for (int j = 0x20; j < logical; j++) data[off + j] = (byte)(j & 0xFF);
            // padding 419..431 stays zero
        }
        Synth.PutFooter(data, stride * 2, 0x99AABBCCDDEEFF00);

        var fblk = FblkFile.Load(data);
        Assert.Equal(2, fblk.Containers.Count);
        Assert.Empty(fblk.Anomalies);
        foreach (var c in fblk.Containers)
        {
            Assert.Equal(stride, c.Size);        // physical stride
            Assert.Equal((ulong)logical, c.LogicalSize); // raw u64@0x10
            Assert.Equal(AssetType.LodChain, c.Type);
        }
        Assert.Equal(stride, fblk.Containers[1].Offset);
        long end = 0;
        foreach (var c in fblk.Containers) { end += c.Size; }
        Assert.Equal(total - 16, end);
    }

    [Fact]
    public void FblkFileBadSizeFallsBackToSingleContainer()
    {
        // u64@0x10 does not describe the file (legacy/garbage size field) → defensive fallback
        var audio = Synth.BuildAudioClip();
        Le.P64(audio, 0x10, 0x1000); // bogus: bigger than the file
        var withFooter = new byte[audio.Length + 16];
        audio.CopyTo(withFooter, 0);
        Synth.PutFooter(withFooter, audio.Length, 0x1234);

        var fblk = FblkFile.Load(withFooter);
        var cnt = Assert.Single(fblk.Containers);
        Assert.Equal(audio.Length, cnt.Size); // spans [0, footer)
        Assert.NotEmpty(fblk.Anomalies);      // anomaly recorded, file still usable
        Assert.True(fblk.HasFooter);
    }

    [Fact]
    public void FblkWriterReplaceContainerRehashes()
    {
        var data = Synth.BuildFgtxChain();
        var fblk = FblkFile.Load(data);
        var c1 = fblk.Containers[1];
        // build a replacement container (same magic, different size)
        int newLen = 0x90 + 64;
        var nb = new byte[newLen];
        Synth.PutTag(nb, 0, "FGTX");
        Le.P16(nb, 4, 1);
        Le.P16(nb, 6, 14);
        Le.P32(nb, 8, 13);
        Le.P32(nb, 0xC, 0x90);
        Le.P64(nb, 0x10, (ulong)newLen);

        byte[] result = FblkWriter.ReplaceContainer(data, 1, nb);

        // chain still walks cleanly with the new size
        var f2 = FblkFile.Load(result);
        Assert.Equal(2, f2.Containers.Count);
        Assert.Empty(f2.Anomalies);
        Assert.Equal(newLen, f2.Containers[1].Size);
        Assert.Equal((ulong)newLen, f2.Containers[1].LogicalSize); // size field auto-patched
        // container 0 bytes untouched
        Assert.Equal(data.AsSpan(0, (int)fblk.Containers[0].Size).ToArray(), result.AsSpan(0, (int)fblk.Containers[0].Size).ToArray());
        // footer re-hashed: XXH64 of footer-excluded bytes
        Assert.Equal(FerriteHash.FileHash(result), f2.FileHash);
        Assert.NotEqual(0xCAFEBABE12345678ul, f2.FileHash);
    }

    [Fact]
    public void FblkWriterRejectsWrongMagic()
    {
        var data = Synth.BuildFgtxChain();
        var nb = new byte[0x90];
        Synth.PutTag(nb, 0, "FMSH");
        Assert.Throws<ArgumentException>(() => FblkWriter.ReplaceContainer(data, 0, nb));
    }

    [Fact]
    public void FblkFileDetectsBrokenChain()
    {
        var data = Synth.BuildFgtxChain();
        int c0Size = 0x90 + 100; // container 0 size from the builder
        // corrupt container 1's size field (at c0Size + 0x10) → walk stops with anomaly
        Le.P64(data, c0Size + 0x10, 0x7FFFFFFF);
        var fblk = FblkFile.Load(data);
        Assert.Single(fblk.Containers);
        Assert.NotEmpty(fblk.Anomalies);
        Assert.True(fblk.HasFooter); // footer still detected at end of file
    }
}
public class TextureTests
{
    private static byte[] BuildBcTextureFile(uint w, uint h, uint code, byte[] mip0, uint f08 = 0)
    {
        long stride = 0x90 + mip0.Length;
        var data = new byte[stride + 16];
        Synth.PutTag(data, 0, "FGTX");
        Le.P16(data, 4, 1);
        Le.P16(data, 6, 14);
        Le.P32(data, 8, f08);
        Le.P32(data, 0xC, 0x90);
        Le.P64(data, 0x10, (ulong)stride);
        Le.P32(data, 0x30, w);
        Le.P32(data, 0x34, h);
        Le.P32(data, 0x38, 1);
        Le.P32(data, 0x3C, code);
        Le.P64(data, 0x70, 0);
        Le.P64(data, 0x78, (ulong)mip0.Length);
        Le.P64(data, 0x80, (ulong)mip0.Length);
        mip0.CopyTo(data.AsSpan((int)(stride - mip0.Length)));
        Synth.PutFooter(data, (int)stride, 0x1234);
        return data;
    }

    [Fact]
    public void Bc1OpaqueDecode()
    {
        var block = new byte[8];
        Le.P16(block, 0, 0xF800); // c0 = red
        Le.P16(block, 2, 0x0000); // c1 = black
        Le.P32(block, 4, 0);      // all indices -> 0
        var fblk = FblkFile.Load(BuildBcTextureFile(4, 4, 1, block));
        var t = fblk.GpuTextures.Single();
        Assert.Equal("BC1/DXT1", t.Codec);
        var rgba = TextureDecoder.DecodeMip0(fblk, t);
        Assert.NotNull(rgba);
        Assert.Equal(16 * 4, rgba!.Length);
        for (int i = 0; i < 16; i++)
        {
            Assert.Equal(255, rgba[i * 4]);
            Assert.Equal(0, rgba[i * 4 + 1]);
            Assert.Equal(0, rgba[i * 4 + 2]);
            Assert.Equal(255, rgba[i * 4 + 3]);
        }
    }

    [Fact]
    public void Bc1AlphaModeDecode()
    {
        // c0=green(0x07E0) < c1=red(0xF800) -> punch-through alpha mode;
        // bitmask all-3 -> index 3 = (c0+c1)/3 with alpha 0
        var block = new byte[8];
        Le.P16(block, 0, 0x07E0);
        Le.P16(block, 2, 0xF800);
        Le.P32(block, 4, 0xFFFFFFFF);
        var fblk = FblkFile.Load(BuildBcTextureFile(4, 4, 1, block));
        var rgba = TextureDecoder.DecodeMip0(fblk, fblk.GpuTextures.Single());
        Assert.NotNull(rgba);
        for (int i = 0; i < 16; i++)
        {
            Assert.Equal(85, rgba![i * 4]);
            Assert.Equal(85, rgba[i * 4 + 1]);
            Assert.Equal(0, rgba[i * 4 + 2]);
            Assert.Equal(0, rgba[i * 4 + 3]);
        }
    }

    [Fact]
    public void Bc4AndBc5Decode()
    {
        var bc4 = new byte[8];
        bc4[0] = 0xFF; bc4[1] = 0x00; // c0=255, c1=0; indices 0 -> 255
        var f = FblkFile.Load(BuildBcTextureFile(4, 4, 4, bc4));
        var rgba = TextureDecoder.DecodeMip0(f, f.GpuTextures.Single());
        Assert.NotNull(rgba);
        for (int i = 0; i < 16; i++)
        {
            Assert.Equal(255, rgba![i * 4]);
            Assert.Equal(255, rgba[i * 4 + 1]);
            Assert.Equal(255, rgba[i * 4 + 2]);
            Assert.Equal(255, rgba[i * 4 + 3]);
        }

        var bc5 = new byte[16];
        bc5[0] = 0xFF; bc5[1] = 0x00;              // R block: c0=255
        bc5[8] = 0x80; bc5[9] = 0x00;              // G block: c0=128
        var f2 = FblkFile.Load(BuildBcTextureFile(4, 4, 5, bc5));
        var rgba2 = TextureDecoder.DecodeMip0(f2, f2.GpuTextures.Single());
        Assert.NotNull(rgba2);
        for (int i = 0; i < 16; i++)
        {
            Assert.Equal(255, rgba2![i * 4]);
            Assert.Equal(128, rgba2[i * 4 + 1]);
            Assert.Equal(0, rgba2[i * 4 + 2]);
            Assert.Equal(255, rgba2[i * 4 + 3]);
        }
    }

    [Fact]
    public void Rgba32Passthrough()
    {
        var mip = new byte[2 * 2 * 4];
        for (int i = 0; i < 4; i++)
        {
            mip[i * 4] = (byte)(i * 10); mip[i * 4 + 1] = (byte)(i * 20);
            mip[i * 4 + 2] = (byte)(i * 30); mip[i * 4 + 3] = 255;
        }
        var f = FblkFile.Load(BuildBcTextureFile(2, 2, 8, mip));
        var rgba = TextureDecoder.DecodeMip0(f, f.GpuTextures.Single());
        Assert.NotNull(rgba);
        Assert.Equal(mip, rgba);
    }

    [Fact]
    public void Bc7IsDecodable()
    {
        Assert.True(TextureDecoder.CanDecode("BC7"));
        Assert.True(TextureDecoder.CanDecode("BC1/DXT1"));
        Assert.True(TextureDecoder.CanDecode("BC4"));
        Assert.True(TextureDecoder.CanDecode("BC5"));
        Assert.True(TextureDecoder.CanDecode("RGBA32"));
        Assert.True(TextureDecoder.CanDecode("RGB24"));
    }

    [Fact]
    public void PngWriterRoundTrip()
    {
        var rgba = new byte[2 * 2 * 4];
        for (int i = 0; i < 4; i++)
        {
            rgba[i * 4] = (byte)(i * 10); rgba[i * 4 + 1] = (byte)(i * 20);
            rgba[i * 4 + 2] = (byte)(i * 30); rgba[i * 4 + 3] = 255;
        }
        var png = PngWriter.Encode(2, 2, rgba);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png.Take(8).ToArray());
        Assert.Equal("IHDR", System.Text.Encoding.ASCII.GetString(png, 12, 4));
        Assert.Equal(new byte[] { 0, 0, 0, 2 }, png.Skip(16).Take(4).ToArray()); // BE width
        Assert.Equal(new byte[] { 0, 0, 0, 2 }, png.Skip(20).Take(4).ToArray()); // BE height
        Assert.Equal(8, png[24]);
        Assert.Equal(6, png[25]);
        int pos = 8 + 25; // IDAT chunk start (length field)
        Assert.Equal("IDAT", System.Text.Encoding.ASCII.GetString(png, pos + 4, 4));
        int len = (png[pos] << 24) | (png[pos + 1] << 16) | (png[pos + 2] << 8) | png[pos + 3]; // BE chunk length
        var idat = png.AsSpan(pos + 8, len);
        Assert.Equal(0x78, idat[0]);
        Assert.Equal(0x9C, idat[1]);
        var body = idat.Slice(2, len - 6).ToArray();
        using var ms = new MemoryStream(body);
        using var ds = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Decompress);
        var raw = new MemoryStream();
        ds.CopyTo(raw);
        var rawBytes = raw.ToArray();
        Assert.Equal(2 * (2 * 4 + 1), rawBytes.Length);
        for (int y = 0; y < 2; y++)
        {
            Assert.Equal(0, rawBytes[y * 9]);
            for (int x = 0; x < 2; x++)
            {
                int o = y * 9 + 1 + x * 4;
                Assert.Equal(rgba[(y * 2 + x) * 4], rawBytes[o]);
                Assert.Equal(rgba[(y * 2 + x) * 4 + 1], rawBytes[o + 1]);
                Assert.Equal(rgba[(y * 2 + x) * 4 + 2], rawBytes[o + 2]);
                Assert.Equal(255, rawBytes[o + 3]);
            }
        }
    }
}

public class FtexVclTests
{
    private static byte[] BuildFtex(uint w, uint h, byte[] rgba)
    {
        using var ms = new MemoryStream();
        using (var zs = new System.IO.Compression.ZLibStream(ms, System.IO.Compression.CompressionLevel.Fastest, true))
            zs.Write(rgba);
        byte[] comp = ms.ToArray();
        long stride = 0x58 + 8 + comp.Length;
        var data = new byte[stride + 16];
        Synth.PutTag(data, 0, "FTEX");
        Le.P16(data, 4, 1);
        Le.P16(data, 6, 11); // Texture
        Le.P32(data, 8, 3);
        Le.P32(data, 0xC, 0x58);
        Le.P64(data, 0x10, (ulong)stride);
        Le.P32(data, 0x18, w);
        Le.P32(data, 0x1C, h);
        Le.P32(data, 0x20, 4);
        Le.P32(data, 0x24, 1);
        Le.P64(data, 0x30, (ulong)(w * h * 4));
        Le.P64(data, 0x38, 0x60);
        Le.P64(data, 0x40, (ulong)comp.Length);
        comp.CopyTo(data.AsSpan(0x60));
        Synth.PutFooter(data, (int)stride, 0xABCD);
        return data;
    }

    [Fact]
    public void FtexInflateRoundTrip()
    {
        var rgba = new byte[8 * 8 * 4];
        for (int i = 0; i < 8 * 8; i++)
        {
            rgba[i * 4] = (byte)i; rgba[i * 4 + 1] = (byte)(i * 2);
            rgba[i * 4 + 2] = (byte)(i * 3); rgba[i * 4 + 3] = 255;
        }
        var fblk = FblkFile.Load(BuildFtex(8, 8, rgba));
        var outRgba = TextureDecoder.InflateFtex(fblk, fblk.Containers[0], out uint w, out uint h);
        Assert.NotNull(outRgba);
        Assert.Equal(8u, w);
        Assert.Equal(8u, h);
        Assert.Equal(rgba, outRgba);
    }

    [Fact]
    public void FvclWebmDetection()
    {
        long stride = 0x48 + 8 + 16;
        var data = new byte[stride + 16];
        Synth.PutTag(data, 0, "FVCL");
        Le.P16(data, 4, 1);
        Le.P16(data, 6, 23); // VideoClip
        Le.P32(data, 8, 0);
        Le.P32(data, 0xC, 0x48);
        Le.P64(data, 0x10, (ulong)stride);
        data[0x50] = 0x1A; data[0x51] = 0x45; data[0x52] = 0xDF; data[0x53] = 0xA3;
        var fblk = FblkFile.Load(data);
        Assert.True(TextureDecoder.IsFvclWebm(data.AsSpan(0, (int)stride), 0x48));
        // not webm when the marker is absent
        data[0x50] = 0;
        Assert.False(TextureDecoder.IsFvclWebm(data.AsSpan(0, (int)stride), 0x48));
    }
}
