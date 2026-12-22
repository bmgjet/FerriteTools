#nullable disable
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Ferrite.Content;
using Ferrite.Content.Format;
using Ferrite.Edit;
using Xunit;
using FblkContainer = Ferrite.Core.FblkContainer;
using FblkFile = Ferrite.Core.FblkFile;
using FerriteHash = Ferrite.Core.FerriteHash;
using Le = Ferrite.Core.Le;
using GpuPixelFormat = Ferrite.Content.Format.GpuPixelFormat;
using GpuSwizzle = Ferrite.Content.Format.GpuSwizzle;
using GpuTextureFlags = Ferrite.Content.Format.GpuTextureFlags;
using GpuTextureHeader = Ferrite.Content.Format.GpuTextureHeader;
using PngWriter = Ferrite.Export.PngWriter;
using Rgba8Image = Ferrite.Export.Rgba8Image;
using TextureDecoder = Ferrite.Export.TextureDecoder;

namespace Ferrite.Tests;

public class EditTests
{
    static readonly string ContentRoot = TestPaths.ContentRoot;
    static bool ClientAvailable => File.Exists(Path.Combine(ContentRoot, "client.fpack"));

    static string TempOverlayDir() => Path.Combine(TestPaths.TempRoot, "edit-test-" + Guid.NewGuid().ToString("N"));

    static void DeleteTemp(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
    }

    // ---------- synthetic builders ----------

    static unsafe byte[] ExtractTextData(byte[] blob)
    {
        fixed (byte* p = blob)
        {
            if (!CookedText.TryOpen(p, blob.Length, out CookedText t)) throw new InvalidDataException("not an FTXT blob");
            return t.Data.ToArray();
        }
    }

    static unsafe Rgba8Image DecodeGpu(byte[] blob)
    {
        fixed (byte* p = blob)
            return TextureDecoder.DecodeGpuTexture(p, blob.Length);
    }

    static byte[] MakeOgg(int channels, int rate, long frames)
    {
        byte[] id = new byte[30];
        id[0] = 1;
        Encoding.ASCII.GetBytes("vorbis", id.AsSpan(1));
        Le.P32(id, 7, 0);
        id[11] = (byte)channels;
        Le.P32(id, 12, (uint)rate);
        byte[] p1 = OggPage(id, 0, 1, 2);
        byte[] p2 = OggPage(Enumerable.Repeat((byte)0x55, 24).ToArray(), frames, 2, 4);
        return p1.Concat(p2).ToArray();
    }

