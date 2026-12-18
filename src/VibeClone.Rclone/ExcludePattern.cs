using System;
using System.Collections.Generic;
using System.Linq;

namespace VibeClone.Rclone;

/// <summary>What an exclusion offered for a file or a folder of a comparison leaves out.</summary>
public enum ExcludeKind
{
    /// <summary>This file only: "/Photos/2026/img.jpg".</summary>
    File,
    /// <summary>Every file with this name, in any folder: "Thumbs.db".</summary>
    FileName,
    /// <summary>Every file with this extension, in any folder: "*.jpg".</summary>
    Extension,
    /// <summary>This folder only, and everything in it: "/Projet/node_modules/**".</summary>
    Folder,
    /// <summary>Every folder with this name, in any folder, and everything in them: "node_modules/**".</summary>
    FolderName,
}

/// <summary>
/// An exclusion rule built for a file or a folder of a comparison (<see cref="For"/>), in rclone's filter syntax
/// (<see cref="Rule"/>, for <see cref="SyncRequest.Exclude"/>), with what it leaves out (<see cref="Excludes"/>): the
/// preview can drop those paths without asking rclone for a new comparison.
/// </summary>
/// <param name="Kind">What it leaves out.</param>
/// <param name="Value">The path below the root (<see cref="ExcludeKind.File"/>, <see cref="ExcludeKind.Folder"/>),
/// the name (<see cref="ExcludeKind.FileName"/>, <see cref="ExcludeKind.FolderName"/>) or the extension, without its
/// dot (<see cref="ExcludeKind.Extension"/>).</param>
public sealed record ExcludePattern(ExcludeKind Kind, string Value)
{
    /// <summary>
    /// The exclusions offered for a path of a comparison (<see cref="CompareItem.Path"/>: "/" between folders, a final
    /// "/" for a folder). A file: itself, its name anywhere, its extension anywhere (when it has one: not ".gitignore");
    /// a folder: itself, its name anywhere. None for an empty path.
    /// </summary>
    public static IReadOnlyList<ExcludePattern> For(string path)
    {
        var isFolder = path.EndsWith('/');
        var trimmed = path.Trim('/');
        if (trimmed.Length == 0) return [];
        var name = trimmed[(trimmed.LastIndexOf('/') + 1)..];
        if (isFolder) return [new(ExcludeKind.Folder, trimmed), new(ExcludeKind.FolderName, name)];

        var patterns = new List<ExcludePattern> { new(ExcludeKind.File, trimmed), new(ExcludeKind.FileName, name) };
        var dot = name.LastIndexOf('.');
        if (dot > 0 && dot < name.Length - 1) patterns.Add(new(ExcludeKind.Extension, name[(dot + 1)..]));
        return patterns;
    }

    /// <summary>The rule, in rclone's filter syntax (without the "- " of a filter): pattern characters in names made plain.</summary>
    public string Rule => Kind switch
    {
        ExcludeKind.File => "/" + EscapeGlob(Value),
        ExcludeKind.FileName => EscapeGlob(Value),
        ExcludeKind.Extension => "*." + EscapeGlob(Value),
        ExcludeKind.Folder => "/" + EscapeGlob(Value) + "/**",
        _ => EscapeGlob(Value) + "/**",
    };

    /// <summary>
    /// Whether rclone leaves this path of a comparison out with the rule (a final "/" for a folder). Names compared
    /// as rclone does by default: case counts.
    /// </summary>
    public bool Excludes(string path)
    {
        var isFolder = path.EndsWith('/');
        var names = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (names.Length == 0) return false;
        // Folders holding the path: all its names for a folder (itself included), all but the last for a file
        var folders = isFolder ? names : names[..^1];
        return Kind switch
        {
            ExcludeKind.File => !isFolder && string.Join('/', names) == Value,
            ExcludeKind.FileName => !isFolder && names[^1] == Value,
            ExcludeKind.Extension => !isFolder && names[^1].EndsWith("." + Value, StringComparison.Ordinal),
            ExcludeKind.Folder => (string.Join('/', names) + "/").StartsWith(Value + "/", StringComparison.Ordinal),
            _ => folders.Contains(Value, StringComparer.Ordinal),
        };
    }

    /// <summary>rclone's filter patterns: \ * ? [ ] { } are special, a backslash makes them plain.</summary>
    public static string EscapeGlob(string text) =>
        string.Concat(text.Select(c => c is '\\' or '*' or '?' or '[' or ']' or '{' or '}' ? $"\\{c}" : c.ToString()));
}
