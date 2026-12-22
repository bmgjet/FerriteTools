using System.Collections;
using System.ComponentModel;
using Ferrite.Content.Format;

namespace Ferrite.Gui;

/// <summary>Orders the entry list by one of its columns (the name of the <see cref="EntryItem"/> property the column shows).
/// Equal rows go by path, then by their place in the pack, in both directions.</summary>
public sealed class EntryComparer : IComparer
{
    readonly Comparison<EntryItem> _column;
    readonly int _sign;

    public EntryComparer(string property, ListSortDirection direction)
    {
        _column = property switch
        {
            nameof(EntryItem.PackName) => (a, b) => string.Compare(a.PackName, b.PackName, StringComparison.OrdinalIgnoreCase),
            nameof(EntryItem.EntryPath) => ComparePath,
            nameof(EntryItem.KindName) => (a, b) => string.CompareOrdinal(a.KindName, b.KindName),
            nameof(EntryItem.SizeName) => (a, b) => a.BlobLength.CompareTo(b.BlobLength),
            nameof(EntryItem.SourceName) => CompareSource,
            nameof(EntryItem.EditedName) => (a, b) => a.Edited.CompareTo(b.Edited),
            _ => throw new ArgumentException($"No order for column {property}", nameof(property)),
        };
        _sign = direction == ListSortDirection.Descending ? -1 : 1;
    }

    /// <summary>The direction of a column's first click: largest and edited entries first, names from A.</summary>
    public static ListSortDirection FirstDirection(string property) =>
        property is nameof(EntryItem.SizeName) or nameof(EntryItem.EditedName) ? ListSortDirection.Descending : ListSortDirection.Ascending;

    public int Compare(object x, object y)
    {
        if (ReferenceEquals(x, y)) return 0;
        var a = (EntryItem)x;
        var b = (EntryItem)y;
        int c = _column(a, b);
        if (c != 0) return c < 0 ? -_sign : _sign;
        c = ComparePath(a, b);
        if (c == 0) c = string.Compare(a.PackName, b.PackName, StringComparison.OrdinalIgnoreCase);
        return c != 0 ? c : a.Index.CompareTo(b.Index);
    }

    static int ComparePath(EntryItem a, EntryItem b) => string.Compare(a.EntryPath, b.EntryPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>"blobs", then the buckets by number, then "embedded".</summary>
    static int CompareSource(EntryItem a, EntryItem b) => SourceOrder(a.BlobFile).CompareTo(SourceOrder(b.BlobFile));

    static long SourceOrder(uint file) => file == PackFormat.OwnFile ? -1 : file;
}
