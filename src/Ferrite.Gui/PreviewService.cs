using System.IO;
using Ferrite.Content;
using Ferrite.Content.Format;
using Ferrite.Export;
using PngWriter = Ferrite.Export.PngWriter;
using Rgba8Image = Ferrite.Export.Rgba8Image;
using TextureDecoder = Ferrite.Export.TextureDecoder;

namespace Ferrite.Gui;

/// <summary>Thin wrapper around Ferrite.Export for previews/exports of staged (edited) blobs.</summary>
public sealed class PreviewService : IDisposable
{
    readonly ContentExporter _exporter;
    readonly string _tempRoot;
    int _seq;

    public PreviewService(FerriteStore store)
    {
        _exporter = new ContentExporter(store);
        _tempRoot = Path.Combine(Path.GetTempPath(), "FerriteGui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public string Describe(CookedKind kind, AssetId id, long blobLength, byte[] blob)
        => _exporter.DescribeBlob(kind, id, blobLength, blob);

    public unsafe Rgba8Image DecodeImage(CookedKind kind, byte[] blob, int maxSize)
    {
        if (blob == null) return null;
        Rgba8Image img;
        fixed (byte* p = blob)
        {
            img = kind == CookedKind.GpuTexture
                ? TextureDecoder.DecodeGpuTexture(p, blob.Length, maxSize)
                : TextureDecoder.DecodeTexture(p, blob.Length);
        }
        if (img == null) return null;
        if (kind == CookedKind.Texture && maxSize > 0 && Math.Max(img.Width, img.Height) > maxSize)
            img = TextureDecoder.Downscale(img, maxSize);
        return img;
    }

    public byte[] RenderPng(CookedKind kind, byte[] blob, int maxSize)
    {
        var img = DecodeImage(kind, blob, maxSize);
        return img == null ? null : PngWriter.EncodeRgba(img);
    }

    public List<string> ExportBlob(CookedKind kind, AssetId id, string path, byte[] blob, string outDir)
        => _exporter.ExportBlob(kind, id, path, blob, outDir);

    public List<string> ExportBlobToTemp(CookedKind kind, AssetId id, string path, byte[] blob)
    {
        string dir = Path.Combine(_tempRoot, "preview-" + (++_seq));
        Directory.CreateDirectory(dir);
        return _exporter.ExportBlob(kind, id, path, blob, dir);
    }

    public void Dispose()
    {
        try { _exporter.Dispose(); } catch { }
        try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); } catch { }
    }
}
