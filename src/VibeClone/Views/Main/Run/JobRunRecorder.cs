using System;
using System.Linq;
using VibeClone.Localization;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail;

namespace VibeClone.Views.Main.Run;

/// <summary>
/// Writes a run into the job's state as rclone (real or simulated) reports it: start, progress and log lines,
/// then the outcome in the status, the log and the history (the progress bar shows it: see JobDetail/JobProgressDisplay).
/// </summary>
public static class JobRunRecorder
{
    /// <summary>
    /// Starts the run (false if the job is already running), with an empty log: rclone (real or simulated) writes in
    /// it what it does, the commands it starts included. A new run starts from 0 %; one that <paramref name="resumes"/>
    /// a stopped run (the files it left) goes on from its statistics: the bytes it transferred count in the progress.
    /// </summary>
    public static bool Start(BackupJob job, DateTime now, bool resumes = false)
    {
        var run = job.RunState;
        if (run.Status == JobStatus.Running) return false;
        run.Status = JobStatus.Running;
        run.StartedAt = now;
        if (resumes && run.Stats is { } previous)
        {
            run.BytesBefore = previous.BytesDone;
            run.Stats = previous with { BytesPerSecond = 0, Eta = null };
        }
        else
        {
            run.BytesBefore = 0;
            run.Progress = 0;
            run.Stats = null;
        }
        run.FilesDone = 0;
        run.LogFile = null;
        run.Log = "";
        return true;
    }

    /// <summary>
    /// A progress report: statistics, percentage and new log lines (ignored once the run is over). A resumed run adds
    /// the bytes of the runs before it (<see cref="JobRunState.BytesBefore"/>) to rclone's figures, and keeps the
    /// previous ones while rclone does not know its total yet.
    /// </summary>
    public static void Report(JobRunState run, RunProgress progress)
    {
        if (run.Status != JobStatus.Running) return;
        var stats = progress.Stats;
        if (run.BytesBefore == 0 || stats.BytesTotal > 0)
        {
            run.Stats = stats with { BytesDone = run.BytesBefore + stats.BytesDone, BytesTotal = run.BytesBefore + stats.BytesTotal };
            run.Progress = run.Stats.Percent;
        }
        run.FilesDone += progress.Files.Count(f => !f.IsFolder);
        foreach (var line in progress.LogLines)
            run.AppendLog(line);
    }

    /// <summary>
    /// End of the run: success (or a warning when files failed), interrupted by the user, or error; one history record
    /// with the duration, the files processed, the bytes transferred and rclone's exit code. Ignored if the job is not
    /// running.
    /// </summary>
    public static void Finish(JobRunState run, RunOutcome outcome, DateTime now)
    {
        if (run.Status != JobStatus.Running) return;
        RunResult result;
        switch (outcome.Kind)
        {
            case RunOutcomeKind.Completed:
                result = outcome.Errors == 0 ? RunResult.Success : RunResult.Warning;
                run.Status = outcome.Errors == 0 ? JobStatus.Success : JobStatus.Warning;
                run.AppendLog(RcloneLog.Line(now, RcloneLog.Notice, string.Format(Strings.Log_Done, JobHistory.Errors(outcome.Errors))));
                break;
            case RunOutcomeKind.Cancelled:
                result = RunResult.Interrupted;
                run.Status = JobStatus.Warning;
                run.AppendLog(RcloneLog.Line(now, RcloneLog.Notice, Strings.Log_Interrupted));
                break;
            default:
                result = RunResult.Error;
                run.Status = JobStatus.Error;
                run.AppendLog(RcloneLog.Line(now, RcloneLog.Error, outcome.Message ?? Strings.History_Failed));
                break;
        }
        run.History.Insert(0, new JobRunRecord
        {
            Ended = now,
            Duration = run.StartedAt is { } started ? now - started : null,
            Result = result,
            Files = run.FilesDone,
            Bytes = Math.Max(0, (run.Stats?.BytesDone ?? 0) - run.BytesBefore),   // this run's own
            Errors = outcome.Kind == RunOutcomeKind.Completed ? outcome.Errors : 0,
            Percent = outcome.Kind == RunOutcomeKind.Completed ? 100 : run.Progress,
            ExitCode = outcome.ExitCode,
            Message = outcome.Kind == RunOutcomeKind.Failed ? outcome.Message ?? Strings.History_Failed : null,
            LogFile = run.LogFile,
        });
        run.LastRun = now;
        run.StartedAt = null;
    }

    /// <summary>The run's log file could not be created or written: said once in the log (the log itself keeps everything).</summary>
    public static void LogFileFailed(JobRunState run, string path, string error, DateTime now) =>
        run.AppendLog(RcloneLog.Line(now, RcloneLog.Notice, string.Format(Strings.Log_FileFailed, path, error)));
}
