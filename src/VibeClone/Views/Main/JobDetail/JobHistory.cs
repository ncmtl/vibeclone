using System;
using System.Globalization;
using System.Threading.Tasks;
using VibeClone.Localization;
using VibeClone.Services.Jobs;
using VibeClone.Services.Logs;
using VibeClone.Views.Main.Messages;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Views.Main.JobDetail;

/// <summary>
/// Rows of a job's run history (JobRunState.History, newest first), as shown in the "Runs" tab:
/// date, outcome, duration, files, size, detail, e.g. "07/12 09:30 | Erreur | 8 s | 0 fichier | 0 o | injoignable (code 1)".
/// </summary>
public static class JobHistory
{
    public static string Success => Strings.History_Success;
    public static string Interrupted => Strings.History_Interrupted;
    public static string Warning => Strings.History_Warning;
    public static string Error => Strings.History_Error;

    /// <summary>Placeholder of an unknown value (duration, files, size).</summary>
    public const string Unknown = "—";

    /// <summary>Cells of a run, in their order: date, outcome, duration, files, size, detail.</summary>
    public static string[] Cells(JobRunRecord run) =>
    [
        CompareFormat.Format(run.Ended, Strings.Date_History),
        Outcome(run.Result),
        run.Duration is { } duration ? Duration(duration) : Unknown,
        run.Files is { } files ? Files(files) : Unknown,
        run.Bytes is { } bytes ? CompareFormat.Size(bytes) : Unknown,
        Detail(run),
    ];

    /// <summary>
    /// Log file shown in the "Runs" tab: the current run's while one goes (null if it could not be created),
    /// otherwise the last run's; null if none.
    /// </summary>
    public static string? LogFile(JobRunState run) =>
        run.Status == JobStatus.Running ? run.LogFile : run.History.Count > 0 ? run.History[0].LogFile : null;

    /// <summary>
    /// Log of a run of the history, shown in the "Runs" tab: the log in memory for the last run of this session
    /// (no run going), otherwise its file's content; a message instead when it has no file, the file no longer
    /// exists or cannot be read. The file is read off the UI thread (it may be large, or on a slow network drive);
    /// the other texts are known at once: the task is then already completed.
    /// </summary>
    public static Task<string> LogTextAsync(JobRunState run, JobRunRecord record)
    {
        if (run.Status != JobStatus.Running && run.LogLength > 0 && run.History.Count > 0 && run.History[0] == record)
            return Task.FromResult(run.Log);
        if (record.LogFile is not { } path) return Task.FromResult(LogMessages.NoFile);
        return Task.Run(() => FileText(path));
    }

    /// <summary>
    /// Log shown when no run of the history is selected: the current run's while one goes, otherwise the last run's
    /// (read from its file after a restart of the application); empty if none. See <see cref="LogTextAsync"/>.
    /// </summary>
    public static Task<string> CurrentLogTextAsync(JobRunState run) =>
        run.Status == JobStatus.Running || run.History.Count == 0 ? Task.FromResult(run.Log) : LogTextAsync(run, run.History[0]);

    /// <summary>A log file's text, or why it cannot be shown.</summary>
    private static string FileText(string path)
    {
        var read = RunLogFile.Read(path);
        if (read.Text is { } text) return text;
        return read.Missing ? LogMessages.FileMissingInPanel(path) : LogMessages.NotRead(path, read.Error!);
    }

    /// <summary>Title of the log panel: "Log" (current or last run), "Log of the run of Dec 7 09:30".</summary>
    public static string LogTitle(JobRunRecord? record) =>
        record is null ? Strings.Runs_Log : string.Format(Strings.Runs_LogOf, Cells(record)[0]);

    /// <summary>Name of an outcome: "Success", "Warning", "Interrupted", "Error".</summary>
    public static string Outcome(RunResult result) => result switch
    {
        RunResult.Success => Success,
        RunResult.Warning => Warning,
        RunResult.Interrupted => Interrupted,
        _ => Error,
    };

    /// <summary>
    /// What happened: "completed", "completed with 2 errors", "40% done" or the error message; a non-zero exit code
    /// of rclone is added: "directory not found (code 3)".
    /// </summary>
    public static string Detail(JobRunRecord run)
    {
        var detail = run.Result switch
        {
            RunResult.Success => Strings.History_Done,
            RunResult.Warning => string.Format(Strings.History_DoneWithErrors, Errors(run.Errors)),
            RunResult.Interrupted => string.Format(Strings.History_PercentDone, run.Percent),
            _ => run.Message ?? Strings.History_Failed,
        };
        return run.ExitCode is { } code and not 0 ? string.Format(Strings.History_WithCode, detail, code) : detail;
    }

    /// <summary>"0 erreur", "1 erreur", "3 erreurs".</summary>
    public static string Errors(int count) => Plural.Format(count, Strings.History_ErrorsOne, Strings.History_ErrorsMany);

    /// <summary>"0 fichier", "1 fichier", "12 fichiers".</summary>
    public static string Files(int count) => Plural.Format(count, Strings.History_FilesOne, Strings.History_FilesMany);

    /// <summary>Duration of a run in the history: "8 s", "2 min", "1 h 05".</summary>
    public static string Duration(TimeSpan duration) => duration.TotalSeconds switch
    {
        < 60 => $"{Math.Max(0, (int)Math.Round(duration.TotalSeconds))} s",
        < 3600 => $"{(int)duration.TotalMinutes} min",
        _ => $"{(int)duration.TotalHours} h {duration.Minutes:00}",
    };

    /// <summary>Status whose color an outcome is shown in: success, error, otherwise a warning (interrupted…).</summary>
    public static JobStatus OutcomeStatus(RunResult result) => result switch
    {
        RunResult.Success => JobStatus.Success,
        RunResult.Error => JobStatus.Error,
        _ => JobStatus.Warning,
    };
}
