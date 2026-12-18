using VibeClone.Localization;
using VibeClone.Rclone;

namespace VibeClone.Views.Main.JobDetail.Compare.Row;

/// <summary>Texts of the "Exclure" submenu of a preview row (right-click), one item per <see cref="ExcludePattern"/>.</summary>
public static class CompareExcludeMenu
{
    public static string Header => Strings.Config_Exclude;

    /// <summary>What an item excludes, in words.</summary>
    public static string Label(ExcludePattern pattern) => pattern.Kind switch
    {
        ExcludeKind.File => Strings.Exclude_File,
        ExcludeKind.FileName => string.Format(Strings.Exclude_FileName, pattern.Value),
        ExcludeKind.Extension => string.Format(Strings.Exclude_Extension, pattern.Value),
        ExcludeKind.Folder => Strings.Exclude_Folder,
        _ => string.Format(Strings.Exclude_FolderName, pattern.Value),
    };

    /// <summary>Tooltip of an item: the rule added to the job's filters, and that the preview follows at once.</summary>
    public static string Tip(ExcludePattern pattern) =>
        string.Format(Strings.Exclude_Tip, pattern.Rule);
}
