using System;
using System.Collections.Generic;
using System.Linq;

namespace VibeClone.Rclone;

/// <summary>Operation performed on a file during a run.</summary>
public enum SyncAction { None, CopyToRight, CopyToLeft, DeleteLeft, DeleteRight, Skip }

/// <summary>
/// A file processed by a run (reported as the run goes, see <see cref="RunProgress.Files"/>). A path ending with "/" is
/// a folder: an empty one (<see cref="SyncActions.EmptyFolders"/>) or one the run's deletions empty
/// (<see cref="SyncActions.EmptiedFolders"/>). With a copy it is created on that side; with
/// <see cref="SyncAction.DeleteRight"/> / <see cref="SyncAction.DeleteLeft"/>, removed from that side once the files are
/// processed, with its empty subfolders, if nothing is left in it.
/// </summary>
public sealed record FileTransfer(string Path, SyncAction Action)
{
    /// <summary>A folder, not a file.</summary>
    public bool IsFolder => Path.EndsWith('/');

    /// <summary>The folder <paramref name="path"/> ("Photos/2020", with or without the final "/") to create on a side or remove from it.</summary>
    public static FileTransfer Folder(string path, SyncAction action) => new(path.TrimEnd('/') + "/", action);
}

/// <summary>What rclone does with each file of a comparison, depending on the job's mode.</summary>
public static class SyncActions
{
    /// <summary>Default action for the job's rclone mode.</summary>
    public static SyncAction Default(CompareState state, SyncMode mode) => (state, mode) switch
    {
        (CompareState.Equal, _) => SyncAction.None,
        (CompareState.Conflict, SyncMode.Bisync) => SyncAction.Skip,
        (CompareState.RightOnly, SyncMode.Copy) => SyncAction.Skip,
        (CompareState.RightOnly, SyncMode.Sync) => SyncAction.DeleteRight,
        (CompareState.RightOnly, SyncMode.Bisync) => SyncAction.CopyToLeft,
        (CompareState.RightNewer, SyncMode.Bisync) => SyncAction.CopyToLeft,
        _ => SyncAction.CopyToRight,
    };

    /// <summary>
    /// Default action, knowing the sides where the file changed since the last run of rclone bisync
    /// (<see cref="CompareItem.Changed"/>), as rclone bisync decides: a change on one side goes to the other, a deletion
    /// included; a change on both sides is a conflict (skipped here: rclone keeps both versions, renamed), unless one of
    /// them is a deletion: the modified file is copied back; nothing changed: nothing done. Without its listings (first
    /// run, "--resync"), the dates decide (<see cref="Default(CompareState, SyncMode)"/>).
    /// </summary>
    public static SyncAction Default(CompareState state, SyncMode mode, ChangedSides? changed) =>
        mode != SyncMode.Bisync || state == CompareState.Equal ? Default(state, mode) : changed switch
        {
            ChangedSides.Left => state == CompareState.RightOnly ? SyncAction.DeleteRight : SyncAction.CopyToRight,
            ChangedSides.Right => state == CompareState.LeftOnly ? SyncAction.DeleteLeft : SyncAction.CopyToLeft,
            ChangedSides.Both => state switch
            {
                CompareState.LeftOnly => SyncAction.CopyToRight,
                CompareState.RightOnly => SyncAction.CopyToLeft,
                _ => SyncAction.Skip,
            },
            ChangedSides.None => SyncAction.Skip,
            _ => Default(state, mode),
        };

    /// <summary>Default action of a file of a comparison (<see cref="Default(CompareState, SyncMode, ChangedSides?)"/>).</summary>
    public static SyncAction Default(CompareItem item, SyncMode mode) => Default(item.State, mode, item.Changed);

