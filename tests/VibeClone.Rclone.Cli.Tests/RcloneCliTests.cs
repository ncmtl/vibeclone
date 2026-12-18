using System.ComponentModel;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

/// <summary>RcloneCli: capabilities, command, detection, and runs without a plan.</summary>
public sealed class RcloneCliTests : RcloneCliTestBase
{
    // ------------------------------------------------------------------ Capabilities, command, detection

    [Fact]
    public void NotAMock_ComparesAndRuns()
    {
        var rclone = Rclone();

        Assert.False(rclone.IsMock);
        Assert.True(rclone.CanCompare);
        Assert.True(rclone.CanRun);
    }

    [Fact]
    public void CommandLine_TheJobsRcloneCommand()
    {
        Assert.Equal(RcloneCommandLine.Format(Job), Rclone().CommandLine(Job));
    }

    [Fact]
    public async Task DetectsWithTheDetector()
    {
        Executable(RcloneLocator.ExecutableName);

        var info = await Rclone().DetectAsync(null, Token);

        Assert.True(info.IsReady);
        Assert.Equal(new Version(1, 70, 0), info.Version);
    }

    // ------------------------------------------------------------------ Run

    [Fact]
    public async Task Run_StartsTheDetectedExecutable_WithTheJobsArguments()
    {
        var rclone = await Ready();
        _runner.OnStart = process => process.Exit(0);

        await rclone.RunAsync(Job, null, new Reports(), Token);

        Assert.Equal(Executable(), Process.Executable);
        Assert.Equal(RcloneCommandLine.BuildArguments(Job), Process.Arguments);
    }

