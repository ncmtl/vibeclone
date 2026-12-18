using System.Collections.Generic;
using System.Linq;
using VibeClone.Localization;
using VibeClone.Services.Jobs;

namespace VibeClone.Views.Main.Messages;

/// <summary>
/// Dialogs about the data files (jobs, runs, settings): problems met while loading them at startup, and saves
/// that failed. Each one gives a heading and a text; the text says what happens next and where the file is.
/// </summary>
public static class StorageMessages
{
    // ------------------------------------------------------------------ Loading (startup)

    /// <summary>Problems met while loading the jobs (damaged files moved aside), or null if there is nothing to report.</summary>
    public static (string Heading, string Message)? LoadIssues(IReadOnlyList<LoadIssue> issues)
    {
        if (issues.Count == 0) return null;
        var heading = issues.Count == 1 ? Heading(issues[0].Kind) : Strings.Storage_LoadProblemsHeading;
        return (heading, string.Join("\n\n", issues.Select(Describe)));
    }

    private static string Heading(LoadIssueKind kind) => kind switch
    {
        LoadIssueKind.JobsFileUnreadable => Strings.Storage_JobsFileHeading,
        LoadIssueKind.JobsSkipped => Strings.Storage_JobsSkippedHeading,
        _ => Strings.Storage_HistoryHeading,
    };

    // {0}: number of jobs, {1}: file kept
    public static string Describe(LoadIssue issue) => string.Format(issue.Kind switch
    {
        LoadIssueKind.JobsFileUnreadable => Strings.Storage_JobsFile,
        LoadIssueKind.JobsSkipped => issue.Count == 1 ? Strings.Storage_JobsSkippedOne : Strings.Storage_JobsSkippedMany,
        LoadIssueKind.RunsFileUnreadable => Strings.Storage_HistoryFile,
        _ => issue.Count == 1 ? Strings.Storage_HistorySkippedOne : Strings.Storage_HistorySkippedMany,
    }, issue.Count, issue.SavedTo);

    /// <summary>The jobs folder could not be read at all (access denied, disk error): nothing will be saved, so nothing is overwritten.</summary>
    public static (string Heading, string Message) JobsUnreadable(string error, string folder) =>
        (Strings.Storage_JobsUnreadableHeading, string.Format(Strings.Storage_JobsUnreadable, error, folder));

    /// <summary>The settings file was damaged and moved aside: default settings.</summary>
    public static (string Heading, string Message) SettingsMovedAside(string movedTo) =>
        (Strings.Storage_SettingsMovedHeading, string.Format(Strings.Storage_SettingsMoved, movedTo));

    /// <summary>The settings file could not be read: default settings, not saved so the file is not overwritten.</summary>
    public static (string Heading, string Message) SettingsUnreadable(string error, string file) =>
        (Strings.Storage_SettingsUnreadableHeading, string.Format(Strings.Storage_SettingsUnreadable, error, file));

    // ------------------------------------------------------------------ Saving

    /// <summary>Saving the jobs failed while working: they stay in memory, the next change tries again.</summary>
    public static (string Heading, string Message) JobsNotSaved(string error, string folder) =>
        (Strings.Storage_JobsNotSavedHeading, string.Format(Strings.Storage_JobsNotSaved, error, folder));

    /// <summary>Saving the jobs failed when closing the window: quitting loses the last changes.</summary>
    public static (string Heading, string Message) JobsNotSavedOnClose(string? error) =>
        (Strings.Storage_JobsNotSavedHeading, string.Format(Strings.Storage_JobsNotSavedOnClose, error));

    /// <summary>Saving the settings failed: they apply until VibeClone is closed.</summary>
    public static (string Heading, string Message) SettingsNotSaved(string error, string file) =>
        (Strings.Storage_SettingsNotSavedHeading, string.Format(Strings.Storage_SettingsNotSaved, error, file));
}
