using System;
using System.Collections.Generic;
using System.Linq;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>The 3 action buttons of a preview row: make the source like the destination, do nothing, make the destination like the source.</summary>
public enum ActionDirection { ToLeft, Skip, ToRight }

/// <summary>A row of the preview: a file or a folder, with its state on each side.</summary>
public class CompareEntry
{
    public string Name { get; set; } = "";
    public bool IsFolder { get; set; }
    public CompareEntry? Parent { get; set; }
    public List<CompareEntry> Children { get; } = new();
    public int Depth => Parent is null ? 0 : Parent.Depth + 1;

    /// <summary>Path below the source / destination root, folders separated by "/" ("Factures/2026/facture.pdf").</summary>
    public string RelativePath => Parent is null ? Name : $"{Parent.RelativePath}/{Name}";

    /// <summary>Path in a run's plan (<see cref="FileTransfer"/>): <see cref="RelativePath"/>, with a final "/" for a folder.</summary>
    public string PlanPath => IsFolder ? RelativePath + "/" : RelativePath;

    /// <summary>
    /// A file, or an empty folder (holding nothing on either side): what gets an action of its own and goes into a
    /// run's plan. A folder that holds something takes the actions of what it holds.
    /// </summary>
    public bool IsLeaf => !IsFolder || Children.Count == 0;
    public bool IsExpanded { get; set; } = true;

    public long? LeftSize { get; set; }
    public DateTime? LeftDate { get; set; }
    public long? RightSize { get; set; }
    public DateTime? RightDate { get; set; }

    public CompareState State { get; set; }

    /// <summary>Bidirectional mode: the sides where the file changed since the last run (<see cref="CompareItem.Changed"/>).</summary>
    public ChangedSides? Changed { get; set; }
    public SyncAction DefaultAction { get; set; }
    public SyncAction Action { get; set; }

    /// <summary>Folder the comparison listed in the source (<see cref="CompareItem.Folder"/>), even empty.</summary>
    public bool ListedOnLeft { get; set; }

    /// <summary>Folder the comparison listed in the destination, even empty.</summary>
    public bool ListedOnRight { get; set; }

    public bool OnLeft => IsFolder ? FolderOn(CompareSide.Left) : LeftSize.HasValue;
    public bool OnRight => IsFolder ? FolderOn(CompareSide.Right) : RightSize.HasValue;

    /// <summary>
    /// A folder exists on a side when something it holds is there, or when the comparison listed it there (an empty
    /// folder), unless a run deleted files from it on that side: the run removes the folders its deletions empty.
    /// </summary>
    private bool FolderOn(CompareSide side)
    {
        var left = side == CompareSide.Left;
        if (Children.Any(c => left ? c.OnLeft : c.OnRight)) return true;
        var deletion = left ? SyncAction.DeleteLeft : SyncAction.DeleteRight;
        return (left ? ListedOnLeft : ListedOnRight) && !Files().Any(f => f.Done == deletion);
    }
    public bool IsOverridden => IsLeaf && Action != DefaultAction;

    /// <summary>What a run did to this file, once rclone reported it (null: not processed yet).</summary>
    public SyncAction? Done { get; set; }

    /// <summary>
    /// Records what a run did to the file and puts its sides as the run left them: after a copy, the other side has
    /// the copied size and date; after a deletion, that side is empty (see <see cref="IsDeletedFrom"/>). An empty
    /// folder is then on both sides after a copy (created), no longer on that side after a deletion.
    /// </summary>
    public void MarkDone(SyncAction action)
    {
        Done = action;
        if (IsFolder)
        {
            switch (action)
            {
                case SyncAction.CopyToRight or SyncAction.CopyToLeft:
                    ListedOnLeft = ListedOnRight = true;
                    break;
                case SyncAction.DeleteRight:
                    ListedOnRight = false;
                    break;
                case SyncAction.DeleteLeft:
                    ListedOnLeft = false;
                    break;
            }
            return;
        }
        switch (action)
        {
            case SyncAction.CopyToRight when LeftSize is not null:
                (RightSize, RightDate) = (LeftSize, LeftDate);
                break;
            case SyncAction.CopyToLeft when RightSize is not null:
                (LeftSize, LeftDate) = (RightSize, RightDate);
                break;
            case SyncAction.DeleteRight:
                (RightSize, RightDate) = (null, null);
                break;
            case SyncAction.DeleteLeft:
                (LeftSize, LeftDate) = (null, null);
                break;
        }
    }

    /// <summary>
    /// Deleted from that side by a run: the file, or the folder once nothing is left of it there (some of its files
    /// deleted from that side, none still present).
    /// </summary>
    public bool IsDeletedFrom(CompareSide side)
    {
        var deletion = side == CompareSide.Left ? SyncAction.DeleteLeft : SyncAction.DeleteRight;
        if (!IsFolder) return Done == deletion;
        var present = side == CompareSide.Left ? OnLeft : OnRight;
        return !present && Files().Any(f => f.Done == deletion);
    }

    /// <summary>
    /// File processed by a run (equal on both sides now); folder made equal by a run: some of its files were processed
    /// and all the others were equal already (a skipped file, still different, keeps it from being done).
    /// </summary>
    public bool IsDone => IsFolder
        ? Files().Any(f => f.Done is not null) && Files().All(f => f.Done is not null || f.State == CompareState.Equal)
        : Done is not null;

    /// <summary>
    /// All files under this entry, or the entry itself if it is a file; the empty folders count as files
    /// (<see cref="IsLeaf"/>): they have actions of their own.
    /// </summary>
    public IEnumerable<CompareEntry> Files()
    {
        if (IsLeaf) { yield return this; yield break; }
        foreach (var child in Children)
            foreach (var f in child.Files())
                yield return f;
    }

    /// <summary>Whether the file can be given this action (see <see cref="SyncActions.Allowed"/>).</summary>
    public bool Allows(SyncAction action) => SyncActions.Allowed(State, OnLeft, OnRight).Contains(action);

    /// <summary>Action chosen by one of the 3 buttons for this file (see <see cref="SyncActions.Mirror"/>).</summary>
    public SyncAction ActionFor(ActionDirection direction) => direction switch
    {
        ActionDirection.ToLeft => SyncActions.Mirror(State, OnLeft, OnRight, toRight: false),
        ActionDirection.ToRight => SyncActions.Mirror(State, OnLeft, OnRight, toRight: true),
        _ => State == CompareState.Equal ? SyncAction.None : SyncAction.Skip,
    };

    /// <summary>Button that matches the current action of a file.</summary>
    public ActionDirection Direction => Action switch
    {
        SyncAction.CopyToLeft or SyncAction.DeleteLeft => ActionDirection.ToLeft,
        SyncAction.CopyToRight or SyncAction.DeleteRight => ActionDirection.ToRight,
        _ => ActionDirection.Skip,
    };

    /// <summary>
    /// Button that matches the actions of a folder: the direction shared by all its changed files, or null if they
    /// differ or nothing changes. Files a run processed are equal now: only the others count.
    /// </summary>
    public ActionDirection? FolderDirection
    {
        get
        {
            var directions = Files().Where(f => f.State != CompareState.Equal && f.Done is null).Select(f => f.Direction).Distinct().ToList();
            return directions.Count == 1 ? directions[0] : null;
        }
    }
}