    [Fact]
    public async Task Run_CommandFirst_ThenRclonesLines_Completed()
    {
        var rclone = await Ready();
        _runner.OnStart = process =>
        {
            process.Log("2026/12/10 14:05:31 INFO  : a.txt: Copied (new)");
            process.Exit(0);
        };
        var reports = new Reports();

        var outcome = await rclone.RunAsync(Job, null, reports, Token);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0), outcome);
        Assert.Equal(
            [$"2026/12/10 14:05:30 NOTICE: {RcloneCommandLine.Format(Job)}", "2026/12/10 14:05:31 INFO  : a.txt: Copied (new)"],
            reports.Lines);
    }

    [Fact]
    public async Task Run_LinesReportedAsTheyCome_EndsWhenTheProcessEnds()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var run = rclone.RunAsync(Job, null, reports, Token);
        Process.Log("2026/12/10 14:05:31 INFO  : a.txt: Copied (new)");

        Assert.Equal(2, reports.Lines.Count);
        Assert.False(run.IsCompleted);

        Process.Exit(0);
        Assert.Equal(RunOutcomeKind.Completed, (await run).Kind);
    }

    [Fact]
    public async Task Run_ExitCode_FailedWithRclonesLastError()
    {
        var rclone = await Ready();
        _runner.OnStart = process =>
        {
            process.Log(
                "2026/12/10 14:05:31 ERROR : a.txt: permission denied",
                "2026/12/10 14:05:32 ERROR : b.txt: disk full",
                "2026/12/10 14:05:33 INFO  : c.txt: Copied (new)");
            process.Exit(3);
        };

        var outcome = await rclone.RunAsync(Job, null, new Reports(), Token);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Failed, Message: "b.txt: disk full", ExitCode: 3), outcome);
    }

    [Fact]
    public async Task Run_ExitCodeWithoutErrorLine_FailedWithTheCode()
    {
        var rclone = await Ready();
        _runner.OnStart = process => process.Exit(7);

        var outcome = await rclone.RunAsync(Job, null, new Reports(), Token);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Failed, Message: RcloneCliMessages.ExitCode(7), ExitCode: 7), outcome);
    }

    [Fact]
    public async Task Run_ErrorLinesButExitCodeZero_Completed()
    {
        var rclone = await Ready();
        _runner.OnStart = process =>
        {
            process.Log("2026/12/10 14:05:31 ERROR : a.txt: Failed to copy: retrying");
            process.Exit(0);
        };

        var outcome = await rclone.RunAsync(Job, null, new Reports(), Token);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0), outcome);
    }

    [Fact]
    public async Task Run_Stopped_CancelledAndKilled()
    {
        var rclone = await Ready();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var run = rclone.RunAsync(Job, null, new Reports(), stop.Token);
        Process.Log("2026/12/10 14:05:31 INFO  : a.txt: Copied (new)");
        stop.Cancel();

        Assert.Equal(new RunOutcome(RunOutcomeKind.Cancelled), await run);
        Assert.True(Process.IsKilled);
    }

    [Fact]
    public async Task Run_StoppedAfterTheProcessEnded_NotKilled()
    {
        var rclone = await Ready();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _runner.OnStart = process => process.Exit(0);

        var outcome = await rclone.RunAsync(Job, null, new Reports(), stop.Token);
        stop.Cancel();

        Assert.Equal(new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0), outcome);
        Assert.False(Process.IsKilled);
    }

    [Fact]
    public async Task Run_AlreadyStopped_NotStarted()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var outcome = await rclone.RunAsync(Job, null, reports, new CancellationToken(canceled: true));

        Assert.Equal(new RunOutcome(RunOutcomeKind.Cancelled), outcome);
        Assert.Empty(_runner.Started);
        Assert.Empty(reports.Lines);
    }

    [Fact]
    public async Task Run_CannotStart_FailedWithTheReason()
    {
        var rclone = await Ready();
        _runner.StartError = new Win32Exception("Accès refusé.");

        var outcome = await rclone.RunAsync(Job, null, new Reports(), Token);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Failed, Message: RcloneCliMessages.StartFailed("Accès refusé.")), outcome);
    }

    [Fact]
    public async Task Run_UnexpectedStartError_NotHidden()
    {
        var rclone = await Ready();
        _runner.StartError = new ArgumentException("bug");

        await Assert.ThrowsAsync<ArgumentException>(() => rclone.RunAsync(Job, null, new Reports(), Token));
    }

    [Fact]
    public async Task Run_NeverDetected_FailedWithoutStarting()
    {
        var reports = new Reports();

        var outcome = await Rclone().RunAsync(Job, null, reports, Token);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Failed, Message: RcloneCliMessages.NotDetected), outcome);
        Assert.Empty(reports.Lines);
        Assert.Empty(_runner.Started);
    }

    [Fact]
    public async Task Run_LastDetectionNotReady_Failed()
    {
        var rclone = await Ready();
        Assert.False((await rclone.DetectAsync(Path.Combine(_folder, "absent.exe"), Token)).IsReady);

        var outcome = await rclone.RunAsync(Job, null, new Reports(), Token);

        Assert.Equal(RcloneCliMessages.NotDetected, outcome.Message);
        Assert.Empty(_runner.Started);
    }

    [Fact]
    public async Task Run_UsesTheLastDetectionStarted_NotAnOlderOneEndingLater()
    {
        var older = Executable("ancien.exe");
        var newer = Executable("nouveau.exe");
        var olderVersion = new TaskCompletionSource<ProcessOutput>();
        _versions[older] = olderVersion.Task;
        var rclone = Rclone();
        _runner.OnStart = process => process.Exit(0);

        var olderDetection = rclone.DetectAsync(older, Token);
        await rclone.DetectAsync(newer, Token);
        olderVersion.SetResult(new ProcessOutput(0, "rclone v1.70.0"));
        await olderDetection;
        await rclone.RunAsync(Job, null, new Reports(), Token);

        Assert.Equal(newer, Process.Executable);
    }


    // ------------------------------------------------------------------ Bidirectional: rclone bisync

    private SyncRequest BisyncJob => Job with { Mode = SyncMode.Bisync, BisyncWorkDir = Path.Combine(_folder, "bisync") };

    [Fact]
    public async Task Bisync_FirstRun_Resync_Said()
    {
        var rclone = await Ready();
        _runner.OnStart = process => process.Exit(0);
        var reports = new Reports();

        await rclone.RunAsync(BisyncJob, [new FileTransfer("ignoré.txt", SyncAction.CopyToRight)], reports, Token);

        Assert.Equal(RcloneCommandLine.BuildArguments(BisyncJob, resync: true), Process.Arguments);
        Assert.Equal($"2026/12/10 14:05:30 NOTICE: {RcloneCliMessages.BisyncFirstRun}", reports.Lines[0]);
        Assert.Empty(reports.Files);
    }

    [Fact]
    public async Task Bisync_ListingsThere_NoResync_ThePlanNotUsed()
    {
        var rclone = await Ready();
        Directory.CreateDirectory(BisyncJob.BisyncWorkDir!);
        File.WriteAllText(Path.Combine(BisyncJob.BisyncWorkDir!, "s.path1.lst"), "");
        File.WriteAllText(Path.Combine(BisyncJob.BisyncWorkDir!, "s.path2.lst"), "");
        _runner.OnStart = process => process.Exit(0);
        var reports = new Reports();

        await rclone.RunAsync(BisyncJob, [new FileTransfer("a.txt", SyncAction.CopyToRight)], reports, Token);

        Assert.Equal(RcloneCommandLine.BuildArguments(BisyncJob), Process.Arguments);
        Assert.DoesNotContain(reports.Lines, l => l.Contains(RcloneCliMessages.BisyncFirstRun));
    }

    [Fact]
    public async Task Bisync_NoWorkingFolderGiven_RclonesOwn_NoResync()
    {
        var rclone = await Ready();
        _runner.OnStart = process => process.Exit(0);

        await rclone.RunAsync(Job with { Mode = SyncMode.Bisync }, null, new Reports(), Token);

        Assert.DoesNotContain("--resync", Process.Arguments);
        Assert.DoesNotContain("--workdir", Process.Arguments);
    }
}
