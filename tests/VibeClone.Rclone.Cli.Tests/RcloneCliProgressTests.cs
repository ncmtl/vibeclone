using System.Globalization;
using System.Text.Json;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

/// <summary>
/// RcloneCli.RunAsync reading rclone's JSON log ("--use-json-log --stats 1s"): messages shown as text lines,
/// statistics reported as progress (bytes, speed, time left, files in flight), added up over the commands of a plan.
/// </summary>
public sealed class RcloneCliProgressTests : RcloneCliTestBase
{
    private const string Time = "2026-12-10T14:05:31+01:00";

    /// <summary>A message of rclone's JSON log.</summary>
    private static string Message(string level, string message, string? file = null) => JsonSerializer.Serialize(
        file is null
            ? new Dictionary<string, object> { ["time"] = Time, ["level"] = level, ["msg"] = message }
            : new Dictionary<string, object> { ["time"] = Time, ["level"] = level, ["msg"] = message, ["object"] = file });

    /// <summary>A statistics report of rclone's JSON log.</summary>
    private static string Stats(long bytes, long total, double speed = 0, double? eta = null, params (string Name, long Bytes, long Size)[] transferring)
    {
        var stats = new Dictionary<string, object?> { ["bytes"] = bytes, ["totalBytes"] = total, ["speed"] = speed, ["eta"] = eta };
        if (transferring.Length > 0)
            stats["transferring"] = transferring.Select(t => new { name = t.Name, bytes = t.Bytes, size = t.Size }).ToArray();
        return JsonSerializer.Serialize(new Dictionary<string, object> { ["time"] = Time, ["level"] = "info", ["msg"] = "\nTransferred: …\n", ["stats"] = stats });
    }

