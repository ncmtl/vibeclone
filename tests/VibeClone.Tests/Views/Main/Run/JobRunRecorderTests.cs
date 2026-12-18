using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.Run;

namespace VibeClone.Tests.Views.Main.Run;

public class JobRunRecorderTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 14, 5, 30);

    private static BackupJob NewJob() =>
        new(new JobDefinition { Name = "Docs", Source = @"C:\Docs", Destination = "nas:docs", Mode = SyncMode.Sync, Transfers = 4 });

    private static JobRunState Running(double progress = 0, DateTime? startedAt = null) =>
        new() { Status = JobStatus.Running, Progress = progress, StartedAt = startedAt ?? Now.AddSeconds(-16) };

    private static RunProgress Report(long done, params string[] lines) =>
        new(new RunStats(done, 1_000, 2_000_000, TimeSpan.FromSeconds(30)), lines);

    // ------------------------------------------------------------------ Log file

    [Fact]
    public void LogFileFailed_OneLineInTheLog_PathAndReason_StatusUnchanged()
    {
        var run = Running();
        run.Log = "ligne\n";

        JobRunRecorder.LogFileFailed(run, @"D:\logs\x.log", "Accès refusé.", Now);

        Assert.Equal("ligne\n2026/12/10 14:05:30 NOTICE: fichier journal non enregistré (D:\\logs\\x.log) : Accès refusé.\n", run.Log);
        Assert.Equal(JobStatus.Running, run.Status);
    }

    // ------------------------------------------------------------------ Start

    [Fact]
    public void Start_RunningFromZero_PreviousLogCleared()
    {
        var job = NewJob();
        job.RunState.Progress = 55;
        job.RunState.Stats = new RunStats(1, 2, 3, null);
        job.RunState.FilesDone = 7;
        job.RunState.Log = "exécution précédente\n";

        Assert.True(JobRunRecorder.Start(job, Now));

        Assert.Equal(JobStatus.Running, job.RunState.Status);
        Assert.Equal(Now, job.RunState.StartedAt);
        Assert.Equal(0, job.RunState.Progress);
        Assert.Null(job.RunState.Stats);
        Assert.Equal(0, job.RunState.FilesDone);
        Assert.Equal("", job.RunState.Log);
    }

    [Fact]
    public void Start_Resumes_GoesOnFromTheStoppedRun()
    {
        var job = NewJob();
        job.RunState.Status = JobStatus.Warning;
        job.RunState.Progress = 40;
        job.RunState.Stats = new RunStats(400, 1_000, 3_000, TimeSpan.FromSeconds(9));
        job.RunState.FilesDone = 7;

        Assert.True(JobRunRecorder.Start(job, Now, resumes: true));

        Assert.Equal(400, job.RunState.BytesBefore);
        Assert.Equal(40, job.RunState.Progress);
        Assert.Equal(new RunStats(400, 1_000, 0, null), job.RunState.Stats);   // no speed nor time left yet
        Assert.Equal(0, job.RunState.FilesDone);
    }

    [Fact]
    public void Start_ResumesWithoutStatistics_FromZero()
    {
        var job = NewJob();
        job.RunState.Progress = 40;

        JobRunRecorder.Start(job, Now, resumes: true);

        Assert.Equal(0, job.RunState.BytesBefore);
        Assert.Equal(0, job.RunState.Progress);
    }

    [Fact]
    public void Start_NewRunAfterAResumedOne_BytesBeforeForgotten()
    {
        var job = NewJob();
        job.RunState.BytesBefore = 400;
        job.RunState.Stats = new RunStats(900, 1_000, 0, null);

        JobRunRecorder.Start(job, Now);

        Assert.Equal(0, job.RunState.BytesBefore);
        Assert.Null(job.RunState.Stats);
    }

    [Fact]
    public void Report_ResumedRun_BytesBeforeAdded()
    {
        var run = Running(40);
        run.BytesBefore = 400;

        JobRunRecorder.Report(run, new RunProgress(new RunStats(300, 600, 2_000, TimeSpan.FromSeconds(5)), []));

        Assert.Equal(new RunStats(700, 1_000, 2_000, TimeSpan.FromSeconds(5)), run.Stats);
        Assert.Equal(70, run.Progress, 3);
    }

    [Fact]
    public void Report_ResumedRun_TotalNotKnownYet_PreviousFiguresKept()
    {
        var run = Running(40);
        run.BytesBefore = 400;
        run.Stats = new RunStats(400, 1_000, 0, null);

        JobRunRecorder.Report(run, new RunProgress(new RunStats(0, 0, 0, null), ["ligne"]) { Files = [new("a.txt", SyncAction.DeleteRight)] });

        Assert.Equal(new RunStats(400, 1_000, 0, null), run.Stats);
        Assert.Equal(40, run.Progress);
        Assert.Equal(1, run.FilesDone);
        Assert.Equal("ligne\n", run.Log);
    }

    [Fact]
    public void Finish_ResumedRun_OwnBytesInHistory()
    {
        var run = Running(40);
        run.BytesBefore = 400;
        JobRunRecorder.Report(run, Report(300));   // 300 of the 1 000 left

        JobRunRecorder.Finish(run, new RunOutcome(RunOutcomeKind.Cancelled), Now);

        Assert.Equal(300, run.History.Single().Bytes);
        Assert.Equal(700, run.Stats!.BytesDone);   // kept for the next "Reprendre"
    }

    [Fact]
    public void Start_AlreadyRunning_NothingChanges()
    {
        var job = NewJob();
        job.RunState.Status = JobStatus.Running;
        job.RunState.Progress = 30;
        job.RunState.Log = "log";

        Assert.False(JobRunRecorder.Start(job, Now));

        Assert.Equal(30, job.RunState.Progress);
        Assert.Equal("log", job.RunState.Log);
    }

    // ------------------------------------------------------------------ Report

    [Fact]
    public void Report_StatsPercentAndLogLines()
    {
        var run = Running();
        run.Log = "début\n";

        JobRunRecorder.Report(run, Report(250, "ligne 1", "ligne 2"));

        Assert.Equal(25, run.Progress);
        Assert.Equal(250, run.Stats!.BytesDone);
        Assert.Equal("début\nligne 1\nligne 2\n", run.Log);
    }

    [Fact]
    public void Report_FilesProcessed_AddedUp()
    {
        var run = Running();

        JobRunRecorder.Report(run, Report(100) with { Files = [new("a.txt", SyncAction.CopyToRight)] });
        JobRunRecorder.Report(run, Report(200));
        JobRunRecorder.Report(run, Report(300) with { Files = [new("b.txt", SyncAction.DeleteRight), new("c.txt", SyncAction.CopyToLeft)] });

        Assert.Equal(3, run.FilesDone);
    }

    [Fact]
    public void Report_AfterTheEnd_Ignored()
    {
        // Progress<T> posts its reports: one may arrive after the outcome.
        var run = new JobRunState { Status = JobStatus.Success, Progress = 100, Log = "fin\n" };

        JobRunRecorder.Report(run, Report(250, "tard"));

        Assert.Equal(100, run.Progress);
        Assert.Null(run.Stats);
        Assert.Equal("fin\n", run.Log);
    }

    // ------------------------------------------------------------------ Finish

    [Fact]
    public void Finish_Completed_SuccessRecordedWithDurationFilesBytesAndExitCode()
    {
        var run = Running();
        var older = new JobRunRecord { Ended = Now.AddDays(-1), Result = RunResult.Error };
        run.History.Add(older);
        JobRunRecorder.Report(run, Report(1_000) with { Files = [new("a.txt", SyncAction.CopyToRight), new("b.txt", SyncAction.DeleteRight)] });

        JobRunRecorder.Finish(run, new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0), Now);

        Assert.Equal(JobStatus.Success, run.Status);
        Assert.Equal(Now, run.LastRun);
        Assert.Null(run.StartedAt);
        Assert.EndsWith("NOTICE: terminé, 0 erreur\n", run.Log);
        Assert.Equal(
        [
            new JobRunRecord
            {
                Ended = Now, Duration = TimeSpan.FromSeconds(16), Result = RunResult.Success, Files = 2, Bytes = 1_000,
                Percent = 100, ExitCode = 0,
            },
            older,
        ], run.History);
    }

    [Theory]
    [InlineData(1, "1 erreur")]
    [InlineData(3, "3 erreurs")]
    public void Finish_CompletedWithErrors_Warning(int errors, string text)
    {
        var run = Running(100);

        JobRunRecorder.Finish(run, new RunOutcome(RunOutcomeKind.Completed, errors), Now);

        Assert.Equal(JobStatus.Warning, run.Status);
        Assert.EndsWith($"NOTICE: terminé, {text}\n", run.Log);
        var record = run.History.Single();
        Assert.Equal(RunResult.Warning, record.Result);
        Assert.Equal(errors, record.Errors);
    }

    [Fact]
    public void Finish_Cancelled_InterruptedWithHowFarItWent_NoExitCode()
    {
        var run = Running();
        JobRunRecorder.Report(run, Report(424) with { Files = [new("a.txt", SyncAction.CopyToRight)] });

        JobRunRecorder.Finish(run, new RunOutcome(RunOutcomeKind.Cancelled), Now);

        Assert.Equal(JobStatus.Warning, run.Status);
        Assert.EndsWith("NOTICE: interrompu par l'utilisateur\n", run.Log);
        var record = run.History.Single();
        Assert.Equal(RunResult.Interrupted, record.Result);
        Assert.Equal(42.4, record.Percent, 3);
        Assert.Equal(1, record.Files);
        Assert.Equal(424, record.Bytes);
        Assert.Null(record.ExitCode);
        Assert.Null(record.Message);
    }

    [Fact]
    public void Finish_Failed_ErrorWithRcloneMessageAndExitCode()
    {
        var run = Running(10);

        JobRunRecorder.Finish(run, new RunOutcome(RunOutcomeKind.Failed, Message: "directory not found", ExitCode: 3), Now);

        Assert.Equal(JobStatus.Error, run.Status);
        Assert.EndsWith("ERROR : directory not found\n", run.Log);
        var record = run.History.Single();
        Assert.Equal(RunResult.Error, record.Result);
        Assert.Equal("directory not found", record.Message);
        Assert.Equal(3, record.ExitCode);
        Assert.Equal(0, record.Files);
        Assert.Equal(0, record.Bytes);   // no statistics received
    }

    [Fact]
    public void Finish_FailedWithoutMessage_Echec()
    {
        var run = Running();

        JobRunRecorder.Finish(run, new RunOutcome(RunOutcomeKind.Failed), Now);

        Assert.EndsWith("ERROR : échec\n", run.Log);
        Assert.Equal("échec", run.History.Single().Message);
    }

    [Fact]
    public void Finish_LogFileInTheRecord()
    {
        var run = Running();
        run.LogFile = @"D:\logs\run.log";

        JobRunRecorder.Finish(run, new RunOutcome(RunOutcomeKind.Completed), Now);

        Assert.Equal(@"D:\logs\run.log", run.History.Single().LogFile);
    }

    [Fact]
    public void Start_PreviousLogFileForgotten()
    {
        var job = NewJob();
        job.RunState.LogFile = @"D:\logs\old.log";

        JobRunRecorder.Start(job, Now);

        Assert.Null(job.RunState.LogFile);
    }

    [Fact]
    public void Finish_NoStartTime_NoDuration()
    {
        var run = Running();
        run.StartedAt = null;

        JobRunRecorder.Finish(run, new RunOutcome(RunOutcomeKind.Completed), Now);

        Assert.Null(run.History.Single().Duration);
    }

    [Fact]
    public void Finish_NotRunning_NothingChanges()
    {
        var run = new JobRunState { Status = JobStatus.Never };

        JobRunRecorder.Finish(run, new RunOutcome(RunOutcomeKind.Completed), Now);

        Assert.Equal(JobStatus.Never, run.Status);
        Assert.Empty(run.History);
        Assert.Empty(run.Log);
    }
}
