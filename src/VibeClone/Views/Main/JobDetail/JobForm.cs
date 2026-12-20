using System;
using System.Collections.Generic;
using System.Linq;
using VibeClone.Localization;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Views.Main.JobDetail;

/// <summary>Conversions between the job form controls and the job definition, and the hints shown beside the fields.</summary>
public static class JobForm
{
    /// <summary>Hint under a source or destination field: what kind of location the path is.</summary>
    public static string DescribeLocation(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return Strings.Config_LocationMissing;
        var colon = path.IndexOf(':');
        // "C:\…" (colon right after a drive letter) is local; "nas:backup" is a remote.
        if (colon > 1) return string.Format(Strings.Config_LocationRemote, path[..colon]);
        return Strings.Config_LocationLocal;
    }

    /// <summary>
    /// Text of a path field (source, destination, backup folder) to the path given to rclone: without the spaces around
    /// it, easily left by a copy and paste. rclone takes them as part of the path: with a space in front it reads the
    /// path as a remote with an invalid name, with one at the end it looks for a folder that does not exist.
    /// </summary>
    public static string TextToPath(string? text) => (text ?? "").Trim();

    // Items of cboCompare and cboDeletion, in the order they appear in JobDetailView.axaml.
    private static readonly CompareMode[] _compareItems = [CompareMode.SizeAndDate, CompareMode.Checksum, CompareMode.SizeOnly];
    private static readonly DeletionMode[] _deletionItems = [DeletionMode.Delete, DeletionMode.MoveToBackupDir];

    public static int CompareToIndex(CompareMode mode) => Math.Max(0, Array.IndexOf(_compareItems, mode));

    /// <summary>Selected index to mode (no selection or out of range: the first item).</summary>
    public static CompareMode IndexToCompare(int index) => index >= 0 && index < _compareItems.Length ? _compareItems[index] : _compareItems[0];

    public static int DeletionToIndex(DeletionMode mode) => Math.Max(0, Array.IndexOf(_deletionItems, mode));

    /// <summary>Selected index to mode (no selection or out of range: the first item).</summary>
    public static DeletionMode IndexToDeletion(int index) => index >= 0 && index < _deletionItems.Length ? _deletionItems[index] : _deletionItems[0];

    /// <summary>Text of a filter box to rules: one rule per line, trimmed, empty lines ignored.</summary>
    public static List<string> TextToRules(string? text) =>
        (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>
    /// Warning under the exclusions when some look like folders written without "/**" ("node_modules"): rclone then only
    /// excludes the files of that name, and copies the folder. Null if there are none.
    /// </summary>
    public static string? FolderRulesWarning(IEnumerable<string> rules)
    {
        var names = rules.Where(LooksLikeFolder).Distinct().ToList();
        return names.Count switch
        {
            0 => null,
            1 => string.Format(Strings.Config_ExcludeFolderOne, names[0]),
            _ => string.Format(Strings.Config_ExcludeFolderMany,
                string.Join(", ", names.Select(n => string.Format(Strings.Common_Quoted, n))), names[0]),
        };
    }

    /// <summary>
    /// The rule ends with a plain name, without wildcard or extension ("Cache", "/Projets/Cache", ".git"). It may be a
    /// file ("LICENSE"): nothing tells them apart, hence only a warning. "Cache/" is a folder for rclone too.
    /// </summary>
    private static bool LooksLikeFolder(string rule)
    {
        var name = rule[(rule.LastIndexOf('/') + 1)..];
        return name != "" && name.IndexOfAny(['*', '?', '[', '{', '\\']) < 0 && name.LastIndexOf('.') <= 0;
    }

    /// <summary>Rules to the text of a filter box, one per line.</summary>
    public static string RulesToText(IEnumerable<string> rules) => string.Join("\n", rules);
}
