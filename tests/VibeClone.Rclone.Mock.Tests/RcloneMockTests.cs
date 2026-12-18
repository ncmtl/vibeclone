using System.Globalization;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Mock.Tests;

public class RcloneMockTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 14, 5, 30);
    private static readonly DateTime Earlier = new(2026, 11, 1);
    private static readonly SyncRequest Job = new() { Source = @"C:\Docs", Destination = "nas:docs", Mode = SyncMode.Sync };

    // Data of the run tests: in Sync mode, 2 copies (100 + 300 bytes = 400) then 1 deletion; an equal file left alone.
    private static readonly CompareItem New = new("a/new.txt", CompareState.LeftOnly, LeftSize: 100, LeftDate: Now);
    private static readonly CompareItem Edited = new("a/edited.txt", CompareState.LeftNewer, 300, Now, 200, Earlier);
    private static readonly CompareItem Extra = new("old.txt", CompareState.RightOnly, RightSize: 50, RightDate: Earlier);
    private static readonly CompareItem Same = new("same.txt", CompareState.Equal, 10, Earlier, 10, Earlier);
    private static readonly IReadOnlyList<CompareItem> Data = [New, Edited, Extra, Same];

    /// <summary>Random source whose NextDouble() always gives <paramref name="fraction"/> (1: 2,5 % per tick, 40 ticks).</summary>
    private sealed class FixedRandom(double fraction) : Random
    {
        public override double NextDouble() => fraction;
    }

    /// <summary>Collects the reports synchronously (Progress&lt;T&gt; would post them later).</summary>
    private sealed class Reports : IProgress<RunProgress>
    {
        public List<RunProgress> All { get; } = new();
        public void Report(RunProgress value) => All.Add(value);
    }

    private readonly List<TimeSpan> _waits = new();

    /// <summary>
    /// Mock on <see cref="Data"/> (or <paramref name="data"/>) whose waits return at once (and are recorded);
    /// <paramref name="onWait"/> runs before each one.
    /// </summary>
    private RcloneMock Mock(double fraction = 1, Action<int>? onWait = null, IReadOnlyList<CompareItem>? data = null) =>
        new(() => Now, (wait, ct) =>
        {
            _waits.Add(wait);
            onWait?.Invoke(_waits.Count);
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }, new FixedRandom(fraction), _ => data ?? Data);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Flags_SimulationThatCanDoEverything()
    {
        var mock = new RcloneMock();

        Assert.True(mock.IsMock);
        Assert.True(mock.CanCompare);
        Assert.True(mock.CanRun);
    }

    [Fact]
    public void CommandLine_LookAlike_MarkedAsSimulated()
    {
        Assert.Equal(@"rclone sync C:\Docs nas:docs  # simulation : rien n'est lancé", Mock().CommandLine(Job));
    }

    [Fact]
    public void CommandLine_NoteInTheInterfaceLanguage()
    {
        var french = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        try
        {
            Assert.EndsWith("  # simulation: nothing is run", Mock().CommandLine(Job));
        }
        finally
        {
            CultureInfo.CurrentUICulture = french;
        }
    }

    [Fact]
    public void CommandLine_QuotesPathsWithSpaces()
    {
        var job = new SyncRequest { Source = @"C:\Mes documents", Destination = "nas:mes docs", Mode = SyncMode.Bisync };

        Assert.StartsWith(@"rclone bisync ""C:\Mes documents"" ""nas:mes docs""  #", Mock().CommandLine(job));
    }

    [Fact]
    public async Task Detect_AlwaysReady_NoPath()
    {
        var info = await Mock().DetectAsync(@"C:\nowhere\rclone.exe", Token);

        Assert.True(info.IsReady);
        Assert.Equal(RcloneMock.Version, info.Version);
        Assert.Null(info.Path);
    }

    [Fact]
    public async Task Compare_ByDefault_WaitsThenReturnsTheMockData()
    {
        var mock = new RcloneMock(() => Now, (wait, _) => { _waits.Add(wait); return Task.CompletedTask; }, new FixedRandom(1));

        var items = await mock.CompareAsync(Job, Token);

        Assert.Equal(RcloneMockData.ForPreview(Now), items);
        Assert.Equal([RcloneMock.CompareDelay], _waits);
    }

    [Fact]
    public async Task Run_ProgressesTo100_ThenCompleted()
    {
        var reports = new Reports();

        var outcome = await Mock().RunAsync(Job, null, reports, Token);

        Assert.Equal(new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0), outcome);
        Assert.Equal(40, _waits.Count);
        Assert.All(_waits, w => Assert.Equal(RcloneMock.Tick, w));
        Assert.Equal(41, reports.All.Count);
        var last = reports.All[^1].Stats;
        Assert.Equal(100, last.Percent);
        Assert.Equal(400, last.BytesDone);
        Assert.Equal(TimeSpan.Zero, last.Eta);
    }

    [Fact]
    public async Task Run_FirstReport_SaysItIsSimulated_TotalOfTheCopies()
    {
        var reports = new Reports();

        await Mock().RunAsync(Job, null, reports, Token);

        var first = reports.All[0];
        Assert.Equal(0, first.Stats.BytesDone);
        Assert.Equal(400, first.Stats.BytesTotal);
        Assert.Empty(first.Files);
        Assert.Equal("2026/12/10 14:05:30 NOTICE: simulated run (VIBECLONE_RCLONE=mock): no file is read or copied", Assert.Single(first.LogLines));
    }

    [Fact]
    public async Task Run_ReportsEveryFileOfThePlan_InOrder()
    {
        var reports = new Reports();

        await Mock().RunAsync(Job, null, reports, Token);

        Assert.Equal(SyncActions.Plan(Data, SyncMode.Sync), reports.All.SelectMany(r => r.Files));
    }

    [Fact]
    public async Task Run_FileDoneOnceItsBytesAreSent_WithItsLogLine()
    {
        var reports = new Reports();

        await Mock().RunAsync(Job, null, reports, Token);

        // 10 bytes per tick: the 100 bytes of new.txt are sent on the 10th tick
        Assert.All(reports.All.Take(10), r => Assert.Empty(r.Files));
        Assert.Equal([new FileTransfer("a/new.txt", SyncAction.CopyToRight)], reports.All[10].Files);
        Assert.Equal(["2026/12/10 14:05:30 INFO  : a/new.txt: Copied (new)"], reports.All[10].LogLines);
    }

    [Fact]
    public async Task Run_FileBeingSent_ReportedInFlightWithItsProgress()
    {
        var reports = new Reports();

        await Mock().RunAsync(Job, null, reports, Token);

        // 10 bytes per tick: new.txt (100 bytes) in flight until the 10th tick, then edited.txt (300 bytes)
        Assert.Empty(reports.All[0].Transferring);
        Assert.Equal([new FileProgress("a/new.txt", 10, 100)], reports.All[1].Transferring);
        Assert.Equal([new FileProgress("a/new.txt", 90, 100)], reports.All[9].Transferring);
        Assert.Empty(reports.All[10].Transferring);
        Assert.Equal([new FileProgress("a/edited.txt", 10, 300)], reports.All[11].Transferring);
        Assert.Empty(reports.All[^1].Transferring);
    }

    [Fact]
    public async Task Run_Deletion_NeverInFlight()
    {
        var reports = new Reports();

        await Mock(data: [Extra, New]).RunAsync(Job, null, reports, Token);

        Assert.DoesNotContain(reports.All.SelectMany(r => r.Transferring), t => t.Path == "old.txt");
    }

    [Theory]
    [InlineData(0, 100, 0)]
    [InlineData(25, 100, 0.25)]
    [InlineData(100, 100, 1)]
    [InlineData(150, 100, 1)]
    [InlineData(10, 0, 0)]
    public void FileProgress_Fraction_BetweenZeroAndOne(long done, long total, double expected)
    {
        Assert.Equal(expected, new FileProgress("f", done, total).Fraction);
    }

    [Fact]
    public async Task Run_DeletionDuringTheRun_AsSoonAsTheFilesBeforeItAreDone()
    {
        var reports = new Reports();

        // old.txt between the two copies: deleted with new.txt (10th tick), long before edited.txt (100 %)
        await Mock(data: [New, Extra, Edited]).RunAsync(Job, null, reports, Token);

        Assert.Equal([new FileTransfer("a/new.txt", SyncAction.CopyToRight), new FileTransfer("old.txt", SyncAction.DeleteRight)], reports.All[10].Files);
        Assert.Equal(
        [
            "2026/12/10 14:05:30 INFO  : a/new.txt: Copied (new)",
            "2026/12/10 14:05:30 INFO  : old.txt: Deleted",
        ], reports.All[10].LogLines);
        Assert.Equal([new FileTransfer("a/edited.txt", SyncAction.CopyToRight)], reports.All[^1].Files);
    }

    [Fact]
    public async Task Run_SpeedAndTimeLeft()
    {
        var reports = new Reports();

        await Mock().RunAsync(Job, null, reports, Token);

        var stats = reports.All[1].Stats;
        Assert.Equal(2.5, stats.Percent, precision: 6);
        // 10 bytes in a tick of 200 ms
        Assert.Equal(50, stats.BytesPerSecond);
        // 97,5 % left at 1,25 % per tick of 200 ms on average
        Assert.Equal(TimeSpan.FromMilliseconds(15_600), stats.Eta);
    }

    [Fact]
    public async Task Run_Cancelled_StopsAndSaysSo()
    {
        var reports = new Reports();
        using var stop = new CancellationTokenSource();

        var outcome = await Mock(onWait: n => { if (n == 3) stop.Cancel(); }).RunAsync(Job, null, reports, stop.Token);

        Assert.Equal(RunOutcomeKind.Cancelled, outcome.Kind);
        Assert.Equal(3, _waits.Count);
        Assert.Equal(5, reports.All[^1].Stats.Percent, precision: 6);
    }

    [Fact]
    public async Task Compare_AfterARun_FilesAsTheRunLeftThem()
    {
        var mock = Mock();
        await mock.RunAsync(Job, null, new Reports(), Token);

        var items = await mock.CompareAsync(Job, Token);

        Assert.Equal(
        [
            New with { State = CompareState.Equal, RightSize = 100, RightDate = Now },
            Edited with { State = CompareState.Equal, RightSize = 300, RightDate = Now },
            Same,
        ], items);
    }

    [Fact]
    public async Task Compare_AfterAStoppedRun_OnlyTheFilesDone()
    {
        using var stop = new CancellationTokenSource();
        var mock = Mock(onWait: n => { if (n == 15) stop.Cancel(); });
        await mock.RunAsync(Job, null, new Reports(), stop.Token);

        var items = await mock.CompareAsync(Job, Token);

        Assert.Equal([New with { State = CompareState.Equal, RightSize = 100, RightDate = Now }, Edited, Extra, Same], items);
    }

    [Fact]
    public async Task Compare_OtherSourceOrDestination_NotChangedByTheRun()
    {
        var mock = Mock();
        await mock.RunAsync(Job, null, new Reports(), Token);

        var items = await mock.CompareAsync(new SyncRequest { Source = Job.Source, Destination = "nas:autre" }, Token);

        Assert.Equal(Data, items);
    }

    [Fact]
    public async Task Run_Again_NothingToTransfer_CompletedAtOnce()
    {
        var mock = Mock();
        await mock.RunAsync(Job, null, new Reports(), Token);
        _waits.Clear();
        var reports = new Reports();

        var outcome = await mock.RunAsync(Job, null, reports, Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Empty(_waits);
        var report = Assert.Single(reports.All);
        Assert.Equal(new RunStats(0, 0, 0, TimeSpan.Zero), report.Stats);
        Assert.Equal("2026/12/10 14:05:30 NOTICE: There was nothing to transfer", report.LogLines[^1]);
    }

    [Fact]
    public async Task Run_Copy_FilesOnlyInTheDestinationKept()
    {
        var mock = Mock();
        var copy = new SyncRequest { Source = Job.Source, Destination = Job.Destination, Mode = SyncMode.Copy };
        var reports = new Reports();

        await mock.RunAsync(copy, null, reports, Token);

        Assert.DoesNotContain(reports.All.SelectMany(r => r.Files), f => f.Path == "old.txt");
        Assert.Contains(Extra, await mock.CompareAsync(copy, Token));
    }

    [Fact]
    public async Task Run_OnlyDeletions_DoneOnTheFirstTick()
    {
        var reports = new Reports();

        var outcome = await Mock(data: [Extra]).RunAsync(Job, null, reports, Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Single(_waits);
        Assert.Equal([new FileTransfer("old.txt", SyncAction.DeleteRight)], reports.All[1].Files);
    }

    // ------------------------------------------------------------------ Plan from the preview

    // Choices made in the preview: delete new.txt from the source, bring edited.txt back from the destination, skip old.txt.
    private static readonly FileTransfer[] Choices =
    [
        new("a/new.txt", SyncAction.DeleteLeft),
        new("a/edited.txt", SyncAction.CopyToLeft),
        new("old.txt", SyncAction.Skip),
    ];

    [Fact]
    public async Task Run_WithPlan_OnlyItsFiles_WithTheChosenActions_InItsOrder()
    {
        var reports = new Reports();

        await Mock().RunAsync(Job, Choices, reports, Token);

        Assert.Equal(
        [
            new FileTransfer("a/new.txt", SyncAction.DeleteLeft),
            new FileTransfer("a/edited.txt", SyncAction.CopyToLeft),
        ], reports.All.SelectMany(r => r.Files));
        // The deletion, first, is done on the first tick
        Assert.Equal([new FileTransfer("a/new.txt", SyncAction.DeleteLeft)], reports.All[1].Files);
        // Only edited.txt is copied: its 200 bytes on the destination side
        Assert.Equal(200, reports.All[0].Stats.BytesTotal);
        Assert.Equal("2026/12/10 14:05:30 NOTICE: following the comparison made before the run: 2 file(s) to process", reports.All[0].LogLines[^1]);
    }

    [Fact]
    public async Task Compare_AfterARunWithPlan_FilesAsTheChoicesLeftThem()
    {
        var mock = Mock();
        await mock.RunAsync(Job, Choices, new Reports(), Token);

        var items = await mock.CompareAsync(Job, Token);

        Assert.Equal([Edited with { State = CompareState.Equal, LeftSize = 200, LeftDate = Earlier }, Extra, Same], items);
    }

    [Fact]
    public async Task Run_WithPlan_FilesNotInTheComparisonIgnored()
    {
        var reports = new Reports();

        await Mock().RunAsync(Job, [new FileTransfer("gone.txt", SyncAction.CopyToRight), new FileTransfer("a/new.txt", SyncAction.CopyToRight)], reports, Token);

        Assert.Equal([new FileTransfer("a/new.txt", SyncAction.CopyToRight)], reports.All.SelectMany(r => r.Files));
    }

    [Fact]
    public async Task Run_WithPlan_EmptiedFoldersIgnored()
    {
        var reports = new Reports();

        await Mock().RunAsync(Job, [new FileTransfer("a/new.txt", SyncAction.CopyToRight), FileTransfer.Folder("a", SyncAction.DeleteRight)], reports, Token);

        Assert.Equal([new FileTransfer("a/new.txt", SyncAction.CopyToRight)], reports.All.SelectMany(r => r.Files));
    }

    [Fact]
    public async Task Run_EmptyPlan_NothingToTransfer_EvenWithChangesInTheComparison()
    {
        var reports = new Reports();

        var outcome = await Mock().RunAsync(Job, [], reports, Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Empty(_waits);
        Assert.Equal("2026/12/10 14:05:30 NOTICE: There was nothing to transfer", Assert.Single(reports.All).LogLines[^1]);
    }

    // ------------------------------------------------------------------ Empty folders

    private static readonly CompareItem EmptyOnLeft = CompareItem.Folder("vide", onLeft: true, onRight: false);
    private static readonly CompareItem EmptyOnRight = CompareItem.Folder("ancien", onLeft: false, onRight: true);

    [Fact]
    public async Task Run_NoPlan_EmptyFoldersCreatedAndRemoved_RememberedForTheNextPreview()
    {
        var mock = Mock(data: [New, EmptyOnLeft, EmptyOnRight]);
        var reports = new Reports();

        await mock.RunAsync(Job, null, reports, Token);

        Assert.Equal([new FileTransfer("a/new.txt", SyncAction.CopyToRight), FileTransfer.Folder("ancien", SyncAction.DeleteRight),
            FileTransfer.Folder("vide", SyncAction.CopyToRight)], reports.All.SelectMany(r => r.Files).OrderBy(t => t.Path, StringComparer.Ordinal));
        Assert.Contains(reports.All.SelectMany(r => r.LogLines), l => l.EndsWith(" vide: Made directory"));
        Assert.Contains(CompareItem.Folder("vide", true, true), await mock.CompareAsync(Job, Token));
        Assert.DoesNotContain(await mock.CompareAsync(Job, Token), i => i.Path == "ancien/");
    }

    [Fact]
    public async Task Run_WithPlan_EmptyFolderOfTheComparison_Processed()
    {
        var reports = new Reports();

        await Mock(data: [EmptyOnLeft]).RunAsync(Job, [FileTransfer.Folder("vide", SyncAction.CopyToRight)], reports, Token);

        Assert.Equal([FileTransfer.Folder("vide", SyncAction.CopyToRight)], reports.All.SelectMany(r => r.Files));
    }
}
