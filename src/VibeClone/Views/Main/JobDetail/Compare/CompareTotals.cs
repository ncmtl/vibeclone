using System;
using System.Collections.Generic;
using System.Linq;
using VibeClone.Localization;
using VibeClone.Rclone;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>Values of the preview's counter cards (see <see cref="CompareTotals.Counters"/>).</summary>
public sealed record CompareCounters(int ToRight, int ToLeft, int Delete, int Skip, long TransferSize);

/// <summary>
/// Totals of a preview entry, shown on folder rows and used to sort them: size and most recent date on each side,
/// number of files that differ, size to transfer. For a file, its own values. Filters (search, hidden equal files,
/// counter cards) do not change them: they describe the whole folder.
/// </summary>
public static class CompareTotals
{
    /// <summary>Size on that side: the file's, or the total of the folder's files present there; null if none is.</summary>
    public static long? Size(CompareEntry entry, CompareSide side)
    {
        var sizes = entry.Files().Select(f => side == CompareSide.Left ? f.LeftSize : f.RightSize).OfType<long>().ToList();
        return sizes.Count == 0 ? null : sizes.Sum();
    }

    /// <summary>Date on that side: the file's, or the most recent of the folder's files; null if none is there.</summary>
    public static DateTime? Date(CompareEntry entry, CompareSide side) =>
        entry.Files().Select(f => side == CompareSide.Left ? f.LeftDate : f.RightDate).Max();

    /// <summary>Number of files that differ between the two sides (those a run processed are equal now).</summary>
    public static int Changes(CompareEntry entry) => entry.Files().Count(f => f.State != CompareState.Equal && f.Done is null);

    /// <summary>
    /// Bytes the chosen actions still copy, either way (what the "to transfer" card counts): files a run processed
    /// no longer count.
    /// </summary>
    public static long TransferSize(CompareEntry entry) => TransferSize(entry.Files());

    /// <summary>
    /// Counter cards of the whole comparison: files whose chosen action copies to each side, deletes or skips, and
    /// bytes to transfer. Files a run processed no longer count: the cards say what is left to do.
    /// </summary>
    public static CompareCounters Counters(IEnumerable<CompareEntry> roots)
    {
        var files = roots.SelectMany(r => r.Files()).Where(f => f.Done is null).ToList();
        return new CompareCounters(
            ToRight: files.Count(f => f.Action == SyncAction.CopyToRight),
            ToLeft: files.Count(f => f.Action == SyncAction.CopyToLeft),
            Delete: files.Count(f => f.Action is SyncAction.DeleteLeft or SyncAction.DeleteRight),
            Skip: files.Count(f => f.Action == SyncAction.Skip),
            TransferSize: TransferSize(files));
    }

    private static long TransferSize(IEnumerable<CompareEntry> files) => files.Where(f => f.Done is null).Sum(f => f.Action switch
    {
        SyncAction.CopyToRight => f.LeftSize ?? 0,
        SyncAction.CopyToLeft => f.RightSize ?? 0,
        _ => 0,
    });

    /// <summary>Tooltip of a folder's changes badge: "3 different files · 499 KB to transfer".</summary>
    public static string ChangesTip(CompareEntry folder)
    {
        var changes = Changes(folder);
        var files = Plural.Format(changes, Strings.Preview_ChangesOne, Strings.Preview_ChangesMany);
        var transfer = TransferSize(folder);
        return $"{files} · {(transfer == 0 ? Strings.Preview_NothingToTransfer : string.Format(Strings.Preview_SizeToTransfer, CompareFormat.Size(transfer)))}";
    }
}
