using System;
using System.Collections.Generic;
using System.Linq;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli;

/// <summary>
/// The comparison of a job's source (left) and destination (right) from their listings, with rclone's rules for
/// telling whether two files are the same.
/// </summary>
public static class RcloneComparison
{
    /// <summary>
    /// One item per path found on either side, sorted by path. A file on both sides is equal when its content counts
    /// as the same for <paramref name="mode"/>: size and date (within <paramref name="modifyWindow"/>), hash (when both
    /// sides have one, otherwise size), or size alone. Otherwise the side with the later date is newer; a conflict
    /// when the dates do not tell (same date, or no dates: <paramref name="modifyWindow"/> null). Paths are matched
    /// exactly (case included), like rclone. With <paramref name="folders"/>, one item per folder listed on either side
    /// too (<see cref="CompareItem.Folder"/>, sorted before what it holds); otherwise the folders listed are left out.
    /// </summary>
    public static List<CompareItem> Compare(IReadOnlyList<ListedFile> left, IReadOnlyList<ListedFile> right, CompareMode mode,
        TimeSpan? modifyWindow, bool folders = true)
    {
        var items = CompareFiles(left.Where(f => !f.IsDir), right.Where(f => !f.IsDir), mode, modifyWindow);
        if (folders)
        {
            var leftFolders = left.Where(f => f.IsDir).Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
            var rightFolders = right.Where(f => f.IsDir).Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
            items.AddRange(leftFolders.Union(rightFolders)
                .Select(path => CompareItem.Folder(path, leftFolders.Contains(path), rightFolders.Contains(path))));
        }
        // "a/" before "a/b.txt": a folder comes before what it holds
        items.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return items;
    }

    private static List<CompareItem> CompareFiles(IEnumerable<ListedFile> left, IEnumerable<ListedFile> right, CompareMode mode,
        TimeSpan? modifyWindow)
    {
        var rightByPath = new Dictionary<string, ListedFile>(StringComparer.Ordinal);
        foreach (var file in right) rightByPath.TryAdd(file.Path, file);
        var leftPaths = new HashSet<string>(StringComparer.Ordinal);

        var items = new List<CompareItem>();
        foreach (var l in left)
        {
            if (!leftPaths.Add(l.Path)) continue;
            if (!rightByPath.TryGetValue(l.Path, out var r))
            {
                items.Add(new CompareItem(l.Path, CompareState.LeftOnly, LeftSize: l.Size, LeftDate: l.ModTime.LocalDateTime));
                continue;
            }
            var state = Same(l, r, mode, modifyWindow) ? CompareState.Equal : Newer(l, r, modifyWindow);
            items.Add(new CompareItem(l.Path, state, l.Size, l.ModTime.LocalDateTime, r.Size, r.ModTime.LocalDateTime));
        }
        foreach (var r in rightByPath.Values.Where(r => !leftPaths.Contains(r.Path)))
            items.Add(new CompareItem(r.Path, CompareState.RightOnly, RightSize: r.Size, RightDate: r.ModTime.LocalDateTime));
        return items;
    }

    private static bool Same(ListedFile l, ListedFile r, CompareMode mode, TimeSpan? window) => mode switch
    {
        CompareMode.SizeOnly => l.Size == r.Size,
        CompareMode.Checksum => l.Hash is not null && r.Hash is not null
            ? l.Size == r.Size && string.Equals(l.Hash, r.Hash, StringComparison.OrdinalIgnoreCase)
            : l.Size == r.Size,
        _ => l.Size == r.Size && (window is not { } w || (l.ModTime - r.ModTime).Duration() <= w),
    };

    private static CompareState Newer(ListedFile l, ListedFile r, TimeSpan? window)
    {
        if (window is not { } w) return CompareState.Conflict;
        var difference = l.ModTime - r.ModTime;
        if (difference > w) return CompareState.LeftNewer;
        if (difference < -w) return CompareState.RightNewer;
        return CompareState.Conflict;
    }
}
