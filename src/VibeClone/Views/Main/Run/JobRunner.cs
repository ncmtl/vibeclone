using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Services.Logs;
using VibeClone.Services.Settings;

namespace VibeClone.Views.Main.Run;

/// <summary>What <see cref="JobRunner"/> needs from the screen: the job's preview, and showing how its run goes.</summary>
public interface IJobRunView
{
    /// <summary>True if the job's preview holds the files a stopped run left ("Resume": the statistics go on).</summary>
    bool CanResume(BackupJob job);

    /// <summary>The files the preview of the job fixes for its run, null if it has none.</summary>
    IReadOnlyList<FileTransfer>? PreviewPlan(BackupJob job);

    /// <summary>Keeps a comparison made for the run as the job's preview (shown if the job is displayed).</summary>
    void ShowPreview(BackupJob job, IReadOnlyList<CompareItem> items);

    /// <summary>The job's run state changed (status, progress, log).</summary>
    void JobChanged(BackupJob job);

    /// <summary>A progress report of the job's run, once recorded in its run state.</summary>
    void ShowRunProgress(BackupJob job, RunProgress report, DateTime now);

    /// <summary>The run ended and its outcome is in the history (to save); <paramref name="completed"/>: it did everything.</summary>
    void RunEnded(BackupJob job, bool completed);
}

/// <summary>
/// Runs jobs with rclone: fixes the files first (see <see cref="PlanAsync"/>), records the progress and the outcome
/// (<see cref="JobRunRecorder"/>), writes the log into its own file as it grows, then keeps only the latest log files
/// of the job. Several jobs can run at once; each one can be stopped.
/// </summary>
/// <param name="settings">The current settings, read at each run (logs folder, logs to keep).</param>
/// <param name="dataFolder">The data folder, where the logs go unless the settings name another folder.</param>
/// <param name="clock">The time (DateTime.Now by default).</param>
public sealed class JobRunner(IRclone rclone, IJobRunView view, Func<AppSettings> settings, string dataFolder, Func<DateTime>? clock = null)
{
    // Running jobs, with what stops them.
    private readonly Dictionary<BackupJob, Run> _runs = new();
    private readonly Func<DateTime> _clock = clock ?? (() => DateTime.Now);

    /// <summary>Stops the job's run, if it runs: it ends with a "cancelled" outcome, recorded by <see cref="RunAsync"/>.</summary>
    public void Stop(BackupJob job)
    {
        if (_runs.TryGetValue(job, out var run)) run.Stop.Cancel();
    }

    /// <summary>Jobs whose run is not over.</summary>
    public IReadOnlyList<BackupJob> Running => [.. _runs.Keys];

    /// <summary>Stops all the runs at once, without waiting for their outcome to be recorded.</summary>
    public void StopAll()
    {
        foreach (var run in _runs.Values.ToList()) run.Stop.Cancel();
    }

    /// <summary>
    /// Stops all the runs and waits until each outcome is recorded, <paramref name="timeout"/> at most (a process stuck on
    /// a drive that no longer answers may take long to end).
    /// </summary>
    public async Task StopAllAsync(TimeSpan timeout)
    {
        var ended = Task.WhenAll(_runs.Values.Select(r => r.Ended.Task).ToList());
        StopAll();
        await Task.WhenAny(ended, Task.Delay(timeout));
    }

    /// <summary>
    /// Runs the job: its progress and log follow the reports, then the outcome goes into its status and history.
    /// Nothing happens if the job is already running. Called on the UI thread: the reports are handled there.
    /// </summary>
    public async Task RunAsync(BackupJob job)
    {
        if (!JobRunRecorder.Start(job, _clock(), resumes: view.CanResume(job))) return;
        using var stop = new CancellationTokenSource();
        var run = new Run(stop, new TaskCompletionSource());
        _runs[job] = run;
        view.JobChanged(job);
        var logsFolder = settings().ResolveLogsFolder(dataFolder);
        // The run's log also goes into its own file, as it grows
        using var logFile = RunLogFile.Create(logsFolder, job.Definition.Id, job.RunState.StartedAt!.Value);
        if (logFile.Error is null) job.RunState.LogFile = logFile.Path;   // can be opened from the "Runs" tab
        WriteLogFile(job, logFile);
        view.JobChanged(job);

        // Reports come back on the UI thread, all of them before the end of the run (see UiProgress).
        var progress = new UiProgress<RunProgress>(report =>
        {
            JobRunRecorder.Report(job.RunState, report);
            WriteLogFile(job, logFile);
            view.JobChanged(job);
            view.ShowRunProgress(job, report, _clock());
        });
        var request = job.Definition.ToSyncRequest(dataFolder);
        RunOutcome outcome;
        try
        {
            var plan = await PlanAsync(job, request, stop.Token);
            outcome = await rclone.RunAsync(request, plan, progress, stop.Token);
        }
        catch (OperationCanceledException)
        {
            outcome = new RunOutcome(RunOutcomeKind.Cancelled); // stopped during the comparison
        }
        catch (RcloneOperationException ex)
        {
            outcome = new RunOutcome(RunOutcomeKind.Failed, Message: ex.Message); // the comparison failed
        }
        await progress.Handled;

        _runs.Remove(job);
        JobRunRecorder.Finish(job.RunState, outcome, _clock());
        WriteLogFile(job, logFile);
        view.JobChanged(job);
        view.RunEnded(job, outcome.Kind == RunOutcomeKind.Completed);
        // Only the most recent log files of the job stay (this run's is the newest)
        LogCleanup.KeepLatest(logsFolder, job.Definition.Id, settings().LogsToKeep);
        run.Ended.SetResult();
    }

    /// <param name="Stop">Cancelled to stop the run.</param>
    /// <param name="Ended">Completed once the outcome is recorded.</param>
    private sealed record Run(CancellationTokenSource Stop, TaskCompletionSource Ended);

    /// <summary>Writes the new lines of the run's log into its file; the first time the file fails, says it in the log.</summary>
    private void WriteLogFile(BackupJob job, RunLogFile logFile)
    {
        var run = job.RunState;
        if (logFile.Write(run.LogLength, run.LogFrom) is { } error) JobRunRecorder.LogFileFailed(job.RunState, logFile.Path, error, _clock());
    }

    /// <summary>
    /// The files a run processes, fixed before it starts: the preview's plan if it has one (chosen there, or the files
    /// a stopped run left: "Resume"; none once a run completed it); otherwise a new comparison, kept as the job's
    /// preview (shown if the job is displayed; the run then follows its default actions). Null if rclone cannot
    /// compare: rclone decides as it goes. Bidirectional: always null, without comparing: "rclone bisync" decides (the
    /// preview, read-only, only shows what it should do).
    /// </summary>
    private async Task<IReadOnlyList<FileTransfer>?> PlanAsync(BackupJob job, SyncRequest request, CancellationToken cancellationToken)
    {
        if (request.Mode == SyncMode.Bisync) return null;
        if (view.PreviewPlan(job) is { } plan) return plan;
        if (!rclone.CanCompare) return null;
        var items = await rclone.CompareAsync(request, cancellationToken);
        view.ShowPreview(job, items);
        return view.PreviewPlan(job);
    }
}
