using System;
using System.Collections.Generic;
using VibeClone.Rclone;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>Builds the preview's tree from the files of a comparison (rclone gives paths, the grid shows folders).</summary>
public static class CompareTree
{
    /// <summary>
    /// One root entry per top-level file or folder; folders are created from the paths ("a/b/c.txt" → a/ → b/ →
    /// c.txt), in the order they first appear. The folders of the comparison (<see cref="CompareItem.Folder"/>) say
    /// which sides a folder exists on, an empty one included; without them, a folder exists where its files are.
    /// </summary>
    public static List<CompareEntry> Build(IEnumerable<CompareItem> items)
    {
        var roots = new List<CompareEntry>();
        // Folders already created, by path ("a", "a/b")
        var folders = new Dictionary<string, CompareEntry>(StringComparer.Ordinal);

        foreach (var item in items)
        {
            var names = item.Path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (names.Length == 0) continue;
            if (item.IsFolder)
            {
                var folder = Folder(names, names.Length, folders, roots)!;
                folder.State = item.State;
                folder.Changed = item.Changed;
                folder.ListedOnLeft = item.OnLeft;
                folder.ListedOnRight = item.OnRight;
                continue;
            }
            Add(new CompareEntry
            {
                Name = names[^1], State = item.State, Changed = item.Changed,
                LeftSize = item.LeftSize, LeftDate = item.LeftDate,
                RightSize = item.RightSize, RightDate = item.RightDate,
            }, Folder(names, names.Length - 1, folders, roots), roots);
        }
        return roots;
    }

    /// <summary>The folder of the first <paramref name="count"/> names, created with its parents if needed; null for none (the root).</summary>
    private static CompareEntry? Folder(string[] names, int count, Dictionary<string, CompareEntry> folders, List<CompareEntry> roots)
    {
        CompareEntry? parent = null;
        var path = "";
        foreach (var folderName in names[..count])
        {
            path = path.Length == 0 ? folderName : $"{path}/{folderName}";
            if (!folders.TryGetValue(path, out var folder))
            {
                folder = new CompareEntry { Name = folderName, IsFolder = true };
                Add(folder, parent, roots);
                folders[path] = folder;
            }
            parent = folder;
        }
        return parent;
    }

    private static void Add(CompareEntry entry, CompareEntry? parent, List<CompareEntry> roots)
    {
        if (parent is null)
        {
            roots.Add(entry);
            return;
        }
        entry.Parent = parent;
        parent.Children.Add(entry);
    }
}