    /// <summary>
    /// Actions that can be chosen for a file, depending on which side it exists on: none for an equal file; otherwise
    /// a copy from each side it is on, its deletion if it is on one side only, or skip.
    /// </summary>
    public static IReadOnlyList<SyncAction> Allowed(CompareState state, bool onLeft, bool onRight)
    {
        if (state == CompareState.Equal) return [SyncAction.None];
        var actions = new List<SyncAction>();
        if (onLeft) actions.Add(SyncAction.CopyToRight);
        if (onRight) actions.Add(SyncAction.CopyToLeft);
        if (onLeft && !onRight) actions.Add(SyncAction.DeleteLeft);
        if (onRight && !onLeft) actions.Add(SyncAction.DeleteRight);
        actions.Add(SyncAction.Skip);
        return actions;
    }

    /// <summary>
    /// Action that makes the destination identical to the source (<paramref name="toRight"/>), or the source identical
    /// to the destination: copy the file if it is on the side copied from, otherwise delete it from the other side.
    /// None for an equal file.
    /// </summary>
    public static SyncAction Mirror(CompareState state, bool onLeft, bool onRight, bool toRight)
    {
        if (state == CompareState.Equal) return SyncAction.None;
        if (toRight) return onLeft ? SyncAction.CopyToRight : SyncAction.DeleteRight;
        return onRight ? SyncAction.CopyToLeft : SyncAction.DeleteLeft;
    }

    /// <summary>True for the actions that change something (copy or delete).</summary>
    public static bool Changes(SyncAction action) => action is not (SyncAction.None or SyncAction.Skip);

    /// <summary>
    /// What a run of the job does, in the comparison's order: the files and the empty folders (see
    /// <see cref="EmptyFolders"/>: created, or removed, like a file) with the default actions of the mode, copies and
    /// deletions as they come (deletions during the run, like rclone's --delete-during), then the folders the
    /// deletions leave empty (<see cref="EmptiedFolders"/>).
    /// </summary>
    public static List<FileTransfer> Plan(IEnumerable<CompareItem> items, SyncMode mode)
    {
        var list = items.ToList();
        var empty = EmptyFolders(list);
        // The other folders have no action of their own: what happens to them follows from what they hold
        var leaves = list.Where(i => !i.IsFolder || empty.Contains(i.Path))
            .Select(i => (i.Path, i.OnLeft, i.OnRight, Action: Default(i, mode))).ToList();
        return [.. ToProcess(leaves.Select(f => new FileTransfer(f.Path, f.Action))).Concat(EmptiedFolders(leaves)).Distinct()];
    }

