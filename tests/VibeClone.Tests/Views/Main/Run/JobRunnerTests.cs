using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Services.Logs;
using VibeClone.Services.Settings;
using VibeClone.Views.Main.Run;

namespace VibeClone.Tests.Views.Main.Run;

/// <summary>
/// JobRunner without the screen: a fake <see cref="IJobRunView"/>, a fake rclone, the logs in a temporary folder.
/// [AvaloniaFact]: the reports are handled on the UI thread (UiProgress), run with <see cref="Dispatcher.RunJobs()"/>.
/// </summary>
public sealed class JobRunnerTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 10, 14, 5, 30);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));
    private readonly FakeJobRunView _view = new();
    private readonly AppSettings _settings = new();
    private FakeRclone _rclone = new();

    public void Dispose()
    {
        // Runs left going hold their log file open: end them first
        foreach (var run in _rclone.Runs) run.End(new RunOutcome(RunOutcomeKind.Cancelled));
        Dispatcher.UIThread.RunJobs();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private JobRunner Runner() => new(_rclone, _view, () => _settings, _folder, () => Now);

    private static BackupJob NewJob() =>
        new(new JobDefinition { Name = "Docs", Source = @"C:\Docs", Destination = "nas:docs", Mode = SyncMode.Sync });

    private string JobLogsFolder(BackupJob job) => RunLogFile.JobFolder(Path.Combine(_folder, "logs"), job.Definition.Id);

    /// <summary>Starts the run of the job and lets the UI thread handle what it posted.</summary>
    private static Task Start(JobRunner runner, BackupJob job)
    {
        var run = runner.RunAsync(job);
        Dispatcher.UIThread.RunJobs();
        return run;
    }

    /// <summary>Ends the latest run of the fake rclone and waits until the runner has recorded it.</summary>
    private void End(Task run, RunOutcome outcome)
    {
        _rclone.Runs[^1].End(outcome);
        Dispatcher.UIThread.RunJobs();
        Assert.True(run.IsCompleted);
    }

    // ------------------------------------------------------------------ Stop all

    [AvaloniaFact]
    public async Task StopAll_EveryRunStopped_OutcomesRecorded()
    {
        var runner = Runner();
        var (first, second) = (NewJob(), NewJob());
        _ = Start(runner, first);
        _ = Start(runner, second);
        Assert.Equal([first, second], runner.Running);

        await runner.StopAllAsync(TimeSpan.FromMinutes(1));

        Assert.Empty(runner.Running);
        Assert.All([first, second], j => Assert.Equal(RunResult.Interrupted, j.RunState.History.Single().Result));
    }

    [AvaloniaFact]
    public async Task StopAll_DuringTheComparison_Stopped()
    {
        _rclone.CompareHold = new TaskCompletionSource();
        var runner = Runner();
        _ = Start(runner, NewJob());

        await runner.StopAllAsync(TimeSpan.FromMinutes(1));

        Assert.Empty(runner.Running);
        Assert.Empty(_rclone.Runs);
    }

    [AvaloniaFact]
    public async Task StopAll_NothingRunning_ReturnsAtOnce()
    {
        await Runner().StopAllAsync(TimeSpan.FromMinutes(1));
    }

    // ------------------------------------------------------------------ Plan

    [AvaloniaFact]
    public void PreviewHasAPlan_NotCompared_RunGetsIt()
    {
        var plan = new List<FileTransfer> { new("a.txt", SyncAction.CopyToRight) };
        _view.Plan = plan;

        _ = Start(Runner(), NewJob());

        Assert.Empty(_rclone.Compared);
        Assert.Same(plan, _rclone.Runs.Single().Plan);
    }

    [AvaloniaFact]
    public void NoPreviewPlan_ComparedFirst_KeptAsPreview_RunGetsItsPlan()
    {
        var job = NewJob();

        _ = Start(Runner(), job);

        Assert.Equal(@"C:\Docs", Assert.Single(_rclone.Compared).Source);
        Assert.Same(_rclone.Items, _view.Previews.Single(p => p.Job == job).Items);
        Assert.Equal(SyncActions.Plan(_rclone.Items, SyncMode.Sync), _rclone.Runs.Single().Plan);
    }

    [AvaloniaFact]
    public void Bisync_NotCompared_RcloneBisyncDecides_ItsWorkingFolderInTheDataFolder()
    {
        var job = NewJob();
        job.Definition.Mode = SyncMode.Bisync;

        _ = Start(Runner(), job);

        Assert.Empty(_rclone.Compared);
        var run = _rclone.Runs.Single();
        Assert.Null(run.Plan);
        Assert.Equal(JobStore.BisyncWorkDir(_folder, job.Definition.Id, job.Definition.Source, job.Definition.Destination), run.Job.BisyncWorkDir);
    }

    [AvaloniaFact]
    public void RcloneCannotCompare_NoPlan_RcloneDecides()
    {
        _rclone = new FakeRclone { CanCompare = false };

        _ = Start(Runner(), NewJob());

        Assert.Empty(_view.Previews);
        Assert.Null(_rclone.Runs.Single().Plan);
    }

    [AvaloniaFact]
    public void StoppedWhileComparing_Cancelled_NotRun()
    {
        _rclone.CompareHold = new TaskCompletionSource();
        var runner = Runner();
        var job = NewJob();
        var run = Start(runner, job);

        runner.Stop(job);
        Dispatcher.UIThread.RunJobs();

        Assert.True(run.IsCompleted);
        Assert.Empty(_rclone.Runs);
        Assert.Equal(RunResult.Interrupted, job.RunState.History.Single().Result);
        Assert.Equal((job, false), _view.Ended.Single());
    }

    [AvaloniaFact]
    public void ComparisonFails_FailedWithRclonesMessage_NotRun()
    {
        _rclone.CompareError = "dossier introuvable";
        var job = NewJob();

        var run = Start(Runner(), job);

        Assert.True(run.IsCompleted);
        Assert.Empty(_rclone.Runs);
        Assert.Equal(RunResult.Error, job.RunState.History.Single().Result);
        Assert.Equal("dossier introuvable", job.RunState.History.Single().Message);
    }

    // ------------------------------------------------------------------ Progress and outcome

    [AvaloniaFact]
    public void Start_JobRunningAndShown()
    {
        var job = NewJob();

        _ = Start(Runner(), job);

        Assert.Equal(JobStatus.Running, job.RunState.Status);
        Assert.Equal(Now, job.RunState.StartedAt);
        Assert.Contains(job, _view.Changed);
    }

    [AvaloniaFact]
    public void AlreadyRunning_SecondRunDoesNothing()
    {
        var runner = Runner();
        var job = NewJob();
        _ = Start(runner, job);

        var second = Start(runner, job);

        Assert.True(second.IsCompleted);
        Assert.Single(_rclone.Runs);
    }

    [AvaloniaFact]
    public void Report_RecordedInTheRunState_ThenShown()
    {
        var job = NewJob();
        _ = Start(Runner(), job);
        _view.Changed.Clear();

        _rclone.Runs[0].Report(250, 1_000, "2026/12/10 14:05:31 INFO  : a.txt: Copied (new)");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(25, job.RunState.Progress);
        Assert.Contains("a.txt: Copied", job.RunState.Log);
        Assert.Equal([job], _view.Changed);
        var (shownJob, report, now) = _view.Reports.Single();
        Assert.Same(job, shownJob);
        Assert.Equal(250, report.Stats!.BytesDone);
        Assert.Equal(Now, now);
    }

    [AvaloniaFact]
    public void Completed_InTheHistory_RunEndedCompleted()
    {
        var job = NewJob();
        var run = Start(Runner(), job);

        End(run, new RunOutcome(RunOutcomeKind.Completed));

        Assert.Equal(JobStatus.Success, job.RunState.Status);
        Assert.Equal(RunResult.Success, job.RunState.History.Single().Result);
        Assert.Equal((job, true), _view.Ended.Single());
    }

    [AvaloniaFact]
    public void Stopped_CancelledInTheHistory_RunEndedNotCompleted()
    {
        var runner = Runner();
        var job = NewJob();
        var run = Start(runner, job);

        runner.Stop(job);
        Dispatcher.UIThread.RunJobs();

        Assert.True(run.IsCompleted);
        Assert.Equal(RunResult.Interrupted, job.RunState.History.Single().Result);
        Assert.Equal((job, false), _view.Ended.Single());
    }

    [AvaloniaFact]
    public void Stop_JobNotRunning_NothingHappens()
    {
        Runner().Stop(NewJob());

        Assert.Empty(_view.Ended);
    }

    [AvaloniaFact]
    public void ReportsHandledBeforeTheEnd()
    {
        // The run ends at once, before its report is handled: the report still comes before the outcome
        _rclone = new FakeRclone { Immediate = progress =>
        {
            progress.Report(new RunProgress(new RunStats(1_000, 1_000, 0, null), []));
            return new RunOutcome(RunOutcomeKind.Completed);
        } };
        var job = NewJob();

        var run = Start(Runner(), job);

        Assert.True(run.IsCompleted);
        Assert.Single(_view.Reports);
        Assert.Equal(1_000, job.RunState.History.Single().Bytes);
    }

    [AvaloniaFact]
    public void CanResume_StatisticsOfTheStoppedRunGoOn()
    {
        var job = NewJob();
        job.RunState.Stats = new RunStats(400, 1_000, 0, null);
        _view.Resumes = true;

        _ = Start(Runner(), job);

        Assert.Equal(400, job.RunState.BytesBefore);
        Assert.Equal(400, job.RunState.Stats!.BytesDone);
    }

    [AvaloniaFact]
    public void CannotResume_StatisticsFromZero()
    {
        var job = NewJob();
        job.RunState.Stats = new RunStats(400, 1_000, 0, null);

        _ = Start(Runner(), job);

        Assert.Equal(0, job.RunState.BytesBefore);
        Assert.Null(job.RunState.Stats);
    }

    // ------------------------------------------------------------------ Log file

    [AvaloniaFact]
    public void LogFile_InTheJobsLogsFolder_NamedAfterTheStart_LogWrittenAsItGrows()
    {
        var job = NewJob();
        var run = Start(Runner(), job);
        var path = Path.Combine(JobLogsFolder(job), "2026-12-10_14-05-30.log");

        Assert.Equal(path, job.RunState.LogFile);
        _rclone.Runs[0].Report(250, 1_000, "2026/12/10 14:05:31 INFO  : a.txt: Copied (new)");
        Dispatcher.UIThread.RunJobs();
        End(run, new RunOutcome(RunOutcomeKind.Completed));

        Assert.Equal(path, job.RunState.History.Single().LogFile);
        Assert.Contains("a.txt: Copied", File.ReadAllText(path));
    }

    [AvaloniaFact]
    public void LogsFolder_ReadFromTheSettingsAtEachRun()
    {
        var runner = Runner();
        var job = NewJob();
        _settings.LogsFolder = Path.Combine(_folder, "ailleurs");

        var run = Start(runner, job);
        End(run, new RunOutcome(RunOutcomeKind.Completed));

        Assert.StartsWith(Path.Combine(_folder, "ailleurs"), job.RunState.History.Single().LogFile);
    }

    [AvaloniaFact]
    public void LogFileCannotBeCreated_SaidInTheLog_RunGoesOn()
    {
        // The logs folder is a file: the log file cannot be created there
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "logs"), "");
        var job = NewJob();

        _ = Start(Runner(), job);

        Assert.Null(job.RunState.LogFile);
        Assert.Contains("fichier journal non enregistré", job.RunState.Log);
        Assert.Single(_rclone.Runs);
    }

    [AvaloniaFact]
    public void RunEnds_OnlyTheLatestLogsOfTheJobKept()
    {
        var job = NewJob();
        _settings.LogsToKeep = 2;
        Directory.CreateDirectory(JobLogsFolder(job));
        for (var i = 1; i <= 3; i++)
        {
            var old = Path.Combine(JobLogsFolder(job), $"old-{i}.log");
            File.WriteAllText(old, "ancien");
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-10 + i));
        }

        var run = Start(Runner(), job);
        End(run, new RunOutcome(RunOutcomeKind.Completed));

        Assert.Equal(new[] { "2026-12-10_14-05-30.log", "old-3.log" }.Order(),
            Directory.GetFiles(JobLogsFolder(job)).Select(Path.GetFileName).Order());
    }

    /// <summary>The screen, as JobRunner sees it: what it was asked, recorded; the preview plan and "Reprendre" set by the test.</summary>
    private sealed class FakeJobRunView : IJobRunView
    {
        /// <summary>The preview's plan; a comparison shown as preview replaces it with its default plan.</summary>
        public IReadOnlyList<FileTransfer>? Plan { get; set; }
        public bool Resumes { get; set; }
        public List<(BackupJob Job, IReadOnlyList<CompareItem> Items)> Previews { get; } = new();
        public List<BackupJob> Changed { get; } = new();
        public List<(BackupJob Job, RunProgress Report, DateTime Now)> Reports { get; } = new();
        public List<(BackupJob Job, bool Completed)> Ended { get; } = new();

        public bool CanResume(BackupJob job) => Resumes;

        public IReadOnlyList<FileTransfer>? PreviewPlan(BackupJob job) => Plan;

        public void ShowPreview(BackupJob job, IReadOnlyList<CompareItem> items)
        {
            Previews.Add((job, items));
            Plan = SyncActions.Plan(items, job.Definition.Mode);
        }

        public void JobChanged(BackupJob job) => Changed.Add(job);

        public void ShowRunProgress(BackupJob job, RunProgress report, DateTime now) => Reports.Add((job, report, now));

        public void RunEnded(BackupJob job, bool completed) => Ended.Add((job, completed));
    }
}
