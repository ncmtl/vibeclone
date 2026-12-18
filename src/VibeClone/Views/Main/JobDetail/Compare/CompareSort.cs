using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>Columns of the preview grid that can be sorted by clicking their header.</summary>
public enum CompareSortColumn { Name, Size, Date }

/// <summary>Side of the preview grid: source (left) or destination (right).</summary>
public enum CompareSide { Left, Right }

/// <summary>
/// Order of the preview rows, chosen by clicking a column header. The tree is sorted folder by folder: each folder
/// keeps its files below it. Folders always come before files; a folder's size is the total of its files on that
/// side, its date the most recent one. Entries missing on the sorted side come last, whatever the direction.
/// Ties, and the name column, use a natural order ("facture-2" before "facture-10"), case ignored.
/// </summary>
public sealed record CompareSort(CompareSortColumn Column, CompareSide Side, bool Descending)
{
    public static CompareSort Default { get; } = new(CompareSortColumn.Name, CompareSide.Left, Descending: false);

    /// <summary>
    /// Sort after a click on a header: the current column is reversed; another column starts ascending for the name,
    /// descending for the size and the date (largest, most recent first). Names are the same on both sides, so
    /// clicking the other side's name column also reverses the order (and moves the indicator there).
    /// </summary>
    public CompareSort Click(CompareSortColumn column, CompareSide side) =>
        column == Column && (side == Side || column == CompareSortColumn.Name)
            ? new CompareSort(column, side, !Descending)
            : new CompareSort(column, side, Descending: column != CompareSortColumn.Name);

    /// <summary>Header text: its title, followed by ▲ / ▼ if the grid is sorted on it.</summary>
    public string HeaderText(string title, CompareSortColumn column, CompareSide side) =>
        column == Column && side == Side ? $"{title} {(Descending ? "▼" : "▲")}" : title;

    /// <summary>Sorts the entries and, recursively, the children of every folder (in place).</summary>
    public void Apply(List<CompareEntry> entries)
    {
        entries.Sort(Compare);
        foreach (var folder in entries.Where(e => e.IsFolder))
            Apply(folder.Children);
    }

    /// <summary>Order of two entries of the same folder.</summary>
    public int Compare(CompareEntry a, CompareEntry b)
    {
        if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;

        if (Column != CompareSortColumn.Name)
        {
            var keyA = Key(a);
            var keyB = Key(b);
            if ((keyA is null) != (keyB is null)) return keyA is null ? 1 : -1;
            if (keyA is not null)
            {
                var byKey = keyA.CompareTo(keyB);
                if (byKey != 0) return Descending ? -byKey : byKey;
            }
            return CompareNames(a, b);
        }
        return Descending ? -CompareNames(a, b) : CompareNames(a, b);
    }

    private static int CompareNames(CompareEntry a, CompareEntry b)
    {
        var byName = CultureInfo.CurrentUICulture.CompareInfo.Compare(a.Name, b.Name, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);
        return byName != 0 ? byName : string.CompareOrdinal(a.Name, b.Name);
    }

    /// <summary>Value sorted on: size or date on the sorted side (a folder's totals, see CompareTotals); null if absent.</summary>
    private IComparable? Key(CompareEntry entry) =>
        Column == CompareSortColumn.Size ? CompareTotals.Size(entry, Side) : CompareTotals.Date(entry, Side);
}