    /// <summary>
    /// The empty folders of a comparison: those holding nothing at all, on either side (no file, no other folder).
    /// They get an action of their own, like a file: created on the other side, or removed (<see cref="FileTransfer.Folder"/>).
    /// </summary>
    public static HashSet<string> EmptyFolders(IEnumerable<CompareItem> items)
    {
        var list = items.ToList();
        // Every folder something is in ("a/b.txt" and "a/b/": "a")
        var holding = list.SelectMany(i => Folders(i.Path.TrimEnd('/'))).ToHashSet(StringComparer.Ordinal);
        return list.Where(i => i.IsFolder && !holding.Contains(i.Path.TrimEnd('/'))).Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Folders the deletions of a plan leave empty, to remove after them (<see cref="FileTransfer.Folder"/>): on each
    /// side, the folders of the deleted files where no file is left once every action is done (a file kept, or copied
    /// there); only the highest of them (its empty subfolders go with it), sorted. A file's action counts even once
    /// done, so the folders of a stopped run are still in the plan of the files it left.
    /// </summary>
    /// <param name="files">Every file of the comparison (equal and skipped ones included), the sides it is on and its action.</param>
    public static List<FileTransfer> EmptiedFolders(IEnumerable<(string Path, bool OnLeft, bool OnRight, SyncAction Action)> files)
    {
        var list = files.ToList();
        return
        [
            .. Emptied(list, SyncAction.DeleteRight, f => (f.OnRight && f.Action != SyncAction.DeleteRight) || f.Action == SyncAction.CopyToRight),
            .. Emptied(list, SyncAction.DeleteLeft, f => (f.OnLeft && f.Action != SyncAction.DeleteLeft) || f.Action == SyncAction.CopyToLeft),
        ];
    }

    private static IEnumerable<FileTransfer> Emptied(List<(string Path, bool OnLeft, bool OnRight, SyncAction Action)> files,
        SyncAction deletion, Func<(string Path, bool OnLeft, bool OnRight, SyncAction Action), bool> keptThere)
    {
        var kept = files.Where(keptThere).SelectMany(f => Folders(f.Path)).ToHashSet(StringComparer.Ordinal);
        var emptied = files.Where(f => f.Action == deletion).SelectMany(f => Folders(f.Path))
            .Where(folder => !kept.Contains(folder)).ToHashSet(StringComparer.Ordinal);
        return emptied.Where(folder => !emptied.Contains(Parent(folder)))
            .Order(StringComparer.Ordinal)
            .Select(folder => FileTransfer.Folder(folder, deletion));
    }

    // The folders a path is in, from its parent up ("a/b/c.txt": "a/b", "a"); none at the root.
    private static IEnumerable<string> Folders(string path)
    {
        for (var slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/', slash - 1))
            yield return path[..slash];
    }

    private static string Parent(string folder) => folder.LastIndexOf('/') is var slash and > 0 ? folder[..slash] : "";

    /// <summary>
    /// The files of a plan a run processes, in the given order (copies and deletions mixed: deletions are done during
    /// the run); files with nothing to do (none, skip) left out.
    /// </summary>
    public static List<FileTransfer> ToProcess(IEnumerable<FileTransfer> transfers) => [.. transfers.Where(t => Changes(t.Action))];

    /// <summary>Bytes an action transfers: the size of the copied side, 0 for a deletion or no change.</summary>
    public static long Bytes(CompareItem item, SyncAction action) => action switch
    {
        SyncAction.CopyToRight => item.LeftSize ?? 0,
        SyncAction.CopyToLeft => item.RightSize ?? 0,
        _ => 0,
    };

    /// <summary>
    /// The file once the action is done: identical on both sides after a copy, gone after a deletion (null),
    /// unchanged otherwise. A folder: on both sides once created, gone from that side once removed.
    /// </summary>
    public static CompareItem? After(CompareItem item, SyncAction action) => item.IsFolder ? FolderAfter(item, action) : action switch
    {
        SyncAction.CopyToRight when item.LeftSize is not null =>
            item with { State = CompareState.Equal, RightSize = item.LeftSize, RightDate = item.LeftDate },
        SyncAction.CopyToLeft when item.RightSize is not null =>
            item with { State = CompareState.Equal, LeftSize = item.RightSize, LeftDate = item.RightDate },
        SyncAction.DeleteRight when item.LeftSize is null => null,
        SyncAction.DeleteLeft when item.RightSize is null => null,
        SyncAction.DeleteRight => item with { State = CompareState.LeftOnly, RightSize = null, RightDate = null },
        SyncAction.DeleteLeft => item with { State = CompareState.RightOnly, LeftSize = null, LeftDate = null },
        _ => item,
    };

    private static CompareItem? FolderAfter(CompareItem folder, SyncAction action) => action switch
    {
        SyncAction.CopyToRight or SyncAction.CopyToLeft => CompareItem.Folder(folder.Path, onLeft: true, onRight: true),
        SyncAction.DeleteRight => folder.OnLeft ? CompareItem.Folder(folder.Path, onLeft: true, onRight: false) : null,
        SyncAction.DeleteLeft => folder.OnRight ? CompareItem.Folder(folder.Path, onLeft: false, onRight: true) : null,
        _ => folder,
    };

    /// <summary>rclone's log message for a processed file ("Copied (new)", "Copied (replaced existing)", "Deleted"), or folder ("Made directory", "Removing directory").</summary>
    public static string LogMessage(CompareItem item, SyncAction action) => action switch
    {
        SyncAction.CopyToRight or SyncAction.CopyToLeft when item.IsFolder => "Made directory",
        _ when item.IsFolder => "Removing directory",
        SyncAction.CopyToRight => item.RightSize is null ? "Copied (new)" : "Copied (replaced existing)",
        SyncAction.CopyToLeft => item.LeftSize is null ? "Copied (new)" : "Copied (replaced existing)",
        _ => "Deleted",
    };
}