    static byte[] OggPage(byte[] body, long granule, int seq, byte headerType)
    {
        var segs = new List<byte>();
        int left = body.Length;
        do
        {
            int n = Math.Min(255, left);
            segs.Add((byte)n);
            left -= n;
        } while (left > 0);
        byte[] page = new byte[27 + segs.Count + body.Length];
        Encoding.ASCII.GetBytes("OggS", page.AsSpan(0));
        page[4] = 0;
        page[5] = headerType;
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(6), granule);
        Le.P32(page, 14, 0x1234);
        Le.P32(page, 18, (uint)seq);
        page[26] = (byte)segs.Count;
        for (int i = 0; i < segs.Count; i++) page[27 + i] = segs[i];
        body.CopyTo(page, 27 + segs.Count);
        return page;
    }

    static byte[] MakeWav(short[] samples, int channels, int rate)
    {
        int dataLen = samples.Length * 2;
        byte[] w = new byte[44 + dataLen];
        Encoding.ASCII.GetBytes("RIFF", w.AsSpan(0));
        Le.P32(w, 4, (uint)(36 + dataLen));
        Encoding.ASCII.GetBytes("WAVE", w.AsSpan(8));
        Encoding.ASCII.GetBytes("fmt ", w.AsSpan(12));
        Le.P32(w, 16, 16);
        Le.P16(w, 20, 1);
        Le.P16(w, 22, (ushort)channels);
        Le.P32(w, 24, (uint)rate);
        Le.P32(w, 28, (uint)(rate * channels * 2));
        Le.P16(w, 32, (ushort)(channels * 2));
        Le.P16(w, 34, 16);
        Encoding.ASCII.GetBytes("data", w.AsSpan(36));
        Le.P32(w, 40, (uint)dataLen);
        for (int i = 0; i < samples.Length; i++) Le.P16(w, 44 + i * 2, (ushort)samples[i]);
        return w;
    }

    static byte[] MakeGpuTemplate(int w = 4, int h = 4)
    {
        var header = new GpuTextureHeader
        {
            Width = w, Height = h, SourceWidth = w, SourceHeight = h,
            Format = GpuPixelFormat.Bc1Rgb,
            Flags = GpuTextureFlags.Srgb | GpuTextureFlags.HasAlpha | GpuTextureFlags.SingleChannel,
            FilterMode = 1, AnisoLevel = 1,
        };
        byte[] level = new byte[GpuTextureFormat.LevelBytes(header.Format, w, h)];
        return GpuTextureFormat.Write(header, Encoding.UTF8.GetBytes("tex"), new[] { level });
    }

    static Rgba8Image MakeImage(int w, int h, bool alpha)
    {
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                px[i] = (byte)(x * 17 + y * 3);
                px[i + 1] = (byte)(y * 29 + x * 5);
                px[i + 2] = (byte)(x * 11 + y * 7);
                px[i + 3] = alpha ? (byte)(x == 0 && y == 0 ? 128 : 255) : (byte)255;
            }
        return new Rgba8Image { Width = w, Height = h, Pixels = px };
    }

    [Fact]
    public void TextBlob_RebuildsWithOffsetsAndName()
    {
        byte[] b1 = BlobBuilders.BuildText(0x1234, "hello\nworld"u8, "greeting.txt"u8);
        Assert.Equal("FTXT", Le.Magic4(b1, 0));
        Assert.Equal(1, Le.U16(b1, 4));
        Assert.Equal((ushort)CookedKind.Text, Le.U16(b1, 6));
        Assert.Equal(0x1234u, Le.U32(b1, 8));
        Assert.Equal(0x38u, Le.U32(b1, 12));
        Assert.Equal((long)b1.Length, Le.I64(b1, 16));
        Assert.Equal(0x40L, Le.I64(b1, 0x18));
        Assert.Equal(11L, Le.I64(b1, 0x20));
        Assert.Equal(0, Le.I64(b1, 0x28) % 16);
        Assert.Equal("hello\nworld"u8.ToArray(), ExtractTextData(b1));

        byte[] b2 = BlobBuilders.RebuildText(b1, "résumé — longer text ✓\nsecond line"u8);
        Assert.Equal("résumé — longer text ✓\nsecond line"u8.ToArray(), ExtractTextData(b2));
        Assert.Equal(12L, Le.I64(b2, 0x30)); // name preserved
        Assert.Equal("greeting.txt"u8.ToArray(), b2.AsSpan((int)Le.I64(b2, 0x28), (int)Le.I64(b2, 0x30)).ToArray());
        Assert.Equal(0, Le.I64(b2, 0x28) % 16);
        Assert.Equal((long)b2.Length, Le.I64(b2, 16));
    }

    [Fact]
    public void AudioBlob_WavAndOgg_ReuildsHeaderFields()
    {
        byte[] template = BlobBuilders.BuildAudio(0x1, AudioClipLoadKind.DecompressOnLoad, 1, 0, 0.9f,
            AudioClipEncoding.Vorbis, 2, 48000, 1000, MakeOgg(2, 48000, 1000), "clip.ogg"u8);

        short[] samples = [-1000, 0, 2000, 32767, -32768, 5];
        byte[] wav = MakeWav(samples, 2, 22050);
        byte[] blob = BlobBuilders.RebuildAudio(template, wav);
        Assert.Equal("FACL", Le.Magic4(blob, 0));
        Assert.Equal(0x58u, Le.U32(blob, 12));
        Assert.Equal(3L, Le.I64(blob, 0x18)); // frames = 6 samples / 2 channels
        Assert.Equal(2, Le.I32(blob, 0x20));
        Assert.Equal(22050, Le.I32(blob, 0x24));
        Assert.Equal((byte)AudioClipEncoding.Pcm16, blob[0x28]);
        Assert.Equal((byte)AudioClipLoadKind.DecompressOnLoad, blob[0x29]);
        Assert.Equal(0, blob[0x2A]);
        Assert.Equal(0x1u, Le.U32(blob, 8));
        Assert.Equal(0.9f, Le.F32(blob, 0x2C));
        long dataOff = Le.I64(blob, 0x38), dataCnt = Le.I64(blob, 0x40);
        Assert.Equal(0x60L, dataOff);
        Assert.Equal((long)samples.Length * 2, dataCnt);
        Assert.Equal(0, Le.I64(blob, 0x48) % 16);
        Assert.Equal((long)blob.Length, Le.I64(blob, 16));
        Assert.Equal(samples.Select(s => (ushort)s).SelectMany(u => new[] { (byte)u, (byte)(u >> 8) }).ToArray(),
            blob.AsSpan((int)dataOff, (int)dataCnt).ToArray());

        byte[] ogg = MakeOgg(1, 44100, 123456);
        byte[] blob2 = BlobBuilders.RebuildAudio(template, ogg);
        Assert.Equal((byte)AudioClipEncoding.Vorbis, blob2[0x28]);
        Assert.Equal((byte)AudioClipLoadKind.DecompressOnLoad, blob2[0x29]);
        Assert.Equal(123456L, Le.I64(blob2, 0x18));
        Assert.Equal(1, Le.I32(blob2, 0x20));
        Assert.Equal(44100, Le.I32(blob2, 0x24));
        Assert.Equal(ogg, blob2.AsSpan((int)Le.I64(blob2, 0x38), (int)Le.I64(blob2, 0x40)).ToArray());
        Assert.Equal(0x58u, Le.U32(blob2, 12));
        Assert.Equal(0, Le.I64(blob2, 0x48) % 16);
    }

    [Fact]
    public void GpuTextureBlob_Rgba8Import_FlipsRowsAndPreservesFlags()
    {
        byte[] template = MakeGpuTemplate();
        Rgba8Image img = MakeImage(3, 2, alpha: true);
        byte[] blob = BlobBuilders.RebuildGpuTexture(template, img);
        Assert.Equal("FGTX", Le.Magic4(blob, 0));
        Assert.Equal((ushort)CookedKind.GpuTexture, Le.U16(blob, 6));
        Assert.Equal(0x90u, Le.U32(blob, 12));
        Assert.Equal((long)blob.Length, Le.I64(blob, 16));
        Assert.Equal(3, Le.I32(blob, 0x30));
        Assert.Equal(2, Le.I32(blob, 0x34));
        Assert.Equal(1, Le.I32(blob, 0x38));
        Assert.Equal((byte)GpuPixelFormat.Rgba8, blob[0x3C]);

        var h = System.Runtime.InteropServices.MemoryMarshal.Read<GpuTextureHeader>(blob);
        Assert.Equal(GpuSwizzle.Identity, h.SwizzleR);
        Assert.Equal(GpuSwizzle.Identity, h.SwizzleG);
        Assert.Equal(GpuSwizzle.Identity, h.SwizzleB);
        Assert.Equal(GpuSwizzle.Identity, h.SwizzleA);
        Assert.True((h.Flags & GpuTextureFlags.Srgb) != 0);
        Assert.True((h.Flags & GpuTextureFlags.HasAlpha) != 0);
        Assert.True((h.Flags & GpuTextureFlags.SingleChannel) == 0);
        Assert.Equal(0, h.Layers);

        Rgba8Image dec = DecodeGpu(blob);
        Assert.NotNull(dec);
        Assert.Equal(3, dec.Width);
        Assert.Equal(2, dec.Height);
        Assert.Equal(img.Pixels, dec.Pixels);

        // opaque image: HasAlpha cleared even when the template had it
        byte[] opaqueBlob = BlobBuilders.RebuildGpuTexture(template, MakeImage(2, 2, alpha: false));
        var oh = System.Runtime.InteropServices.MemoryMarshal.Read<GpuTextureHeader>(opaqueBlob);
        Assert.True((oh.Flags & GpuTextureFlags.HasAlpha) == 0);
    }

    [Fact]
    public void PngReader_DecodesPngWriterOutput()
    {
        Rgba8Image img = MakeImage(7, 5, alpha: true);
        string path = Path.Combine(Path.GetTempPath(), "ferrite-png-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            PngWriter.WriteRgba(path, img);
            Rgba8Image dec = PngReader.Decode(File.ReadAllBytes(path));
            Assert.Equal(img.Width, dec.Width);
            Assert.Equal(img.Height, dec.Height);
            Assert.Equal(img.Pixels, dec.Pixels);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    // ---------- real data ----------

    static ContentPack PackByName(FerriteStore store, string file)
        => store.Packs.FirstOrDefault(p => string.Equals(Path.GetFileName(p.Path), file, StringComparison.OrdinalIgnoreCase));

    static byte[] MutateBlob(byte[] old, int extra)
    {
        byte[] nb = new byte[old.Length + extra];
        Buffer.BlockCopy(old, 0, nb, 0, old.Length);
        for (int i = old.Length; i < nb.Length; i++) nb[i] = (byte)(0xA5 ^ (i & 0xFF));
        Le.P64(nb, 0x10, (ulong)nb.Length); // container size field, as ReplaceBlob normalizes it
        return nb;
    }

    [Fact]
    public void Real_ReplaceTextAndOwnTexture_MaterializedOverlayReloads()
    {
        if (!ClientAvailable) return;
        string overlay = TempOverlayDir();
        try
        {
            using var session = EditSession.Open(ContentRoot);
            var store = session.Store;
            ContentPack textPack = null, texPack = null;
            int textIdx = -1, texIdx = -1;
            foreach (var p in store.Packs)
            {
                for (int i = 0; i < p.EntryCount; i++)
                {
                    var e = p.Entries[i];
                    if (e.IsTombstone || e.BlobLength <= 0) continue;
                    if (textIdx < 0 && e.Kind == CookedKind.Text) { textPack = p; textIdx = i; }
                    if (texIdx < 0 && e.Kind == CookedKind.GpuTexture && e.BlobFile == PackFormat.OwnFile) { texPack = p; texIdx = i; }
                }
                if (textIdx >= 0 && texIdx >= 0) break;
            }
            Assert.True(textIdx >= 0, "no Text entry found");
            Assert.True(texIdx >= 0, "no own-file GpuTexture entry found");

            string textPackFile = EditSession.PackFileName(textPack);
            string texPackFile = EditSession.PackFileName(texPack);
            byte[] oldTextBlob = session.ReadBlob(textPack, textIdx);
            Assert.NotNull(oldTextBlob);

            string newText = "Ferrite overlay edit — 你好\nsecond line\n";
            byte[] newTextBytes = Encoding.UTF8.GetBytes(newText);
            session.ReplaceText(textPack, textIdx, newTextBytes);
            Assert.True(session.IsEntryEdited(textPack, textIdx));
            byte[] newTextBlob = session.ReadBlob(textPack, textIdx);
            Assert.Equal(newTextBytes, ExtractTextData(newTextBlob));
            var stText = session.GetEntry(textPack, textIdx);
            Assert.Equal(SHA256.HashData(newTextBlob), stText.BlobHash);
            Assert.Equal(newTextBlob.Length, stText.BlobLength);

            Rgba8Image img = MakeImage(12, 8, alpha: true);
            string pngPath = Path.Combine(Path.GetTempPath(), "ferrite-edit-" + Guid.NewGuid().ToString("N") + ".png");
            PngWriter.WriteRgba(pngPath, img);
            byte[] png = File.ReadAllBytes(pngPath);
            try { File.Delete(pngPath); } catch { }
            session.ReplaceTexture(texPack, texIdx, png, uncompressed: true);
            byte[] newTexBlob = session.ReadBlob(texPack, texIdx);
            var stTex = session.GetEntry(texPack, texIdx);
            Assert.Equal(SHA256.HashData(newTexBlob), stTex.BlobHash);
            Assert.Equal(newTexBlob.Length, stTex.BlobLength);
            Rgba8Image dec = DecodeGpu(newTexBlob);
            Assert.NotNull(dec);
            Assert.Equal(img.Width, dec.Width);
            Assert.Equal(img.Height, dec.Height);
            Assert.Equal(img.Pixels, dec.Pixels);

            // original store is untouched
            Assert.Equal(oldTextBlob, store.ReadBlob(textPack, textIdx));

            var summary = session.Materialize(overlay);
            Assert.True(summary.PacksWritten >= 1);
            Assert.True(summary.StoreFilesWritten >= 1);
            Assert.True(summary.FilesLinked > 0);
            Assert.Equal(0, summary.FilesCopied);

            using var over = FerriteStore.Open(overlay);
            var otp = PackByName(over, textPackFile);
            Assert.NotNull(otp);
            byte[] otb = over.ReadBlob(otp, textIdx);
            Assert.Equal(newTextBytes, ExtractTextData(otb));
            Assert.Equal(ContentHash.Of(otb), otp.Entries[textIdx].Blob);
            Assert.Equal(otb.Length, otp.Entries[textIdx].BlobLength);

            var otx = PackByName(over, texPackFile);
            Assert.NotNull(otx);
            byte[] oxb = over.ReadBlob(otx, texIdx);
            Assert.Equal(newTexBlob, oxb);
            Assert.Equal(ContentHash.Of(oxb), otx.Entries[texIdx].Blob);
            Rgba8Image odec = DecodeGpu(oxb);
            Assert.Equal(img.Pixels, odec.Pixels);

            string hex = Convert.ToHexString(SHA256.HashData(newTexBlob)).ToLowerInvariant();
            string blobPath = Path.Combine(overlay, "store", "blobs", hex[..2], hex);
            Assert.True(File.Exists(blobPath), "new content-addressed blob was not written");
            Assert.Equal(newTexBlob, File.ReadAllBytes(blobPath));
        }
        finally { DeleteTemp(overlay); }
    }

    static Dictionary<(CookedKind, uint, long), int> BucketCounts(FerriteStore store)
    {
        var counts = new Dictionary<(CookedKind, uint, long), int>();
        foreach (var p in store.Packs)
            foreach (var e in p.Entries)
                if (!e.IsTombstone && e.InBucket && e.BlobLength > 0)
                {
                    var k = (e.Kind, e.BlobFile, e.BlobOffset);
                    counts[k] = counts.GetValueOrDefault(k) + 1;
                }
        return counts;
    }

    static (ContentPack pack, int index) FindSharedBucketEntry(FerriteStore store, Dictionary<(CookedKind, uint, long), int> counts, (ContentPack, int, long)? exclude = null)
    {
        foreach (var p in store.Packs)
        {
            for (int i = 0; i < p.EntryCount; i++)
            {
                var e = p.Entries[i];
                if (e.IsTombstone || !e.InBucket || e.BlobLength <= 0) continue;
                if (counts.GetValueOrDefault((e.Kind, e.BlobFile, e.BlobOffset)) < 2) continue;
                if (exclude is { } ex && ex.Item1 == p && ex.Item2 == i) continue;
                return (p, i);
            }
        }
        return (null, -1);
    }

    static bool TryFindExclusiveMid(FerriteStore store, Dictionary<(CookedKind, uint, long), int> counts, string skipRel,
        out ContentPack pack, out int index, out FblkFile fblk, out FblkContainer container)
    {
        var packs = store.Packs.OrderBy(p => Path.GetFileName(p.Path).Equals("server.fpack", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
        var cache = new Dictionary<string, FblkFile>();
        foreach (var p in packs)
        {
            for (int i = 0; i < p.EntryCount; i++)
            {
                var e = p.Entries[i];
                if (e.IsTombstone || !e.InBucket || e.BlobLength <= 0) continue;
                if (counts.GetValueOrDefault((e.Kind, e.BlobFile, e.BlobOffset)) != 1) continue;
                string rel = BucketStore.RelativePath(e.Kind, e.BlobFile);
                if (rel == skipRel) continue;
                int listed = 0;
                foreach (var q in store.Packs) if (q.TryGetBucketStamp(e.Kind, e.BlobFile, out _, out _)) listed++;
                if (listed < 2) continue;
                if (!cache.TryGetValue(rel, out var f))
                {
                    string path = Path.Combine(store.StorePath, rel.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(path)) continue;
                    try { f = FblkFile.Load(path); } catch { continue; }
                    cache[rel] = f;
                }
                int ci = -1;
                for (int j = 0; j < f.Containers.Count; j++)
                    if (f.Containers[j].Offset == e.BlobOffset) { ci = j; break; }
                if (ci < 0 || ci >= f.Containers.Count - 1) continue;
                long oldEnd = f.Containers[ci].Offset + f.Containers[ci].Size;
                bool hasAfter = false;
                foreach (var q in store.Packs)
                {
                    foreach (var oe in q.Entries)
                    {
                        if (oe.IsTombstone || oe.Kind != e.Kind || !oe.InBucket || oe.BlobFile != e.BlobFile) continue;
                        if (oe.BlobOffset >= oldEnd && oe.BlobLength > 0) { hasAfter = true; break; }
                    }
                    if (hasAfter) break;
                }
                if (!hasAfter) continue;
                pack = p; index = i; fblk = f; container = f.Containers[ci];
                return true;
            }
        }
        pack = null; index = -1; fblk = null; container = default;
        return false;
    }

    static void VerifyBucketStamps(FerriteStore original, FerriteStore overlayStore, string overlayDir, CookedKind kind, uint bucket)
    {
        string rel = BucketStore.RelativePath(kind, bucket);
        string phys = Path.Combine(overlayDir, "store", rel.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(phys), $"overlay bucket file {rel} missing");
        byte[] fb = File.ReadAllBytes(phys);
        var fblk = FblkFile.Load(fb);
        Assert.True(fblk.HasFooter, $"{rel}: no FBKT footer");
        Assert.Empty(fblk.Anomalies);
        ulong fileHash = FerriteHash.FileHash(fb);
        Assert.Equal(fileHash, fblk.FileHash);
        foreach (var p in original.Packs)
        {
            if (!p.TryGetBucketStamp(kind, bucket, out _, out _)) continue;
            var op = PackByName(overlayStore, Path.GetFileName(p.Path));
            Assert.NotNull(op);
            Assert.True(op.TryGetBucketStamp(kind, bucket, out long len, out ulong stamp), $"{Path.GetFileName(p.Path)} has no table entry for {rel}");
            Assert.Equal((long)fb.Length, len);
            Assert.Equal(fileHash, stamp);
            Assert.True(BucketStore.IsStamped(phys, len, stamp));
        }
    }

    [Fact]
    public void Real_BucketSharedAppendAndExclusiveSplice_OffsetsAndCrossPackStampsStayConsistent()
    {
        if (!ClientAvailable) return;
        string overlay = TempOverlayDir();
        try
        {
            using var session = EditSession.Open(ContentRoot);
            var store = session.Store;
            var counts = BucketCounts(store);

            // --- shared container: appended before FBKT; other entries keep their bytes and offsets ---
            var (sp, si) = FindSharedBucketEntry(store, counts);
            Assert.True(si >= 0, "no shared bucket container found");
            var sstate = session.GetEntry(sp, si);
            string spFile = EditSession.PackFileName(sp);
            byte[] sOld = session.ReadBlob(sp, si);
            Assert.NotNull(sOld);
            string sharedRel = BucketStore.RelativePath(sstate.Kind, sstate.BlobFile);
            ContentPack op = null;
            int oi = -1;
            foreach (var p in store.Packs)
            {
                for (int i = 0; i < p.EntryCount; i++)
                {
                    if (p == sp && i == si) continue;
                    var e = p.Entries[i];
                    if (e.IsTombstone || !e.InBucket || e.BlobLength <= 0) continue;
                    if (e.Kind == sstate.Kind && e.BlobFile == sstate.BlobFile && e.BlobOffset == sstate.BlobOffset)
                    { op = p; oi = i; break; }
                }
                if (oi >= 0) break;
            }
            Assert.True(oi >= 0, "no second entry for the shared container");
            string opFile = EditSession.PackFileName(op);
            byte[] oOld = session.ReadBlob(op, oi);
            Assert.NotNull(oOld);

            byte[] sNew = MutateBlob(sOld, 29);
            session.ReplaceBlob(sp, si, sNew);
            Assert.Equal(sNew, session.ReadBlob(sp, si));
            Assert.Equal(oOld, session.ReadBlob(op, oi));
            Assert.True(session.GetEntry(sp, si).BlobOffset > sstate.BlobOffset, "shared container should be appended near the footer");
            Assert.Equal(sstate.BlobOffset, session.GetEntry(op, oi).BlobOffset);

            // --- exclusive container in the middle of a bucket shared by >=2 pack tables: in-place splice ---
            Assert.True(TryFindExclusiveMid(store, counts, sharedRel, out var xp, out int xi, out var xf, out var xc),
                "no exclusive mid-bucket container found");
            string xpFile = EditSession.PackFileName(xp);
            var xe = session.GetEntry(xp, xi);
            byte[] xOld = session.ReadBlob(xp, xi);
            Assert.NotNull(xOld);
            var snapshots = new List<(string pf, int idx, long off, byte[] blob)>();
            foreach (var p in store.Packs)
            {
                string pf = EditSession.PackFileName(p);
                for (int i = 0; i < p.EntryCount; i++)
                {
                    if (p == xp && i == xi) continue;
                    var e = p.Entries[i];
                    if (e.IsTombstone || e.Kind != xe.Kind || !e.InBucket || e.BlobFile != xe.BlobFile || e.BlobLength <= 0) continue;
                    if (snapshots.Count >= 200) break;
                    byte[] ob = session.ReadBlob(p, i);
                    if (ob != null) snapshots.Add((pf, i, e.BlobOffset, ob));
                }
            }
            Assert.NotEmpty(snapshots);

            long oldStart = xc.Offset, oldSize = xc.Size, oldEnd = oldStart + oldSize;
            byte[] xNew = MutateBlob(xOld, 41);
            long delta = xNew.Length - oldSize;
            session.ReplaceBlob(xp, xi, xNew);
            Assert.Equal(xNew, session.ReadBlob(xp, xi));
            var xAfter = session.GetEntry(xp, xi);
            Assert.Equal(oldStart, xAfter.BlobOffset);
            Assert.Equal(xNew.Length, xAfter.BlobLength);

            int shifted = 0;
            foreach (var (pf, idx, off, blob) in snapshots)
            {
                var p2 = store.Packs.First(q => string.Equals(Path.GetFileName(q.Path), pf, StringComparison.OrdinalIgnoreCase));
                Assert.Equal(blob, session.ReadBlob(p2, idx));
                long now = session.GetEntry(p2, idx).BlobOffset;
                if (off >= oldEnd) { Assert.Equal(off + delta, now); shifted++; }
                else Assert.Equal(off, now);
            }
            Assert.True(shifted > 0, "expected entries after the spliced container to shift");

            var summary = session.Materialize(overlay);
            Assert.True(summary.PacksWritten >= 1);

            using var over = FerriteStore.Open(overlay);
            var osp = PackByName(over, spFile);
            Assert.NotNull(osp);
            Assert.Equal(sNew, over.ReadBlob(osp, si));
            var oop = PackByName(over, opFile);
            Assert.NotNull(oop);
            Assert.Equal(oOld, over.ReadBlob(oop, oi));
            var oxp = PackByName(over, xpFile);
            Assert.NotNull(oxp);
            Assert.Equal(xNew, over.ReadBlob(oxp, xi));
            foreach (var (pf, idx, _, blob) in snapshots)
            {
                var op2 = PackByName(over, pf);
                Assert.NotNull(op2);
                Assert.Equal(blob, over.ReadBlob(op2, idx));
            }

            VerifyBucketStamps(store, over, overlay, sstate.Kind, sstate.BlobFile);
            VerifyBucketStamps(store, over, overlay, xe.Kind, xe.BlobFile);
        }
        finally { DeleteTemp(overlay); }
    }
}
