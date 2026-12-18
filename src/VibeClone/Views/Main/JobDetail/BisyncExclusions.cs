using System;
using System.Collections.Generic;
using System.Linq;
using VibeClone.Localization;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Views.Main.JobDetail;

/// <summary>
/// Exclusions removed from a bidirectional job. rclone bisync then sees the files they left out as new on both sides:
/// equal ones stay as they are, one changed on a single side meanwhile becomes a conflict (both versions kept,
/// renamed .conflict1 / .conflict2), one deleted on a side meanwhile comes back (checked with the real rclone).
/// </summary>
public static class BisyncExclusions
{
    /// <summary>
    /// What is no longer excluded, as shown in the Configuration tab: the job's own rules removed ("*.jpg"), then the
    /// "Also exclude" boxes unchecked ("System files"). Empty unless the job was and stays bidirectional with
    /// the same source and destination: otherwise its next run is a first one (--resync) anyway, nothing to warn about.
    /// </summary>
    public static IReadOnlyList<string> Removed(JobDefinition before, JobDefinition after)
    {
        if (before.Mode != SyncMode.Bisync || after.Mode != SyncMode.Bisync
            || before.Source != after.Source || before.Destination != after.Destination) return [];

        var removed = before.Exclude.Where(r => !string.IsNullOrWhiteSpace(r))
            .Except(after.Exclude, StringComparer.Ordinal).ToList();
        if (before.ExcludeSystem && !after.ExcludeSystem) removed.Add(SystemBox);
        if (before.ExcludeTemp && !after.ExcludeTemp) removed.Add(TempBox);
        if (before.ExcludeDev && !after.ExcludeDev) removed.Add(DevBox);
        return removed;
    }

    // Texts of the "Exclure aussi" boxes (JobConfigView.axaml)
    public static string SystemBox => Strings.Config_SystemFiles;
    public static string TempBox => Strings.Config_TempFiles;
    public static string DevBox => Strings.Config_DevFolders;
}
