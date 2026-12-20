using System.Text.RegularExpressions;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

/// <summary>
/// Confronts what the code assumes about rclone's output with the real rclone: the lines RcloneMock imitates
/// ("Copied (new)", "Copied (replaced existing)", "Deleted") and the error lines RcloneCliMessages reads. Runs rclone
/// on local folders only (temporary, no remote, no configuration needed).
/// Skipped when rclone is not found: VIBECLONE_TEST_RCLONE (path of the executable), otherwise the PATH.
/// </summary>
[Trait("Category", "RealRclone")]
public sealed partial class RealRcloneTests : IDisposable
{
    public const string ExecutableVariable = "VIBECLONE_TEST_RCLONE";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));
    private string Source => Path.Combine(_root, "source");
    private string Destination => Path.Combine(_root, "destination");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public RealRcloneTests()
    {
        Directory.CreateDirectory(Source);
        Directory.CreateDirectory(Destination);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>The real rclone, found and checked like the application does; skips the test when there is none.</summary>
    private static async Task<RcloneCli> RealRclone()
    {
        var path = RclonePath();
        Assert.SkipWhen(path is null || !File.Exists(path),
            $"rclone introuvable (ni {ExecutableVariable}, ni dans le PATH) : test avec le vrai rclone ignoré.");

        var rclone = new RcloneCli(new RcloneDetector());
        var info = await rclone.DetectAsync(path, Token);
        Assert.True(info.IsReady, $"rclone trouvé mais pas utilisable : {info.State} {info.Version} {info.Detail}");
        return rclone;
    }

    /// <summary>Where the real rclone is: VIBECLONE_TEST_RCLONE, otherwise the PATH; null if nowhere.</summary>
    private static string? RclonePath() =>
        RcloneLocator.Locate(Environment.GetEnvironmentVariable(ExecutableVariable), Environment.GetEnvironmentVariable("PATH")).Path;

    private void WriteFile(string folder, string path, string content, DateTime? date = null)
    {
        var full = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        if (date is { } d) File.SetLastWriteTime(full, d);
    }

    private SyncRequest Job(SyncMode mode) => new() { Source = Source, Destination = Destination, Mode = mode };

    /// <summary>Collects the log lines of a run.</summary>
    private sealed class Lines : IProgress<RunProgress>
    {
        private readonly List<string> _lines = new();
        public void Report(RunProgress value) { lock (_lines) _lines.AddRange(value.LogLines); }
        public List<string> All { get { lock (_lines) return [.. _lines]; } }
    }

    private static async Task<(RunOutcome Outcome, List<string> Lines)> Run(RcloneCli rclone, SyncRequest job)
    {
        var lines = new Lines();
        var outcome = await rclone.RunAsync(job, null, lines, Token);
        return (outcome, lines.All);
    }

    /// <summary>
    /// The line RcloneMock writes for a processed file, without its date ("INFO  : a.txt: Copied (new)"): the real
    /// rclone must write the same, after its own date.
    /// </summary>
    private static string MockLine(CompareItem item, SyncAction action) =>
        DatePrefix().Replace(RcloneLog.Line(DateTime.MinValue, RcloneLog.Info, $"{item.Path}: {SyncActions.LogMessage(item, action)}"), "");

    private static List<string> WithoutDates(IEnumerable<string> lines) =>
        [.. lines.Where(l => DatePrefix().IsMatch(l)).Select(l => DatePrefix().Replace(l, ""))];

    [GeneratedRegex(@"^\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2} ")]
    private static partial Regex DatePrefix();

    // ------------------------------------------------------------------ Lines imitated by RcloneMock

    [Fact]
    public async Task Copy_NewFiles_LinesAsTheMockWritesThem()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "a.txt", "aaa");
        WriteFile(Source, "sous-dossier/été.txt", "accents"); // UTF-8 output

        var (outcome, lines) = await Run(rclone, Job(SyncMode.Copy));

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Equal(0, outcome.ExitCode);
        var rcloneLines = WithoutDates(lines);
        Assert.Contains(MockLine(new CompareItem("a.txt", CompareState.LeftOnly, LeftSize: 3), SyncAction.CopyToRight), rcloneLines);
        Assert.Contains(MockLine(new CompareItem("sous-dossier/été.txt", CompareState.LeftOnly, LeftSize: 7), SyncAction.CopyToRight), rcloneLines);
        Assert.True(File.Exists(Path.Combine(Destination, "sous-dossier", "été.txt")));
    }

    [Fact]
    public async Task Copy_ReplacedFile_LineAsTheMockWritesIt()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "a.txt", "nouveau contenu", DateTime.Now);
        WriteFile(Destination, "a.txt", "ancien", DateTime.Now.AddDays(-1));

        var (outcome, lines) = await Run(rclone, Job(SyncMode.Copy));

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        var item = new CompareItem("a.txt", CompareState.LeftNewer, LeftSize: 15, RightSize: 6);
        Assert.Contains(MockLine(item, SyncAction.CopyToRight), WithoutDates(lines));
    }

    [Fact]
    public async Task Sync_ExtraFile_DeletedLineAsTheMockWritesIt()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "a.txt", "aaa");
        WriteFile(Destination, "en-trop.txt", "à supprimer");

        var (outcome, lines) = await Run(rclone, Job(SyncMode.Sync));

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        var item = new CompareItem("en-trop.txt", CompareState.RightOnly, RightSize: 12);
        Assert.Contains(MockLine(item, SyncAction.DeleteRight), WithoutDates(lines));
        Assert.False(File.Exists(Path.Combine(Destination, "en-trop.txt")));
    }

    // ------------------------------------------------------------------ Errors read by RcloneCliMessages

    [Fact]
    public async Task MissingSource_FailedWithAnErrorLineRead()
    {
        var rclone = await RealRclone();
        var job = Job(SyncMode.Copy) with { Source = Path.Combine(_root, "absent") };

        var (outcome, lines) = await Run(rclone, job);

        Assert.Equal(RunOutcomeKind.Failed, outcome.Kind);
        Assert.Equal(3, outcome.ExitCode);   // rclone: "Directory not found"
        // The message is rclone's final summary ("Failed to copy: directory not found"), read from its last line,
        // not a retry line nor the exit code fallback
        Assert.StartsWith("Failed to copy: ", outcome.Message);
        Assert.Equal(outcome.Message, RcloneCliMessages.ErrorMessage(lines.Last(l => RcloneCliMessages.ErrorMessage(l) is not null)));
    }

    // ------------------------------------------------------------------ Dates a fraction of a second apart

    [Theory]
    [InlineData(SyncMode.Sync)]
    [InlineData(SyncMode.Copy)]
    public async Task DatesLessThanASecondApart_TheSameForThePreviewAndTheRun(SyncMode mode)
    {
        // A copy made by another tool (GoodSync) that rounded the date: same size, 0.53 s apart, both sides NTFS (100 ns)
        var rclone = await RealRclone();
        var date = new DateTime(2011, 10, 17, 9, 4, 38);
        WriteFile(Source, "attestation.pdf", "contenu", date);
        WriteFile(Destination, "attestation.pdf", "contenu", date.AddTicks(5_295_544));
        var job = Job(mode);

        Assert.Equal(CompareState.Equal, Assert.Single(await rclone.CompareAsync(job, Token)).State);

        var (outcome, lines) = await Run(rclone, job);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.DoesNotContain(lines, l => l.Contains("attestation.pdf"));
        Assert.Equal(date.AddTicks(5_295_544), File.GetLastWriteTime(Path.Combine(Destination, "attestation.pdf")));
    }

    // ------------------------------------------------------------------ Stop, then resume

    [Fact]
    public async Task StoppedDuringAPlan_ResumedWithTheFilesLeft_Completed()
    {
        var rclone = await RealRclone();
        // A small file copied at once, then 8 Mo at 2 Mo/s: about 4 s of copy, stopped midway
        WriteFile(Source, "a-petit.txt", "petit");
        File.WriteAllBytes(Path.Combine(Source, "gros.bin"), new byte[8 * 1024 * 1024]);
        var job = Job(SyncMode.Copy) with { BwLimit = "2M", Transfers = 1 };
        var plan = SyncActions.Plan(await rclone.CompareAsync(job, Token), job.Mode);
        var first = new Reports();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var run = rclone.RunAsync(job, plan, first, stop.Token);
        await Task.Delay(TimeSpan.FromSeconds(1.5), Token);
        stop.Cancel();

        Assert.Equal(RunOutcomeKind.Cancelled, (await run).Kind);
        Assert.Equal([new FileTransfer("a-petit.txt", SyncAction.CopyToRight)], first.Files);
        Assert.False(File.Exists(Path.Combine(Destination, "gros.bin")));

        // "Reprendre": the plan's files not reported done
        var left = plan.Except(first.Files).ToList();
        var second = new Reports();
        var outcome = await rclone.RunAsync(job, left, second, Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Equal([new FileTransfer("gros.bin", SyncAction.CopyToRight)], second.Files);
        Assert.Equal(8 * 1024 * 1024, new FileInfo(Path.Combine(Destination, "gros.bin")).Length);
        // Nothing left of the copy stopped midway
        Assert.Equal(["a-petit.txt", "gros.bin"], Directory.GetFiles(Destination).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task Bisync_FirstRun_Resync_FlagsKnown_ListingsInTheWorkingFolder()
    {
        var rclone = await RealRclone();
        var job = Job(SyncMode.Bisync) with { BisyncWorkDir = Path.Combine(_root, "data", "bisync", "job") };
        WriteFile(Source, "a.txt", "aaa");
        WriteFile(Destination, "b.txt", "bbb");
        var reports = new Reports();

        var outcome = await rclone.RunAsync(job, null, reports, Token);

        var lines = reports.All.SelectMany(r => r.LogLines).ToList();
        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.DoesNotContain(lines, l => l.Contains("unknown flag", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(lines, l => l.Contains(RcloneCliMessages.BisyncFirstRun));
        // No color codes in what the log shows
        Assert.DoesNotContain(lines, l => l.Contains('\u001b'));
        Assert.NotNull(RcloneBisyncListings.Find(job.BisyncWorkDir));
        Assert.Equal(["a.txt", "b.txt"], RcloneBisyncListings.Load(job)!.Left.Keys.Order());
        Assert.True(File.Exists(Path.Combine(Destination, "a.txt")));
        Assert.True(File.Exists(Path.Combine(Source, "b.txt")));
    }

    [Fact]
    public async Task Bisync_ThePreviewSaysWhatRcloneBisyncThenDoes()
    {
        var rclone = await RealRclone();
        var job = Job(SyncMode.Bisync) with { BisyncWorkDir = Path.Combine(_root, "data", "bisync", "job") };
        var past = DateTime.Now.AddDays(-2);
        WriteFile(Source, "a.txt", "aaa", past);
        WriteFile(Source, "modifié.txt", "v1", past);
        WriteFile(Source, "sous/garde.txt", "garde", past);
        WriteFile(Source, "conflit.txt", "c", past);
        WriteFile(Destination, "dest.txt", "de la destination", past);
        Directory.CreateDirectory(Path.Combine(Source, "vide"));
        Assert.All(await rclone.CompareAsync(job, Token), i => Assert.Null(i.Changed));
        Assert.Equal(RunOutcomeKind.Completed, (await rclone.RunAsync(job, null, new Reports(), Token)).Kind);

        // Deleted on each side, modified in the destination (older date), new in the destination, an empty folder
        // removed, a file modified on both sides
        File.Delete(Path.Combine(Destination, "a.txt"));
        File.Delete(Path.Combine(Source, "dest.txt"));
        WriteFile(Destination, "modifié.txt", "v2 plus longue", past.AddDays(-10));
        WriteFile(Destination, "nouveau.txt", "nouveau");
        Directory.Delete(Path.Combine(Destination, "vide"));
        WriteFile(Source, "conflit.txt", "source");
        WriteFile(Destination, "conflit.txt", "destination !");
        var preview = await rclone.CompareAsync(job, Token);

        Assert.Equal(
        [
            ("a.txt", SyncAction.DeleteLeft), ("conflit.txt", SyncAction.Skip), ("dest.txt", SyncAction.DeleteRight),
            ("modifié.txt", SyncAction.CopyToLeft), ("nouveau.txt", SyncAction.CopyToLeft), ("vide/", SyncAction.DeleteLeft),
        ], preview.Select(i => (i.Path, SyncActions.Default(i, job.Mode))).Where(p => SyncActions.Changes(p.Item2) || p.Item2 == SyncAction.Skip)
            .OrderBy(p => p.Path, StringComparer.Ordinal));
        Assert.Equal(CompareState.Conflict, preview.Single(i => i.Path == "conflit.txt").State);

        Assert.Equal(RunOutcomeKind.Completed, (await rclone.RunAsync(job, null, new Reports(), Token)).Kind);

        Assert.False(File.Exists(Path.Combine(Source, "a.txt")));
        Assert.False(File.Exists(Path.Combine(Destination, "dest.txt")));
        Assert.False(Directory.Exists(Path.Combine(Source, "vide")));
        Assert.Equal("v2 plus longue", File.ReadAllText(Path.Combine(Source, "modifié.txt")));
        Assert.Equal("nouveau", File.ReadAllText(Path.Combine(Source, "nouveau.txt")));
        // The conflict: both versions kept on both sides
        foreach (var side in new[] { Source, Destination })
        {
            Assert.Equal("source", File.ReadAllText(Path.Combine(side, "conflit.txt.conflict1")));
            Assert.Equal("destination !", File.ReadAllText(Path.Combine(side, "conflit.txt.conflict2")));
        }
        Assert.All(await rclone.CompareAsync(job, Token), i => Assert.Equal(CompareState.Equal, i.State));
    }

    /// <summary>
    /// An exclusion added to a bidirectional job (right-click in its preview): the next rclone bisync sees the excluded
    /// files as deleted on both sides, so it deletes nothing and needs no new first run (--resync); afterwards, what
    /// happens to them is ignored while the other files still sync.
    /// </summary>
    [Fact]
    public async Task Bisync_ExclusionAdded_NothingDeleted_ExcludedFilesThenIgnored()
    {
        var rclone = await RealRclone();
        var job = Job(SyncMode.Bisync) with { BisyncWorkDir = Path.Combine(_root, "data", "bisync", "job") };
        var past = DateTime.Now.AddDays(-2);
        WriteFile(Source, "photos/a.jpg", "a", past);
        WriteFile(Source, "photos/b.jpg", "b", past);
        WriteFile(Source, "notes.txt", "n", past);
        Assert.Equal(RunOutcomeKind.Completed, (await rclone.RunAsync(job, null, new Reports(), Token)).Kind);

        var excluded = job with { Exclude = [new ExcludePattern(ExcludeKind.Extension, "jpg").Rule] };
        var (outcome, lines) = await Run(rclone, excluded);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.DoesNotContain(lines, l => l.Contains("resync", StringComparison.OrdinalIgnoreCase) && l.Contains("ERROR"));
        foreach (var side in new[] { Source, Destination })
        {
            Assert.Equal("a", File.ReadAllText(Path.Combine(side, "photos", "a.jpg")));
            Assert.Equal("b", File.ReadAllText(Path.Combine(side, "photos", "b.jpg")));
        }

        // Excluded files changed on either side: left alone; the other files still sync
        WriteFile(Source, "photos/a.jpg", "a modifié");
        File.Delete(Path.Combine(Destination, "photos", "b.jpg"));
        WriteFile(Source, "photos/c.jpg", "c");
        WriteFile(Destination, "notes.txt", "n modifié");
        Assert.DoesNotContain(await rclone.CompareAsync(excluded, Token), i => i.Path.EndsWith(".jpg"));

        Assert.Equal(RunOutcomeKind.Completed, (await rclone.RunAsync(excluded, null, new Reports(), Token)).Kind);

        Assert.Equal("a", File.ReadAllText(Path.Combine(Destination, "photos", "a.jpg")));
        Assert.True(File.Exists(Path.Combine(Source, "photos", "b.jpg")));
        Assert.False(File.Exists(Path.Combine(Destination, "photos", "c.jpg")));
        Assert.Equal("n modifié", File.ReadAllText(Path.Combine(Source, "notes.txt")));
    }

    // ------------------------------------------------------------------ Comparison

    [Fact]
    public async Task Compare_TheStateOfEachFile()
    {
        var rclone = await RealRclone();
        var old = DateTime.Now.AddDays(-2);
        WriteFile(Source, "pareil.txt", "même contenu", old);
        WriteFile(Destination, "pareil.txt", "même contenu", old);
        WriteFile(Source, "sous-dossier/été.txt", "nouveau");
        WriteFile(Source, "modifié.txt", "version récente", DateTime.Now);
        WriteFile(Destination, "modifié.txt", "ancienne", old);
        WriteFile(Destination, "plus-récent-ici.txt", "modifié côté destination", DateTime.Now);
        WriteFile(Source, "plus-récent-ici.txt", "original", old);
        WriteFile(Destination, "en-trop.txt", "à supprimer");

        var items = await rclone.CompareAsync(Job(SyncMode.Sync), Token);

        Assert.Equal(
            [
                ("en-trop.txt", CompareState.RightOnly), ("modifié.txt", CompareState.LeftNewer), ("pareil.txt", CompareState.Equal),
                ("plus-récent-ici.txt", CompareState.RightNewer), ("sous-dossier/été.txt", CompareState.LeftOnly),
            ],
            items.Where(i => !i.IsFolder).Select(i => (i.Path, i.State)));
        Assert.Equal([CompareItem.Folder("sous-dossier", onLeft: true, onRight: false)], items.Where(i => i.IsFolder));
        var nouveau = items.Single(i => i.Path == "sous-dossier/été.txt");
        Assert.Equal(new FileInfo(Path.Combine(Source, "sous-dossier", "été.txt")).Length, nouveau.LeftSize);
    }

    [Fact]
    public async Task Compare_WithTheJobsFilters()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "photo.jpg", "jpg");
        WriteFile(Source, "brouillon.tmp", "tmp");

        var items = await rclone.CompareAsync(Job(SyncMode.Copy) with { Exclude = ["*.tmp"] }, Token);

        Assert.Equal(["photo.jpg"], items.Where(i => !i.IsFolder).Select(i => i.Path));
    }

    /// <summary>Files the "Exclure aussi" boxes leave out, at the root and deeper, and files they keep.</summary>
    private void WriteExcludeAlsoFiles()
    {
        foreach (var file in new[]
                 {
                     "Thumbs.db", "photos/thumbs.db", "photos/desktop.ini", "mac/.DS_Store", "$RECYCLE.BIN/x.txt",
                     "System Volume Information/y.dat", "brouillon.tmp", "docs/~$rapport.docx",
                     "projet/node_modules/lib/index.js", "projet/bin/app.dll", "projet/obj/app.o", ".git/HEAD", "projet/.git/config",
                     "garder.txt", "photos/vacances.jpg", "projet/src/app.cs", "docs/rapport.docx",
                 })
            WriteFile(Source, file, "x");
    }

    [Fact]
    public async Task Compare_ExcludeAlsoBoxes_LeftOutAtAnyDepth()
    {
        var rclone = await RealRclone();
        WriteExcludeAlsoFiles();
        var job = Job(SyncMode.Copy) with { ExcludeSystem = true, ExcludeTemp = true, ExcludeDev = true };

        var items = await rclone.CompareAsync(job, Token);

        Assert.Equal(["docs/rapport.docx", "garder.txt", "photos/vacances.jpg", "projet/src/app.cs"], items.Where(i => !i.IsFolder).Select(i => i.Path));
        // Excluded folders are not listed either
        Assert.DoesNotContain(items, i => i.Path.Contains("node_modules") || i.Path.Contains(".git"));
    }

    [Fact]
    public async Task Compare_ExcludeAlsoBoxesUnchecked_EverythingListed()
    {
        var rclone = await RealRclone();
        WriteExcludeAlsoFiles();

        var items = await rclone.CompareAsync(Job(SyncMode.Copy), Token);

        Assert.Equal(17, items.Count(i => !i.IsFolder));
    }

    /// <summary>Files of the exclusion tests: same names in several folders, a name with pattern characters, an empty folder.</summary>
    private static readonly string[] ExcludePatternFiles =
    [
        "img.jpg", "Photos/img.jpg", "Photos/2026/img.jpg", "Photos/2026/IMG.JPG", "Photos/notes.txt",
        "Projet/node_modules/lib/index.js", "Projet/node_modules.txt", "Autre/node_modules/x.js", "node_modules/y.js",
        "Docs [v2]/a{b}.txt", "Thumbs.db", "Photos/Thumbs.db",
    ];

    /// <summary>
    /// The exclusions offered by a right-click in the preview (ExcludePattern.For): rclone leaves out exactly the files
    /// and folders ExcludePattern.Excludes says, which the preview drops without a new comparison.
    /// </summary>
    [Theory]
    [InlineData("Photos/2026/img.jpg")]
    [InlineData("Photos/Thumbs.db")]
    [InlineData("Docs [v2]/a{b}.txt")]
    [InlineData("Projet/node_modules/")]
    [InlineData("Photos/2026/")]
    [InlineData("Docs [v2]/")]
    [InlineData("Vide/")]
    public async Task Compare_ExcludePatterns_LeaveOutWhatTheySay(string path)
    {
        var rclone = await RealRclone();
        foreach (var file in ExcludePatternFiles) WriteFile(Source, file, "x");
        Directory.CreateDirectory(Path.Combine(Source, "Vide"));
        var all = (await rclone.CompareAsync(Job(SyncMode.Copy), Token)).Select(i => i.Path).ToList();
        Assert.Contains(path, all);

        foreach (var pattern in ExcludePattern.For(path))
        {
            var items = await rclone.CompareAsync(Job(SyncMode.Copy) with { Exclude = [pattern.Rule] }, Token);

            var listed = items.Select(i => i.Path).ToList();
            Assert.True(all.Where(p => !pattern.Excludes(p)).SequenceEqual(listed), $"{pattern.Rule} : {string.Join(", ", listed)}");
        }
    }

    [Fact]
    public async Task Compare_EmptyFolders_TheSidesTheyAreOn()
    {
        var rclone = await RealRclone();
        Directory.CreateDirectory(Path.Combine(Source, "vide", "sous-vide"));
        Directory.CreateDirectory(Path.Combine(Destination, "archives"));
        Directory.CreateDirectory(Path.Combine(Source, "partout"));
        Directory.CreateDirectory(Path.Combine(Destination, "partout"));
        WriteFile(Destination, "photos/a.jpg", "a");
        Directory.CreateDirectory(Path.Combine(Source, "photos"));

        var items = await rclone.CompareAsync(Job(SyncMode.Sync), Token);

        Assert.Equal(
            [
                CompareItem.Folder("archives", onLeft: false, onRight: true),
                CompareItem.Folder("partout", onLeft: true, onRight: true),
                // There, empty, in the source: the folder is on both sides, its file in the destination only
                CompareItem.Folder("photos", onLeft: true, onRight: true),
                CompareItem.Folder("vide", onLeft: true, onRight: false),
                CompareItem.Folder("vide/sous-vide", onLeft: true, onRight: false),
            ],
            items.Where(i => i.IsFolder));
    }

    [Fact]
    public async Task Compare_WithInclusions_FoldersLeftOut()
    {
        // rclone lists every folder then, even those holding no included file: they would look empty
        var rclone = await RealRclone();
        WriteFile(Source, "photos/a.jpg", "jpg");
        WriteFile(Source, "docs/note.txt", "txt");

        var items = await rclone.CompareAsync(Job(SyncMode.Copy) with { Include = ["*.jpg"] }, Token);

        Assert.Equal(["photos/a.jpg"], items.Select(i => i.Path));
    }

    [Fact]
    public async Task Compare_IncludeEverything_ExclusionsStillApply()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "photo.jpg", "jpg");
        WriteFile(Source, "sous/brouillon.tmp", "tmp");

        var items = await rclone.CompareAsync(Job(SyncMode.Copy) with { Include = ["**"], Exclude = ["*.tmp"] }, Token);

        Assert.Equal(["photo.jpg"], items.Where(i => !i.IsFolder).Select(i => i.Path));
        // "**" only: the folders are listed, "sous/" too (empty for the backup: its only file is excluded)
        Assert.Contains(CompareItem.Folder("sous", onLeft: true, onRight: false), items);
    }

    [Fact]
    public async Task Compare_Inclusions_OnlyWhatTheyMatch_MinusTheExclusions()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "a.jpg", "jpg");
        WriteFile(Source, "sous/b.jpg", "jpg");
        WriteFile(Source, "sous/Thumbs.db", "db");
        WriteFile(Source, "notes.txt", "txt");
        WriteFile(Source, "sous/rejet.jpg", "jpg");

        var job = Job(SyncMode.Copy) with { Include = ["*.jpg", "Thumbs.db"], Exclude = ["rejet.jpg"], ExcludeSystem = true };
        var items = await rclone.CompareAsync(job, Token);

        Assert.Equal(["a.jpg", "sous/b.jpg"], items.Select(i => i.Path));
    }

    [Fact]
    public async Task Run_WithoutAPlan_ExcludeAlsoBoxes_NotCopied()
    {
        var rclone = await RealRclone();
        WriteExcludeAlsoFiles();
        var job = Job(SyncMode.Copy) with { ExcludeSystem = true, ExcludeTemp = true, ExcludeDev = true };

        var outcome = await rclone.RunAsync(job, null, new Progress<RunProgress>(), Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        var copied = Directory.EnumerateFiles(Destination, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Destination, f).Replace('\\', '/')).Order(StringComparer.Ordinal);
        Assert.Equal(["docs/rapport.docx", "garder.txt", "photos/vacances.jpg", "projet/src/app.cs"], copied);
    }

    [Fact]
    public async Task Compare_DestinationNotCreatedYet_EverythingNew()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "a.txt", "aaa");
        var job = Job(SyncMode.Copy) with { Destination = Path.Combine(_root, "pas-encore-là") };

        var items = await rclone.CompareAsync(job, Token);

        Assert.Equal(CompareState.LeftOnly, Assert.Single(items).State);
    }

    [Fact]
    public async Task Compare_SourceNotFound_RclonesError()
    {
        var rclone = await RealRclone();
        var job = Job(SyncMode.Copy) with { Source = Path.Combine(_root, "absent") };

        var error = await Assert.ThrowsAsync<RcloneOperationException>(() => rclone.CompareAsync(job, Token));

        Assert.StartsWith("Impossible de lire la source : ", error.Message);
        Assert.Contains("directory not found", error.Message);
    }

    [Fact]
    public async Task Compare_Checksum_SameContentOtherDate_Equal()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "a.txt", "même contenu", DateTime.Now);
        WriteFile(Destination, "a.txt", "même contenu", DateTime.Now.AddDays(-3));
        WriteFile(Source, "b.txt", "contenu A", DateTime.Now);
        WriteFile(Destination, "b.txt", "contenu B", DateTime.Now.AddDays(-3)); // same size, other content

        var items = await rclone.CompareAsync(Job(SyncMode.Copy) with { Compare = CompareMode.Checksum }, Token);

        Assert.Equal([CompareState.Equal, CompareState.LeftNewer], items.Select(i => i.State));
    }

    // ------------------------------------------------------------------ Run with a plan

    [Fact]
    public async Task RunThePlanOfAComparison_FilesReported_ThenNothingLeftToDo()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "a.txt", "aaa");
        WriteFile(Source, "sous-dossier/été.txt", "accents");
        WriteFile(Source, "modifié.txt", "version récente", DateTime.Now);
        WriteFile(Destination, "modifié.txt", "ancienne", DateTime.Now.AddDays(-1));
        WriteFile(Destination, "en-trop.txt", "à supprimer");
        WriteFile(Source, "ignoré.txt", "le plan ne le prend pas");
        var job = Job(SyncMode.Sync);
        var plan = SyncActions.Plan(await rclone.CompareAsync(job, Token), job.Mode).Where(t => t.Path != "ignoré.txt").ToList();
        var reports = new Reports();

        var outcome = await rclone.RunAsync(job, plan, reports, Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Equal(plan.OrderBy(t => t.Path), reports.Files.OrderBy(t => t.Path));
        Assert.False(File.Exists(Path.Combine(Destination, "ignoré.txt")));
        Assert.False(File.Exists(Path.Combine(Destination, "en-trop.txt")));
        var after = await rclone.CompareAsync(job, Token);
        Assert.Equal([("ignoré.txt", CompareState.LeftOnly)], after.Where(i => i.State != CompareState.Equal).Select(i => (i.Path, i.State)));
    }

    [Fact]
    public async Task RunAPlan_SpacesInTheFolderAndFileNames()
    {
        var rclone = await RealRclone();
        var source = Path.Combine(_root, "mon dossier source");
        var destination = Path.Combine(_root, "ma destination");
        WriteFile(source, "sous dossier/un fichier.txt", "aaa");
        WriteFile(destination, "en trop/vieux fichier.txt", "à supprimer");
        Directory.CreateDirectory(Path.Combine(source, "dossier vide"));
        var job = new SyncRequest { Source = source, Destination = destination, Mode = SyncMode.Sync };
        var plan = SyncActions.Plan(await rclone.CompareAsync(job, Token), job.Mode);
        var reports = new Reports();

        var outcome = await rclone.RunAsync(job, plan, reports, Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Equal(plan.OrderBy(t => t.Path, StringComparer.Ordinal), reports.Files.OrderBy(t => t.Path, StringComparer.Ordinal));
        Assert.All(await rclone.CompareAsync(job, Token), i => Assert.Equal(CompareState.Equal, i.State));
    }

    [Fact]
    public async Task RunAPlan_BackupFolder_DeletedAndReplacedFilesKeptThere()
    {
        var rclone = await RealRclone();
        var backup = Path.Combine(_root, "versions");
        WriteFile(Source, "modifié.txt", "version récente", DateTime.Now);
        WriteFile(Destination, "modifié.txt", "ancienne", DateTime.Now.AddDays(-1));
        WriteFile(Destination, "en-trop.txt", "à garder de côté");
        var job = Job(SyncMode.Sync) with { Deletion = DeletionMode.MoveToBackupDir, BackupDir = backup };
        var plan = SyncActions.Plan(await rclone.CompareAsync(job, Token), job.Mode);

        var outcome = await rclone.RunAsync(job, plan, new Reports(), Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Equal("à garder de côté", File.ReadAllText(Path.Combine(backup, "en-trop.txt")));
        Assert.Equal("ancienne", File.ReadAllText(Path.Combine(backup, "modifié.txt")));
        Assert.Equal("version récente", File.ReadAllText(Path.Combine(Destination, "modifié.txt")));
    }

    [Fact]
    public async Task RunAPlan_FoldersEmptiedByTheDeletions_Removed_OthersUntouched()
    {
        var rclone = await RealRclone();
        WriteFile(Destination, "ok/film.mp4", "plus dans la source");
        WriteFile(Destination, "ok/sous/note.txt", "plus dans la source");
        WriteFile(Destination, "x[1]/y{2}/f.txt", "caractères de motif");
        WriteFile(Source, "photos/a.jpg", "gardée");
        WriteFile(Destination, "photos/a.jpg", "gardée");
        WriteFile(Destination, "photos/2020/b.jpg", "plus dans la source");
        WriteFile(Destination, "filtré/x.txt", "plus dans la source");
        WriteFile(Destination, "filtré/brouillon.tmp", "exclu par le job : la comparaison ne le voit pas");
        Directory.CreateDirectory(Path.Combine(Destination, "vide-avant"));
        var job = Job(SyncMode.Sync) with { Exclude = ["*.tmp"] };
        var plan = SyncActions.Plan(await rclone.CompareAsync(job, Token), job.Mode);

        var outcome = await rclone.RunAsync(job, plan, new Reports(), Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Contains(FileTransfer.Folder("ok", SyncAction.DeleteRight), plan);
        Assert.False(Directory.Exists(Path.Combine(Destination, "ok")));
        Assert.False(Directory.Exists(Path.Combine(Destination, "x[1]")));
        Assert.False(Directory.Exists(Path.Combine(Destination, "photos", "2020")));
        Assert.True(File.Exists(Path.Combine(Destination, "photos", "a.jpg")));
        // rmdirs never removes a folder holding a file, even one the comparison did not see
        Assert.True(File.Exists(Path.Combine(Destination, "filtré", "brouillon.tmp")));
        // An empty folder missing from the source: removed too (mirror)
        Assert.False(Directory.Exists(Path.Combine(Destination, "vide-avant")));
    }

    [Fact]
    public async Task RunAPlan_Copy_EmptyFoldersCreated_ParentsToo_NoFileCopied_DestinationOnlyKept()
    {
        var rclone = await RealRclone();
        Directory.CreateDirectory(Path.Combine(Source, "vide"));
        Directory.CreateDirectory(Path.Combine(Source, "a", "b", "vide2"));
        Directory.CreateDirectory(Path.Combine(Source, "x[1]"));
        WriteFile(Source, "a/pas-copié.txt", "le plan ne le prend pas");
        Directory.CreateDirectory(Path.Combine(Destination, "ancien"));
        var job = Job(SyncMode.Copy);
        var plan = SyncActions.Plan(await rclone.CompareAsync(job, Token), job.Mode).Where(t => t.IsFolder).ToList();
        var reports = new Reports();

        var outcome = await rclone.RunAsync(job, plan, reports, Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        List<FileTransfer> created = [FileTransfer.Folder("a/b/vide2", SyncAction.CopyToRight), FileTransfer.Folder("vide", SyncAction.CopyToRight),
            FileTransfer.Folder("x[1]", SyncAction.CopyToRight)];
        Assert.Equal(created, plan.OrderBy(t => t.Path, StringComparer.Ordinal));
        Assert.Equal(created, reports.Files.OrderBy(t => t.Path, StringComparer.Ordinal));
        Assert.True(Directory.Exists(Path.Combine(Destination, "vide")));
        Assert.True(Directory.Exists(Path.Combine(Destination, "a", "b", "vide2")));
        Assert.True(Directory.Exists(Path.Combine(Destination, "x[1]")));
        Assert.False(File.Exists(Path.Combine(Destination, "a", "pas-copié.txt")));
        Assert.True(Directory.Exists(Path.Combine(Destination, "ancien")));
        var after = await rclone.CompareAsync(job, Token);
        Assert.Equal([("a/pas-copié.txt", CompareState.LeftOnly), ("ancien/", CompareState.RightOnly)],
            after.Where(i => i.State != CompareState.Equal).Select(i => (i.Path, i.State)).OrderBy(p => p.Path, StringComparer.Ordinal));
    }

    [Fact]
    public async Task RunAPlan_Sync_DestinationOnlyEmptyFolders_Removed_WithTheirEmptyParent()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "a.txt", "a");
        WriteFile(Destination, "a.txt", "a");
        Directory.CreateDirectory(Path.Combine(Destination, "ancien", "vide"));
        Directory.CreateDirectory(Path.Combine(Destination, "seul"));
        Directory.CreateDirectory(Path.Combine(Source, "partout"));
        Directory.CreateDirectory(Path.Combine(Destination, "partout"));
        var job = Job(SyncMode.Sync);
        var plan = SyncActions.Plan(await rclone.CompareAsync(job, Token), job.Mode);
        var reports = new Reports();

        var outcome = await rclone.RunAsync(job, plan, reports, Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Equal(plan.OrderBy(t => t.Path, StringComparer.Ordinal), reports.Files.OrderBy(t => t.Path, StringComparer.Ordinal));
        Assert.False(Directory.Exists(Path.Combine(Destination, "ancien")));
        Assert.False(Directory.Exists(Path.Combine(Destination, "seul")));
        Assert.True(Directory.Exists(Path.Combine(Destination, "partout")));
        Assert.All(await rclone.CompareAsync(job, Token), i => Assert.Equal(CompareState.Equal, i.State));
    }

    [Fact]
    public async Task RunAPlan_BackupFolder_EmptiedFolderRemoved_FilesKeptInTheBackup()
    {
        var rclone = await RealRclone();
        var backup = Path.Combine(_root, "versions");
        WriteFile(Source, "a.txt", "a");
        WriteFile(Destination, "a.txt", "a");
        WriteFile(Destination, "ancien/x.txt", "à garder de côté");
        var job = Job(SyncMode.Sync) with { Deletion = DeletionMode.MoveToBackupDir, BackupDir = backup };
        var plan = SyncActions.Plan(await rclone.CompareAsync(job, Token), job.Mode);

        var outcome = await rclone.RunAsync(job, plan, new Reports(), Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.False(Directory.Exists(Path.Combine(Destination, "ancien")));
        Assert.Equal("à garder de côté", File.ReadAllText(Path.Combine(backup, "ancien", "x.txt")));
    }

    /// <summary>Collects the log lines and the files reported by a run.</summary>
    private sealed class Reports : IProgress<RunProgress>
    {
        private readonly List<RunProgress> _all = new();
        public void Report(RunProgress value) { lock (_all) _all.Add(value); }
        public List<FileTransfer> Files { get { lock (_all) return [.. _all.SelectMany(r => r.Files)]; } }
        public List<RunProgress> All { get { lock (_all) return [.. _all]; } }
    }

    // ------------------------------------------------------------------ Progress (JSON log, stats every second)

    [Fact]
    public async Task Plan_ProgressFromRclonesStats_BytesSpeedTimeLeftFilesInFlight()
    {
        var rclone = await RealRclone();
        // 6 Mo at 2 Mo/s, one file at a time: about 3 s, several statistics reports
        for (var i = 1; i <= 3; i++) File.WriteAllBytes(Path.Combine(Source, $"gros {i}.bin"), new byte[2 * 1024 * 1024]);
        var job = Job(SyncMode.Copy) with { BwLimit = "2M", Transfers = 1 };
        var plan = SyncActions.Plan(await rclone.CompareAsync(job, Token), job.Mode);
        var reports = new Reports();

        var outcome = await rclone.RunAsync(job, plan, reports, Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        var stats = reports.All.Select(r => r.Stats).ToList();
        Assert.Contains(stats, s => s.Percent is > 0 and < 100 && s.BytesPerSecond > 0 && s.Eta is not null);
        Assert.Equal(new[] { 6L * 1024 * 1024, 6L * 1024 * 1024 }, new[] { stats[^1].BytesDone, stats[^1].BytesTotal });
        // Never going back
        Assert.Equal(stats.Select(s => s.BytesDone).Order(), stats.Select(s => s.BytesDone));
        Assert.Contains(reports.All.SelectMany(r => r.Transferring), t => t.Path.StartsWith("gros ") && t.BytesTotal == 2 * 1024 * 1024);
        // rclone's statistics block is not in the log
        Assert.DoesNotContain(reports.All.SelectMany(r => r.LogLines), l => l.Contains("Transferred:"));
    }

    [Fact]
    public async Task Run_WithoutAPlan_ProgressFromRclonesStats()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "a.txt", "aaa");
        WriteFile(Source, "sous/b.txt", "bbbbb");
        var reports = new Reports();

        var outcome = await rclone.RunAsync(Job(SyncMode.Sync), null, reports, Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Equal((8L, 8L), (reports.All[^1].Stats.BytesDone, reports.All[^1].Stats.BytesTotal));
    }

    [Fact]
    public async Task JsonLog_ShownAsRclonesOwnTextLog()
    {
        var rclone = await RealRclone();
        WriteFile(Source, "a.txt", "aaa");
        WriteFile(Source, "sous/été.txt", "bbb");
        WriteFile(Destination, "vieux.txt", "old");
        var job = Job(SyncMode.Sync);
        var (_, lines) = await Run(rclone, job);

        // The same command, written by rclone as text (no JSON, no statistics), on a fresh copy of the folders
        WriteFile(Destination, "vieux.txt", "old");
        File.Delete(Path.Combine(Destination, "a.txt"));
        Directory.Delete(Path.Combine(Destination, "sous"), recursive: true);
        var arguments = RcloneCommandLine.BuildArguments(job);
        arguments.RemoveRange(arguments.IndexOf("--stats"), 2);
        arguments.Remove("--use-json-log");
        var text = new List<string>();
        var process = RcloneProcessRunner.Instance.Start(RclonePath()!, arguments, l => { lock (text) text.Add(l); }, l => { lock (text) text.Add(l); });
        Assert.Equal(0, await process.Exited);

        // The messages about files (the text log also writes its statistics block, from an empty "INFO  : " line)
        static List<string> Files(IEnumerable<string> lines) =>
            [.. WithoutDates(lines).Where(l => l.StartsWith("INFO") && l.Trim() != "INFO  :").Order(StringComparer.Ordinal)];
        Assert.Equal(Files(text), Files(lines.Skip(1)));
        Assert.Contains("INFO  : sous/été.txt: Copied (new)", Files(lines));
    }

    // ------------------------------------------------------------------ First line

    [Fact]
    public async Task FirstLine_TheCommandStarted()
    {
        var rclone = await RealRclone();
        var job = Job(SyncMode.Copy);

        var (_, lines) = await Run(rclone, job);

        Assert.EndsWith($"NOTICE: {RcloneCommandLine.Format(job)}", lines[0]);
    }
}
