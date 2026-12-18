using System;
using Avalonia.Media;
using VibeClone.Localization;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Views.Main;

/// <summary>Display texts and colors of a job, shared by the views.</summary>
public static class JobDisplay
{
    /// <summary>Name given to a job created with "+ Nouveau".</summary>
    public static string NewJobName => Strings.Job_NewName;

    /// <summary>Right-click menu of a job of the list: moving it (see <see cref="JobListOrder"/>).</summary>
    public static string MoveUpMenu => Strings.List_MoveUp;
    public static string MoveDownMenu => Strings.List_MoveDown;
    public static string MoveTopMenu => Strings.List_MoveTop;
    public static string MoveBottomMenu => Strings.List_MoveBottom;
    public const string MoveUpShortcut = "Alt+↑";
    public const string MoveDownShortcut = "Alt+↓";

    /// <summary>Name of a duplicated job.</summary>
    public static string CopyName(string name) => string.Format(Strings.Job_CopyName, name);

    /// <summary>Placeholders of a missing source or destination in the rclone command shown.</summary>
    public const string SourcePlaceholder = "<source>";
    public const string DestinationPlaceholder = "<destination>";

    /// <summary>
    /// What to ask rclone for the command shown in the Configuration tab: the job as it is, with
    /// <see cref="SourcePlaceholder"/> / <see cref="DestinationPlaceholder"/> for a path not filled in yet.
    /// </summary>
    public static SyncRequest CommandRequest(JobDefinition def)
    {
        var request = def.ToSyncRequest();
        return request with
        {
            Source = string.IsNullOrWhiteSpace(request.Source) ? SourcePlaceholder : request.Source,
            Destination = string.IsNullOrWhiteSpace(request.Destination) ? DestinationPlaceholder : request.Destination,
        };
    }

    public static Color StatusColor(JobStatus status) => status switch
    {
        JobStatus.Success => Color.Parse("#2E9E5B"),
        JobStatus.Warning => Color.Parse("#E0A100"),
        JobStatus.Error => Color.Parse("#D9534F"),
        JobStatus.Running => Color.Parse("#2F7FD8"),
        _ => Color.Parse("#8A8A8A"),
    };

    public static string ModeLabel(SyncMode mode) => mode switch
    {
        SyncMode.Copy => Strings.Mode_Copy,
        SyncMode.Sync => Strings.Mode_Mirror,
        _ => Strings.Mode_TwoWay,
    };

    /// <summary>A source or destination path as shown to the user: trimmed, or a placeholder when it is not set.</summary>
    public static string PathText(string? path) => string.IsNullOrWhiteSpace(path) ? Strings.Job_NoPath : path.Trim();

    // Invisible characters that steer line breaking: a word joiner forbids a break, a zero-width space allows one.
    private const string NoBreak = "\u2060";
    private const string BreakHere = "\u200B";

    /// <summary>
    /// <see cref="PathText"/> made to wrap only after a folder separator ("C:\Users\" | "alice\" | …), never inside a
    /// folder name or right after the drive letter. For display only: the invisible characters must not be copied back.
    /// </summary>
    public static string WrappablePathText(string? path) =>
        string.IsNullOrWhiteSpace(path)
            ? PathText(path)
            : PathText(path).Replace(":", ":" + NoBreak).Replace("\\", NoBreak + "\\" + BreakHere).Replace("/", NoBreak + "/" + BreakHere);

    /// <summary>Arrow drawn between the source and the destination.</summary>
    public static string ModeArrow(SyncMode mode) => mode switch
    {
        SyncMode.Copy => "→",
        SyncMode.Sync => "⇉",
        _ => "⇄",
    };

    /// <summary>One-line explanation of the mode, with the rclone command it runs.</summary>
    public static string ModeDescription(SyncMode mode) => mode switch
    {
        SyncMode.Copy => Strings.Mode_CopyDescription,
        SyncMode.Sync => Strings.Mode_MirrorDescription,
        _ => Strings.Mode_TwoWayDescription,
    };

    /// <summary>Summary under the "VibeClone" title of the job list: "3 jobs · 1 en cours".</summary>
    public static string ListSummary(int jobs, int running)
    {
        var count = Plural.Format(jobs, Strings.List_JobsOne, Strings.List_JobsMany);
        return running > 0 ? string.Format(Strings.List_JobsRunning, count, running) : count;
    }

    public static string StatusText(JobRunState run) => run.Status switch
    {
        JobStatus.Running => string.Format(Strings.Status_Running, run.Progress),
        JobStatus.Never => Strings.Status_Never,
        JobStatus.Error => string.Format(Strings.Status_Error, Ago(run.LastRun)),
        JobStatus.Warning => string.Format(Strings.Status_Warning, Ago(run.LastRun)),
        _ => string.Format(Strings.Status_Success, Ago(run.LastRun)),
    };

    public static string Ago(DateTime? date)
    {
        if (date is null) return "";
        var d = DateTime.Now - date.Value;
        if (d.TotalMinutes < 1) return Strings.Ago_Now;
        if (d.TotalHours < 1) return string.Format(Strings.Ago_Minutes, (int)d.TotalMinutes);
        if (d.TotalDays < 1) return string.Format(Strings.Ago_Hours, (int)d.TotalHours);
        return string.Format(Strings.Ago_Days, (int)d.TotalDays);
    }
}