    /// <summary>The text line of a message, as the run shows it (in local time).</summary>
    private static string TextLine(string level, string message)
    {
        var local = DateTimeOffset.Parse(Time, CultureInfo.InvariantCulture).LocalDateTime.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);
        return $"{local} {level}: {message}";
    }

    [Fact]
    public async Task Messages_ShownAsRclonesTextLines()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var run = rclone.RunAsync(Job, null, reports, Token);
        Process.Log(Message("info", "Copied (new)", "photos/a.jpg"), Message("notice", "Config file not found - using defaults"));
        Process.Exit(0);
        await run;

        Assert.Equal(
            [CommandLogLine(RcloneCommandLine.BuildArguments(Job)), TextLine("INFO  ", "photos/a.jpg: Copied (new)"),
             TextLine("NOTICE", "Config file not found - using defaults")],
            reports.Lines);
    }

    [Fact]
    public async Task Stats_NotInTheLog_ReportedAsProgress()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var run = rclone.RunAsync(Job, null, reports, Token);
        Process.Log(Stats(500, 2000, 100, 15, ("a.bin", 200, 400), ("b.bin", 300, 1600)));
        Process.Exit(0);
        await run;

        var report = reports.All.Last();
        Assert.Equal(new RunStats(500, 2000, 100, TimeSpan.FromSeconds(15)), report.Stats);
        Assert.Equal([new FileProgress("a.bin", 200, 400), new FileProgress("b.bin", 300, 1600)], report.Transferring);
        Assert.Empty(report.LogLines);
        Assert.Equal([CommandLogLine(RcloneCommandLine.BuildArguments(Job))], reports.Lines);
    }

    [Fact]
    public async Task BeforeAnyStats_Zero()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var run = rclone.RunAsync(Job, null, reports, Token);
        Process.Log(Message("info", "Copied (new)", "a.txt"));
        Process.Exit(0);
        await run;

        Assert.All(reports.All, r => Assert.Equal(new RunStats(0, 0, 0, null), r.Stats));
    }

    [Fact]
    public async Task LogLineAfterStats_CarriesTheLatestStats_AndTheFilesInFlight()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var run = rclone.RunAsync(Job, null, reports, Token);
        Process.Log(Stats(500, 2000, 100, 15, ("a.bin", 200, 400)), Message("info", "Set directory modification time", "sous"));
        Process.Exit(0);
        await run;

        var report = reports.All.Last();
        Assert.Equal(new RunStats(500, 2000, 100, TimeSpan.FromSeconds(15)), report.Stats);
        Assert.Equal([new FileProgress("a.bin", 200, 400)], report.Transferring);
    }

    [Fact]
    public async Task FileDone_NoLongerInFlight()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var run = rclone.RunAsync(Job, [new FileTransfer("a.bin", SyncAction.CopyToRight), new FileTransfer("b.bin", SyncAction.CopyToRight)],
            reports, Token);
        var copy = await Launch(1);
        copy.Log(Stats(500, 2000, 100, 15, ("a.bin", 400, 400), ("b.bin", 100, 1600)), Message("info", "Copied (new)", "a.bin"));
        copy.Exit(0);
        await run;

        var done = reports.All.Single(r => r.Files.Count > 0);
        Assert.Equal([new FileTransfer("a.bin", SyncAction.CopyToRight)], done.Files);
        Assert.Equal([new FileProgress("b.bin", 100, 1600)], done.Transferring);
    }

    [Fact]
    public async Task Plan_StatsAddedUpOverTheCommands_FilesInFlightForgottenBetween()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var run = rclone.RunAsync(Job, [new FileTransfer("a.bin", SyncAction.CopyToRight), new FileTransfer("b.bin", SyncAction.CopyToLeft)],
            reports, Token);
        var toRight = await Launch(1);
        toRight.Log(Stats(600, 1000, 50, 8, ("a.bin", 600, 1000)), Stats(1000, 1000, 50, 0));
        toRight.Exit(0);
        var toLeft = await Launch(2);
        toLeft.Log(Stats(100, 500, 20, 20, ("b.bin", 100, 500)));
        toLeft.Exit(0);
        await run;

        var stats = reports.All.Where(r => r.LogLines.Count == 0).Select(r => r.Stats).ToList();
        Assert.Equal(
            [new RunStats(600, 1000, 50, TimeSpan.FromSeconds(8)), new RunStats(1000, 1000, 50, TimeSpan.Zero),
             new RunStats(1100, 1500, 20, TimeSpan.FromSeconds(20))],
            stats);
        // The second command's own log line: the first command's totals, nothing in flight
        var secondCommand = reports.All.Single(r => r.LogLines.SequenceEqual([CommandLogLine(toLeft.Arguments)]));
        Assert.Equal(new RunStats(1000, 1000, 50, TimeSpan.Zero), secondCommand.Stats);
        Assert.Empty(secondCommand.Transferring);
    }

    [Fact]
    public async Task Plan_CommandStopped_NextNotCountingWhatItDidNotDo()
    {
        var rclone = await Ready();
        var reports = new Reports();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var run = rclone.RunAsync(Job, [new FileTransfer("a.bin", SyncAction.CopyToRight)], reports, stop.Token);
        (await Launch(1)).Log(Stats(300, 1000));
        stop.Cancel();

        Assert.Equal(RunOutcomeKind.Cancelled, (await run).Kind);
        Assert.Equal(new RunStats(300, 1000, 0, null), reports.All.Last().Stats);
    }

    [Fact]
    public async Task JsonErrors_FailedWithRclonesLastError()
    {
        var rclone = await Ready();

        var run = rclone.RunAsync(Job, null, new Reports(), Token);
        Process.Log(
            Message("error", "error reading source root directory: directory not found", "Local file system at //?/C:/Docs"),
            Stats(0, 0),
            Message("notice", "Failed to sync: directory not found"));
        Process.Exit(1);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Failed, Message: "Failed to sync: directory not found", ExitCode: 1), await run);
    }

    [Fact]
    public async Task Plan_JsonDoneLines_FilesReported()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var run = rclone.RunAsync(Job, [new FileTransfer("a.txt", SyncAction.CopyToRight), new FileTransfer("vieux.txt", SyncAction.DeleteRight)],
            reports, Token);
        var copy = await Launch(1);
        copy.Log(Message("info", "Copied (replaced existing)", "a.txt"));
        copy.Exit(0);
        var delete = await Launch(2);
        delete.Log(Message("info", "Deleted", "vieux.txt"));
        delete.Exit(0);
        await run;

        Assert.Equal([new FileTransfer("a.txt", SyncAction.CopyToRight), new FileTransfer("vieux.txt", SyncAction.DeleteRight)], reports.Files);
    }

    [Fact]
    public async Task PlainTextLines_ShownAsTheyAre()
    {
        var rclone = await Ready();
        var reports = new Reports();

        var run = rclone.RunAsync(Job, null, reports, Token);
        Process.Log("panic: runtime error", "{pas du json");
        Process.Exit(2);
        await run;

        Assert.Equal(["panic: runtime error", "{pas du json"], reports.Lines.Skip(1));
    }
}
