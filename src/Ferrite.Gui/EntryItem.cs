using System.ComponentModel;
using Ferrite.Content;
using Ferrite.Content.Format;
using Ferrite.Export;

namespace Ferrite.Gui;

/// <summary>One pack entry row in the browser list.</summary>
public sealed class EntryItem : INotifyPropertyChanged
{
    public ContentPack Pack { get; }
    public int Index { get; }
    public string PackName { get; }
    public string EntryPath { get; }
    public CookedKind Kind { get; }
    public long BlobLength { get; private set; }
    public uint BlobFile { get; }
    public string KindName => Kind.ToString();
    public string SizeName => ContentExporter.Size(BlobLength);
    public string SourceName => BlobFile == PackFormat.ThisPack ? "embedded" : BlobFile == PackFormat.OwnFile ? "blobs" : $"bucket {BlobFile}";

    bool _edited;
    public bool Edited
    {
        get => _edited;
        set
        {
            if (_edited == value) return;
            _edited = value;
            OnPropertyChanged(nameof(Edited));
            OnPropertyChanged(nameof(EditedName));
        }
    }
    public string EditedName => _edited ? "edited" : "";

    public void UpdateState(bool edited, long blobLength)
    {
        Edited = edited;
        if (BlobLength == blobLength) return;
        BlobLength = blobLength;
        OnPropertyChanged(nameof(BlobLength));
        OnPropertyChanged(nameof(SizeName));
    }

    public EntryItem(ContentPack pack, int index, string path, CookedKind kind, long blobLength, uint blobFile, bool edited)
    {
        Pack = pack;
        Index = index;
        PackName = System.IO.Path.GetFileName(pack.Path);
        EntryPath = path ?? "";
        Kind = kind;
        BlobLength = blobLength;
        BlobFile = blobFile;
        _edited = edited;
    }

    public event PropertyChangedEventHandler PropertyChanged;
    void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
