using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using VibeClone.Localization;
using VibeClone.Rclone;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>Files kept by a click on one of the preview's counter cards.</summary>
public enum CompareActionFilter
{
    /// <summary>Copied to the destination (→).</summary>
    ToRight,
    /// <summary>Copied to the source (←).</summary>
    ToLeft,
    /// <summary>Deleted, on either side.</summary>
    Delete,
    /// <summary>Skipped for this run (conflicts included).</summary>
    Skip,
    /// <summary>Copied, either way: the "to transfer" card.</summary>
    Transfer,
}

/// <summary>
/// Which preview rows are shown: equal files hidden or not, the files of one counter card only, a search on the
/// name, and folded folders. A folder is kept when it holds a file kept by the first two.
/// The search ignores case and accents ("idee" finds "idées.md") and looks for the text anywhere in the name.
/// A matching entry is shown with its parent folders (to see where it is) and, for a folder, everything below it.
/// </summary>
public sealed record CompareFilter(bool HideEqual, string Search, CompareActionFilter? Action = null)
{
    private string Text => Search.Trim();

    public bool IsSearching => Text.Length > 0;

    /// <summary>Whether the name contains the searched text (always true when nothing is searched).</summary>
    public bool Matches(CompareEntry entry) =>
        !IsSearching || CultureInfo.CurrentUICulture.CompareInfo.IndexOf(entry.Name, Text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    /// <summary>Whether a file's action belongs to a counter card.</summary>
    public static bool IsIn(SyncAction action, CompareActionFilter filter) => filter switch
    {
        CompareActionFilter.ToRight => action == SyncAction.CopyToRight,
        CompareActionFilter.ToLeft => action == SyncAction.CopyToLeft,
        CompareActionFilter.Delete => action is SyncAction.DeleteLeft or SyncAction.DeleteRight,
        CompareActionFilter.Skip => action == SyncAction.Skip,
        _ => action is SyncAction.CopyToRight or SyncAction.CopyToLeft,
    };

    /// <summary>Whether the row is shown: kept by the filters and not inside a folded folder.</summary>
    public bool Shows(CompareEntry entry)
    {
        for (var parent = entry.Parent; parent is not null; parent = parent.Parent)
            if (!parent.IsExpanded) return false;
        return Keeps(entry);
    }

    /// <summary>Whether the filters keep the entry, folding aside.</summary>
    public bool Keeps(CompareEntry entry)
    {
        if (!PassesFiles(entry)) return false;
        if (!IsSearching || Matches(entry)) return true;
        for (var parent = entry.Parent; parent is not null; parent = parent.Parent)
            if (Matches(parent)) return true;
        return Descendants(entry).Any(d => Matches(d) && PassesFiles(d));
    }

    /// <summary>
    /// Rows shown, in display order: the tree walked depth first, keeping what <see cref="Shows"/> keeps. A folder
    /// that is not kept hides everything below it (nothing below can match when it does not), and a folded one its
    /// children; their subtrees are skipped, not walked.
    /// </summary>
    public List<CompareEntry> VisibleRows(IEnumerable<CompareEntry> roots)
    {
        var rows = new List<CompareEntry>();
        void Walk(IEnumerable<CompareEntry> entries)
        {
            foreach (var entry in entries)
            {
                if (!Keeps(entry)) continue;
                rows.Add(entry);
                if (entry.IsFolder && entry.IsExpanded) Walk(entry.Children);
            }
        }
        Walk(roots);
        return rows;
    }

    /// <summary>Folders to unfold so the results of a search or a card can be seen: those holding one.</summary>
    public IEnumerable<CompareEntry> FoldersToExpand(IEnumerable<CompareEntry> roots)
    {
        if (!IsSearching && Action is null) return [];
        return roots.SelectMany(r => Descendants(r).Prepend(r))
            .Where(f => f.IsFolder && Descendants(f).Any(d => Matches(d) && PassesFiles(d)));
    }

    /// <summary>Text shown instead of the grid when the filters leave no row.</summary>
    public string EmptyMessage
    {
        get
        {
            // Without a search, then with one
            var (all, named) = Action switch
            {
                CompareActionFilter.ToRight => (Strings.Filter_NoneToDestination, Strings.Filter_NoNameToDestination),
                CompareActionFilter.ToLeft => (Strings.Filter_NoneToSource, Strings.Filter_NoNameToSource),
                CompareActionFilter.Delete => (Strings.Filter_NoneToDelete, Strings.Filter_NoNameToDelete),
                CompareActionFilter.Skip => (Strings.Filter_NoneSkipped, Strings.Filter_NoNameSkipped),
                CompareActionFilter.Transfer => (Strings.Filter_NoneToTransfer, Strings.Filter_NoNameToTransfer),
                _ => (Strings.Filter_NoDifference, HideEqual ? Strings.Filter_NoNameModified : Strings.Filter_NoName),
            };
            return IsSearching ? string.Format(named, Text) : all;
        }
    }

    /// <summary>
    /// Whether the entry is, or holds, a file kept by the equal-files and card filters (an empty folder counts as a
    /// file, see <see cref="CompareEntry.IsLeaf"/>).
    /// </summary>
    private bool PassesFiles(CompareEntry entry) =>
        (!HideEqual && Action is null)
        || entry.Files().Any(f => (!HideEqual || f.State != CompareState.Equal)
            // A card lists what is left to do, like its counter: not the files a run processed
            && (Action is not { } action || (IsIn(f.Action, action) && f.Done is null)));

    private static IEnumerable<CompareEntry> Descendants(CompareEntry entry) =>
        entry.Children.SelectMany(c => Descendants(c).Prepend(c));
}
