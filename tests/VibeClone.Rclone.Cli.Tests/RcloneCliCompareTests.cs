using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

/// <summary>RcloneCli.CompareAsync: "backend features" and "lsjson" of both sides, answered by the fake launcher.</summary>
public sealed class RcloneCliCompareTests : RcloneCliTestBase
{
    private const string LocalFeatures = """{"Name": "local", "Precision": 100, "Hashes": ["md5", "sha1", "crc32"]}""";

    // Answers by command and path: "backend features" and "lsjson" (exit code, standard output, log lines)
    private readonly Dictionary<string, (int Exit, string[] Output, string[] Log)> _features = new();
    private readonly Dictionary<string, (int Exit, string[] Output, string[] Log)> _listings = new();

    public RcloneCliCompareTests()
    {
        _features[Job.Source] = _features[Job.Destination] = (0, [LocalFeatures], []);
        _listings[Job.Source] = _listings[Job.Destination] = (0, ["[", "]"], []);
        _runner.OnStart = process =>
        {
            var answers = process.Arguments[0] == "backend" ? _features : _listings;
            var path = process.Arguments[0] == "backend" ? process.Arguments[2] : process.Arguments[1];
            var (exit, output, log) = answers[path];
            process.Log(log);
            process.Output(output);
            process.Exit(exit);
        };
    }

    private static string Entry(string path, long size, string date, string? md5 = null) =>
        $$"""{"Path":"{{path}}","Name":"{{Path.GetFileName(path)}}","Size":{{size}},"ModTime":"{{date}}","IsDir":false{{(md5 is null ? "" : $$""","Hashes":{"md5":"{{md5}}"}""")}}}""";

    private static string[] Listing(params string[] entries) => ["[", .. entries.Select((e, i) => i < entries.Length - 1 ? e + "," : e), "]"];

    private const string Date = "2026-12-01T10:00:00+01:00";
    private const string LaterDate = "2026-12-05T10:00:00+01:00";

