using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

/// <summary>RcloneCli.RunAsync with a plan: one rclone command per kind of action, on the plan's files.</summary>
public sealed class RcloneCliPlanTests : RcloneCliTestBase
{
    // The list of files (or the filter rules of rmdirs) each launch was given (read when it starts: the run deletes it afterwards)
    private readonly List<string[]> _lists = new();

    public RcloneCliPlanTests()
    {
        _runner.OnStart = process =>
        {
            lock (_lists) _lists.Add(File.ReadAllLines(ListOf(process)));
        };
    }

    private static string ListOf(FakeRcloneProcess process)
    {
        var args = process.Arguments.ToList();
        return args[args.IndexOf(args.Contains("--files-from-raw") ? "--files-from-raw" : "--filter-from") + 1];
    }

    private static string Done(string path, string what = "Copied (new)") => $"2026/12/10 14:05:31 INFO  : {path}: {what}";

    /// <summary>The arguments of a plan step, with the list file each launch was actually given.</summary>
    private static List<string> StepArguments(SyncAction action, FakeRcloneProcess process) =>
        RcloneCommandLine.PlanArguments(Job, action, process.Arguments[process.Arguments.ToList().IndexOf("--files-from-raw") + 1]);

    [Fact]
    public async Task OneCommandPerKindOfAction_CopiesThenDeletions_OnTheirFiles()
    {
        var rclone = await Ready();
        List<FileTransfer> plan =
        [
            new("vieux.txt", SyncAction.DeleteRight), new("a.txt", SyncAction.CopyToRight),
            new("b.txt", SyncAction.CopyToLeft), new("c.txt", SyncAction.CopyToRight), new("d.txt", SyncAction.DeleteLeft),
        ];

        var run = rclone.RunAsync(Job, plan, new Reports(), Token);
        for (var number = 1; number <= 4; number++) (await Launch(number)).Exit(0);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0), await run);
        Assert.Equal(
            [StepArguments(SyncAction.CopyToRight, _runner.Started[0]), StepArguments(SyncAction.CopyToLeft, _runner.Started[1]),
             StepArguments(SyncAction.DeleteRight, _runner.Started[2]), StepArguments(SyncAction.DeleteLeft, _runner.Started[3])],
            _runner.Started.Select(p => p.Arguments.ToList()));
        Assert.Equal([["a.txt", "c.txt"], ["b.txt"], ["vieux.txt"], ["d.txt"]], _lists);
    }

    [Fact]
    public async Task ListWrittenInUtf8WithoutBom_DeletedAfterwards()
    {
        var rclone = await Ready();
        byte[]? bytes = null;
        _runner.OnStart = process =>
        {
            bytes = File.ReadAllBytes(process.Arguments[process.Arguments.ToList().IndexOf("--files-from-raw") + 1]);
            process.Exit(0);
        };

        await rclone.RunAsync(Job, [new FileTransfer("été/ç a.txt", SyncAction.CopyToRight)], new Reports(), Token);

        Assert.Equal(System.Text.Encoding.UTF8.GetBytes("été/ç a.txt" + Environment.NewLine), bytes);
        Assert.Empty(Directory.GetFiles(ListsFolder));
    }

    [Fact]
    public async Task FilesReportedAsRcloneDoesThem_WithTheirAction()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var run = rclone.RunAsync(Job, [new("a.txt", SyncAction.CopyToRight), new("vieux.txt", SyncAction.DeleteRight)], reports, Token);
        var copy = await Launch(1);
        copy.Log(Done("a.txt"), Done("autre.txt"), "2026/12/10 14:05:31 INFO  : sous: Set directory modification time (using DirSetModTime)");
        copy.Exit(0);
        var delete = await Launch(2);
        delete.Log(Done("vieux.txt", "Deleted"));
        delete.Exit(0);
        await run;

        // autre.txt: not a file of the plan
        Assert.Equal([new FileTransfer("a.txt", SyncAction.CopyToRight), new FileTransfer("vieux.txt", SyncAction.DeleteRight)], reports.Files);
        Assert.Contains(Done("autre.txt"), reports.Lines);
    }

    [Fact]
    public async Task EachLaunchLogsItsCommand()
    {
        var rclone = await Ready();
        var reports = new Reports();
        _runner.OnStart += process => process.Exit(0);

        await rclone.RunAsync(Job, [new("a.txt", SyncAction.CopyToRight), new("b.txt", SyncAction.DeleteRight)], reports, Token);

        Assert.Equal(_runner.Started.Select(p => CommandLogLine(p.Arguments)), reports.Lines);
    }

    [Fact]
    public async Task EmptyPlan_NothingStarted_Completed()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var outcome = await rclone.RunAsync(Job, [], reports, Token);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Completed), outcome);
        Assert.Empty(_runner.Started);
        Assert.Equal(["2026/12/10 14:05:30 NOTICE: There was nothing to transfer"], reports.Lines);
    }

    [Fact]
    public async Task OnlyNothingToDo_NothingStarted()
    {
        var rclone = await Ready();

        await rclone.RunAsync(Job, [new("a.txt", SyncAction.Skip), new("b.txt", SyncAction.None)], new Reports(), Token);

        Assert.Empty(_runner.Started);
    }

    [Fact]
    public async Task AStepFails_RunFailedWithItsError_NextStepsNotStarted()
    {
        var rclone = await Ready();

        var run = rclone.RunAsync(Job, [new("a.txt", SyncAction.CopyToRight), new("b.txt", SyncAction.DeleteRight)], new Reports(), Token);
        var copy = await Launch(1);
        copy.Log("2026/12/10 14:05:31 ERROR : a.txt: Failed to copy: permission denied");
        copy.Exit(1);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Failed, Message: "a.txt: Failed to copy: permission denied", ExitCode: 1), await run);
        Assert.Single(_runner.Started);
    }

    [Fact]
    public async Task Stopped_Cancelled_Killed_NextStepsNotStarted()
    {
        var rclone = await Ready();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var run = rclone.RunAsync(Job, [new("a.txt", SyncAction.CopyToRight), new("b.txt", SyncAction.DeleteRight)], new Reports(), stop.Token);
        var copy = await Launch(1);
        stop.Cancel();

        Assert.Equal(new RunOutcome(RunOutcomeKind.Cancelled), await run);
        Assert.True(copy.IsKilled);
        Assert.Single(_runner.Started);
    }

    // ------------------------------------------------------------------ Emptied folders

    [Fact]
    public async Task EmptiedFolders_RmdirsAfterAllTheFiles_OnTheirSide()
    {
        var rclone = await Ready();
        List<FileTransfer> plan =
        [
            new("ok/film.mp4", SyncAction.DeleteRight), new("a.txt", SyncAction.CopyToRight), new("l/x.txt", SyncAction.DeleteLeft),
            FileTransfer.Folder("ok", SyncAction.DeleteRight), FileTransfer.Folder("x[1]", SyncAction.DeleteRight), FileTransfer.Folder("l", SyncAction.DeleteLeft),
        ];

        var run = rclone.RunAsync(Job, plan, new Reports(), Token);
        for (var number = 1; number <= 5; number++) (await Launch(number)).Exit(0);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0), await run);
        var started = _runner.Started;
        Assert.Equal(["copy", "delete", "delete", "rmdirs", "rmdirs"], started.Select(p => p.Arguments[0]));
        Assert.Equal(RcloneCommandLine.RmdirsArguments(Job, SyncAction.DeleteRight, ListOf(started[3])), started[3].Arguments);
        Assert.Equal(RcloneCommandLine.RmdirsArguments(Job, SyncAction.DeleteLeft, ListOf(started[4])), started[4].Arguments);
        Assert.Equal([["a.txt"], ["ok/film.mp4"], ["l/x.txt"], ["+ /ok/**", @"+ /x\[1\]/**", "- **"], ["+ /l/**", "- **"]], _lists);
        Assert.Empty(Directory.GetFiles(ListsFolder));
    }

    [Fact]
    public async Task OnlyFolders_OnlyRmdirs()
    {
        // A stopped run had done every file, not the folders yet
        var rclone = await Ready();

        var run = rclone.RunAsync(Job, [FileTransfer.Folder("ok", SyncAction.DeleteRight)], new Reports(), Token);
        (await Launch(1)).Exit(0);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0), await run);
        Assert.Equal("rmdirs", Process.Arguments[0]);
    }

    [Fact]
    public async Task AFileStepFails_FoldersNotRemoved()
    {
        var rclone = await Ready();

        var run = rclone.RunAsync(Job, [new("ok/a.txt", SyncAction.DeleteRight), FileTransfer.Folder("ok", SyncAction.DeleteRight)], new Reports(), Token);
        (await Launch(1)).Exit(1);

        Assert.Equal(RunOutcomeKind.Failed, (await run).Kind);
        Assert.Single(_runner.Started);
    }

    [Fact]
    public async Task RmdirsFails_RunFailedWithItsError()
    {
        var rclone = await Ready();

        var run = rclone.RunAsync(Job, [FileTransfer.Folder("ok", SyncAction.DeleteRight)], new Reports(), Token);
        var rmdirs = await Launch(1);
        rmdirs.Log("2026/12/10 14:05:31 ERROR : ok: Failed to rmdir: access denied");
        rmdirs.Exit(1);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Failed, Message: "ok: Failed to rmdir: access denied", ExitCode: 1), await run);
    }

    // ------------------------------------------------------------------ Empty folders

    [Fact]
    public async Task EmptyFolders_CreatedAfterTheFiles_ThenRemoved()
    {
        var rclone = await Ready();
        List<FileTransfer> plan =
        [
            new("a.txt", SyncAction.CopyToRight), FileTransfer.Folder("vide", SyncAction.CopyToRight),
            FileTransfer.Folder("ancien", SyncAction.DeleteRight), FileTransfer.Folder("Photos/2020", SyncAction.CopyToRight),
            FileTransfer.Folder("ici", SyncAction.CopyToLeft),
        ];

        var run = rclone.RunAsync(Job, plan, new Reports(), Token);
        for (var number = 1; number <= 4; number++) (await Launch(number)).Exit(0);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0), await run);
        var started = _runner.Started;
        Assert.Equal(RcloneCommandLine.MkdirArguments(Job, SyncAction.CopyToRight, ListOf(started[1])), started[1].Arguments);
        Assert.Equal(RcloneCommandLine.MkdirArguments(Job, SyncAction.CopyToLeft, ListOf(started[2])), started[2].Arguments);
        Assert.Equal(RcloneCommandLine.RmdirsArguments(Job, SyncAction.DeleteRight, ListOf(started[3])), started[3].Arguments);
        Assert.Equal([["a.txt"], ["+ /vide/", "+ /Photos/", "+ /Photos/2020/", "- **"], ["+ /ici/", "- **"], ["+ /ancien/**", "- **"]], _lists);
        Assert.Empty(Directory.GetFiles(ListsFolder));
    }

    [Fact]
    public async Task Folders_ReportedAsRcloneDoesThem_OnceEach_TheirParentsNot()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var run = rclone.RunAsync(Job, [FileTransfer.Folder("Photos/2020", SyncAction.CopyToRight), FileTransfer.Folder("ancien", SyncAction.DeleteRight)],
            reports, Token);
        var mkdir = await Launch(1);
        // rclone creates the parent too (already there or not), and names a folder without its final "/"
        mkdir.Log(Done("Photos", "Made directory with metadata (mtime=2026-12-10 14:05:31 +0100 CET)"),
            Done("Photos/2020", "Made directory with metadata (mtime=2026-12-10 14:05:31 +0100 CET)"),
            Done("Photos/2020", "Made directory with metadata (mtime=2026-12-10 14:05:31 +0100 CET)"));
        mkdir.Exit(0);
        var rmdirs = await Launch(2);
        rmdirs.Log(Done("ancien/sous", "Removing directory"), Done("ancien", "Removing directory"));
        rmdirs.Exit(0);
        await run;

        Assert.Equal([FileTransfer.Folder("Photos/2020", SyncAction.CopyToRight), FileTransfer.Folder("ancien", SyncAction.DeleteRight)], reports.Files);
    }

    [Fact]
    public async Task CreatingFails_FoldersNotRemoved_RunFailed()
    {
        var rclone = await Ready();

        var run = rclone.RunAsync(Job, [FileTransfer.Folder("vide", SyncAction.CopyToRight), FileTransfer.Folder("ancien", SyncAction.DeleteRight)],
            new Reports(), Token);
        (await Launch(1)).Exit(1);

        Assert.Equal(RunOutcomeKind.Failed, (await run).Kind);
        Assert.Single(_runner.Started);
    }
}