    [Fact]
    public async Task BothSidesListed_Compared()
    {
        var rclone = await Ready();
        _listings[Job.Source] = (0, Listing(Entry("a.txt", 3, Date), Entry("neuf.txt", 5, Date), Entry("modifié.txt", 7, LaterDate)), []);
        _listings[Job.Destination] = (0, Listing(Entry("a.txt", 3, Date), Entry("modifié.txt", 6, Date), Entry("en-trop.txt", 2, Date)), []);

        var items = await rclone.CompareAsync(Job, Token);

        Assert.Equal(
            [("a.txt", CompareState.Equal), ("en-trop.txt", CompareState.RightOnly), ("modifié.txt", CompareState.LeftNewer), ("neuf.txt", CompareState.LeftOnly)],
            items.Select(i => (i.Path, i.State)));
        Assert.Equal(new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.FromHours(1)).LocalDateTime, items[2].LeftDate);
    }

    [Fact]
    public async Task Commands_FeaturesThenListingsWithTheFilters()
    {
        var rclone = await Ready();
        var job = Job with { Include = ["*.jpg"] };

        await rclone.CompareAsync(job, Token);

        Assert.Equal(
            [
                RcloneCommandLine.FeaturesArguments(job.Source), RcloneCommandLine.FeaturesArguments(job.Destination),
                RcloneCommandLine.ListArguments(job, job.Source, null), RcloneCommandLine.ListArguments(job, job.Destination, null),
            ],
            _runner.Started.Select(p => p.Arguments.ToList()));
        Assert.All(_runner.Started, p => Assert.Equal(Executable(), p.Executable));
    }

    [Fact]
    public async Task Checksum_ListedWithAHashBothSidesKnow_ComparedOnIt()
    {
        var rclone = await Ready();
        var job = Job with { Compare = CompareMode.Checksum };
        _features[job.Destination] = (0, ["""{"Precision": 1000000000, "Hashes": ["sha1", "md5"]}"""], []);
        _listings[job.Source] = (0, Listing(Entry("a.txt", 3, LaterDate, "aaa")), []);
        _listings[job.Destination] = (0, Listing(Entry("a.txt", 3, Date, "aaa")), []);

        var items = await rclone.CompareAsync(job, Token);

        Assert.Equal(CompareState.Equal, Assert.Single(items).State);
        Assert.Equal(RcloneCommandLine.ListArguments(job, job.Source, "md5"), _runner.Started[2].Arguments);
    }

    [Fact]
    public async Task DatesWithinTheCoarserPrecision_Equal()
    {
        var rclone = await Ready();
        // FAT-like destination: dates to 2 s
        _features[Job.Destination] = (0, ["""{"Precision": 2000000000, "Hashes": []}"""], []);
        _listings[Job.Source] = (0, Listing(Entry("a.txt", 3, "2026-12-01T10:00:01.5+01:00")), []);
        _listings[Job.Destination] = (0, Listing(Entry("a.txt", 3, Date)), []);

        var items = await rclone.CompareAsync(Job, Token);

        Assert.Equal(CompareState.Equal, Assert.Single(items).State);
    }

    [Fact]
    public async Task DestinationNotFound_Empty_EverythingToCopy()
    {
        var rclone = await Ready();
        _listings[Job.Source] = (0, Listing(Entry("a.txt", 3, Date)), []);
        _listings[Job.Destination] = (3, ["["],
            ["2026/12/12 11:15:40 ERROR : error listing: directory not found",
             "2026/12/12 11:15:40 NOTICE: Failed to lsjson with 2 errors: last error was: error in ListJSON: directory not found"]);

        var items = await rclone.CompareAsync(Job, Token);

        Assert.Equal(CompareState.LeftOnly, Assert.Single(items).State);
    }

    [Fact]
    public async Task SourceNotFound_Throws_WithRclonesError()
    {
        var rclone = await Ready();
        _listings[Job.Source] = (3, ["["],
            ["2026/12/12 11:15:40 ERROR : error listing: directory not found",
             "2026/12/12 11:15:40 NOTICE: Failed to lsjson with 2 errors: last error was: error in ListJSON: directory not found"]);

        var error = await Assert.ThrowsAsync<RcloneOperationException>(() => rclone.CompareAsync(Job, Token));

        Assert.Equal(RcloneCliMessages.CannotList(true,
            "Failed to lsjson with 2 errors: last error was: error in ListJSON: directory not found"), error.Message);
    }

    [Fact]
    public async Task UnknownRemote_Throws_WithRclonesError()
    {
        var rclone = await Ready();
        _features[Job.Destination] = (1, [],
            ["2026/12/12 11:15:40 CRITICAL: Failed to create file system for \"nas:docs\": didn't find section in config file (\"nas\")"]);

        var error = await Assert.ThrowsAsync<RcloneOperationException>(() => rclone.CompareAsync(Job, Token));

        Assert.StartsWith("Impossible de lire la destination : Failed to create file system", error.Message);
    }

    [Fact]
    public async Task ErrorWithoutAnErrorLine_TheExitCode()
    {
        var rclone = await Ready();
        _listings[Job.Destination] = (7, [], []);

        var error = await Assert.ThrowsAsync<RcloneOperationException>(() => rclone.CompareAsync(Job, Token));

        Assert.Equal(RcloneCliMessages.CannotList(false, RcloneCliMessages.ExitCode(7)), error.Message);
    }

    [Fact]
    public async Task UnreadableAnswer_Throws()
    {
        var rclone = await Ready();
        _listings[Job.Source] = (0, ["pas du JSON"], []);

        var error = await Assert.ThrowsAsync<RcloneOperationException>(() => rclone.CompareAsync(Job, Token));

        Assert.Equal(RcloneCliMessages.UnreadableOutput(@"rclone lsjson C:\Docs"), error.Message);
    }

    [Fact]
    public async Task NeverDetected_Throws_NothingStarted()
    {
        var error = await Assert.ThrowsAsync<RcloneOperationException>(() => Rclone().CompareAsync(Job, Token));

        Assert.Equal(RcloneCliMessages.NotDetected, error.Message);
        Assert.Empty(_runner.Started);
    }

    [Fact]
    public async Task CannotStart_Throws_WithTheReason()
    {
        var rclone = await Ready();
        _runner.StartError = new System.ComponentModel.Win32Exception("Accès refusé.");

        var error = await Assert.ThrowsAsync<RcloneOperationException>(() => rclone.CompareAsync(Job, Token));

        Assert.Equal(RcloneCliMessages.StartFailed("Accès refusé."), error.Message);
    }

    [Fact]
    public async Task Cancelled_ProcessesKilled()
    {
        var rclone = await Ready();
        _runner.OnStart = null; // the commands never answer
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var compare = rclone.CompareAsync(Job, stop.Token);
        await WaitUntil(() => _runner.Started.Count == 2);
        stop.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => compare);
        Assert.All(_runner.Started, p => Assert.True(p.IsKilled));
    }

    // ------------------------------------------------------------------ Bidirectional: rclone bisync's listings

    [Fact]
    public async Task Bisync_WithItsListings_WhatChangedOnEachSide()
    {
        var rclone = await Ready();
        var workDir = Path.Combine(_folder, "bisync");
        var job = Job with { Mode = SyncMode.Bisync, BisyncWorkDir = workDir };
        Directory.CreateDirectory(workDir);
        string[] listing = ["# bisync listing v1 from 2026-12-01T09:00:00+0000",
            "-        3 - - 2026-12-01T09:00:00.000000000+0000 \"a.txt\"", "-        4 - - 2026-12-01T09:00:00.000000000+0000 \"supprimé.txt\""];
        File.WriteAllLines(Path.Combine(workDir, "s.path1.lst"), listing);
        File.WriteAllLines(Path.Combine(workDir, "s.path2.lst"), listing);
        _listings[Job.Source] = (0, Listing(Entry("a.txt", 3, Date), Entry("supprimé.txt", 4, Date)), []);
        _listings[Job.Destination] = (0, Listing(Entry("a.txt", 3, Date)), []);

        var items = await rclone.CompareAsync(job, Token);

        Assert.Equal([("a.txt", ChangedSides.None), ("supprimé.txt", ChangedSides.Right)], items.Select(i => (i.Path, i.Changed!.Value)));
        // Not for another mode
        Assert.All(await rclone.CompareAsync(job with { Mode = SyncMode.Sync }, Token), i => Assert.Null(i.Changed));
    }

    [Fact]
    public async Task Bisync_NoListingsYet_DatesDecide()
    {
        var rclone = await Ready();
        _listings[Job.Source] = (0, Listing(Entry("a.txt", 3, Date)), []);

        var items = await rclone.CompareAsync(Job with { Mode = SyncMode.Bisync, BisyncWorkDir = Path.Combine(_folder, "aucun") }, Token);

        Assert.Null(Assert.Single(items).Changed);
    }
}
