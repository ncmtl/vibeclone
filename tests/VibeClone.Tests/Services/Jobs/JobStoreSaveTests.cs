using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Tests.Services.Jobs;

/// <summary>SaveAll: what jobs.json and runs.json contain, and how they are written.</summary>
public sealed class JobStoreSaveTests : JobStoreTestBase
{
    [Fact]
    public void SaveAll_CreatesFolderAndBothFiles()
    {
        _store.SaveAll([Job()]);

        Assert.True(File.Exists(_store.FilePath));
        Assert.True(File.Exists(_store.RunsFilePath));
    }

    [Fact]
    public void SaveAll_JobsFileContainsOnlyDefinitions()
    {
        var job = Job("Docs", JobStatus.Error);
        job.RunState.LastRun = new DateTime(2026, 12, 7, 9, 30, 0);
        job.RunState.History.Add(new JobRunRecord { Ended = new DateTime(2026, 12, 7, 9, 30, 0), Result = RunResult.Error, Message = "injoignable" });

        _store.SaveAll([job]);

        var json = File.ReadAllText(_store.FilePath);
        Assert.Contains("\"Docs\"", json);
        Assert.DoesNotContain("Status", json);
        Assert.DoesNotContain("LastRun", json);
        Assert.DoesNotContain("History", json);
    }

    [Fact]
    public void SaveAll_RunsFileContainsOnlyRunStatesKeyedById()
    {
        var job = Job("Docs", JobStatus.Success);

        _store.SaveAll([job]);

        var json = File.ReadAllText(_store.RunsFilePath);
        Assert.Contains($"\"{job.Definition.Id}\"", json);
        Assert.Contains("\"Success\"", json);
        Assert.DoesNotContain("Docs", json);
        Assert.DoesNotContain("Source", json);
    }

    [Fact]
    public void SaveAll_DoesNotPersistProgressOrLog()
    {
        var job = Job();
        job.RunState.Progress = 42;
        job.RunState.Log = "current run log";

        _store.SaveAll([job]);

        var json = File.ReadAllText(_store.FilePath) + File.ReadAllText(_store.RunsFilePath);
        Assert.DoesNotContain("Progress", json);
        Assert.DoesNotContain("current run log", json);
        var loaded = Assert.Single(_store.LoadAll().Jobs);
        Assert.Equal(0, loaded.RunState.Progress);
        Assert.Equal("", loaded.RunState.Log);
    }

    [Fact]
    public void SaveAll_WritesOptionsAsTextAndRulesAsArrays()
    {
        var job = Job();
        job.Definition.Compare = CompareMode.Checksum;
        job.Definition.Deletion = DeletionMode.MoveToBackupDir;
        job.Definition.Include.AddRange(["*.jpg", "*.heic"]);

        _store.SaveAll([job]);

        var json = File.ReadAllText(_store.FilePath);
        Assert.Contains("\"Checksum\"", json);
        Assert.Contains("\"MoveToBackupDir\"", json);
        Assert.Matches("\"Include\": \\[\\s*\"\\*\\.jpg\",\\s*\"\\*\\.heic\"\\s*\\]", json);
    }

    [Fact]
    public void SaveAll_WritesHumanReadableFiles()
    {
        var job = Job("Été", JobStatus.Success);
        job.Definition.Mode = SyncMode.Sync;
        job.RunState.History.Add(new JobRunRecord { Ended = new DateTime(2026, 12, 8, 10, 0, 0), Result = RunResult.Error, Message = "accès refusé" });

        _store.SaveAll([job]);

        var jobsJson = File.ReadAllText(_store.FilePath);
        Assert.Contains("\"Été\"", jobsJson);                 // accents not escaped
        Assert.Contains("\"Sync\"", jobsJson);                // enums as text
        Assert.Contains(Environment.NewLine + "  ", jobsJson); // indented
        var runsJson = File.ReadAllText(_store.RunsFilePath);
        Assert.Contains("accès refusé", runsJson);
        Assert.Contains("\"Success\"", runsJson);
        Assert.Contains(Environment.NewLine + "  ", runsJson);
    }

    [Fact]
    public void SaveAll_ReplacesExistingFilesWithoutLeavingTempFiles()
    {
        _store.SaveAll([Job("Old")]);
        _store.SaveAll([Job("New")]);

        Assert.Equal("New", Assert.Single(_store.LoadAll().Jobs).Definition.Name);
        Assert.Equal(new[] { _store.FilePath, _store.RunsFilePath }.Order(), Directory.GetFiles(_folder).Order());
    }

    [Fact]
    public void SaveAll_DeletedJob_RunStateIsDropped()
    {
        var kept = Job("Kept", JobStatus.Success);
        var deleted = Job("Deleted", JobStatus.Error);
        _store.SaveAll([kept, deleted]);

        _store.SaveAll([kept]);

        var json = File.ReadAllText(_store.RunsFilePath);
        Assert.Contains(kept.Definition.Id.ToString(), json);
        Assert.DoesNotContain(deleted.Definition.Id.ToString(), json);
    }

    [Fact]
    public void SaveAll_LockedFile_Throws()
    {
        _store.SaveAll([Job("Original")]);
        using (new FileStream(_store.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<Exception>(() => _store.SaveAll([Job("New")]));
        }

        // The original file is intact.
        Assert.Equal("Original", Assert.Single(_store.LoadAll().Jobs).Definition.Name);
    }


    [Fact]
    public void SaveAll_WritesVersionedFiles()
    {
        _store.SaveAll([Job()]);

        Assert.Contains($"\"Version\": {JobsSerializer.CurrentVersion}", File.ReadAllText(_store.FilePath));
        Assert.Contains($"\"Version\": {RunsSerializer.CurrentVersion}", File.ReadAllText(_store.RunsFilePath));
    }

    // ------------------------------------------------------------------ rclone bisync's working folder

    [Fact]
    public void BisyncWorkDir_InTheDataFolder_PerJobAndPairOfPaths()
    {
        var id = Guid.NewGuid();

        var workDir = JobStore.BisyncWorkDir(_store.FolderPath, id, @"C:\Docs", "nas:docs");

        Assert.Equal(Path.Combine(_folder, "bisync", id.ToString()), Path.GetDirectoryName(workDir));
        Assert.Matches("^[0-9a-f]{12}$", Path.GetFileName(workDir));
        Assert.Equal(workDir, JobStore.BisyncWorkDir(_store.FolderPath, id, @"C:\Docs", "nas:docs"));
        Assert.NotEqual(workDir, JobStore.BisyncWorkDir(_store.FolderPath, id, @"C:\Docs", "nas:autre"));
        Assert.NotEqual(workDir, JobStore.BisyncWorkDir(_store.FolderPath, id, "nas:docs", @"C:\Docs"));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("C__a..b.path1.lst", true)]
    [InlineData("C__a..b.path2.lst", false)]
    [InlineData("C__a..b.path1.lst-err", false)]
    [InlineData("C__a..b.path1.lst-new", false)]
    public void HasBisyncListings_SourceListingInTheWorkingFolder(string? file, bool expected)
    {
        var job = new JobDefinition { Source = "a", Destination = "b", Mode = SyncMode.Bisync };
        var workDir = JobStore.BisyncWorkDir(_store.FolderPath, job.Id, "a", "b");
        Directory.CreateDirectory(workDir);
        if (file is not null) File.WriteAllText(Path.Combine(workDir, file), "# bisync listing v1");

        Assert.Equal(expected, _store.HasBisyncListings(job));
    }

    [Fact]
    public void HasBisyncListings_OtherPathsOrMode_False()
    {
        var job = new JobDefinition { Source = "a", Destination = "b", Mode = SyncMode.Bisync };
        var workDir = JobStore.BisyncWorkDir(_store.FolderPath, job.Id, "a", "b");
        Directory.CreateDirectory(workDir);
        File.WriteAllText(Path.Combine(workDir, "x.path1.lst"), "");

        Assert.True(_store.HasBisyncListings(job));
        job.Destination = "c";
        Assert.False(_store.HasBisyncListings(job));
        job.Destination = "b";
        job.Mode = SyncMode.Sync;
        Assert.False(_store.HasBisyncListings(job));
    }

    [Fact]
    public void HasBisyncListings_NoWorkingFolder_False()
    {
        Assert.False(_store.HasBisyncListings(new JobDefinition { Mode = SyncMode.Bisync }));
    }

    [Fact]
    public void DeleteBisyncWorkDirs_ThoseOfThatJobOnly()
    {
        var (deleted, kept) = (Guid.NewGuid(), Guid.NewGuid());
        foreach (var id in new[] { deleted, kept })
        foreach (var destination in new[] { "b", "c" })
        {
            var workDir = JobStore.BisyncWorkDir(_folder, id, "a", destination);
            Directory.CreateDirectory(workDir);
            File.WriteAllText(Path.Combine(workDir, "s.path1.lst"), "# bisync listing v1");
        }

        _store.DeleteBisyncWorkDirs(deleted);

        Assert.False(Directory.Exists(Path.Combine(_folder, "bisync", deleted.ToString())));
        Assert.True(File.Exists(Path.Combine(JobStore.BisyncWorkDir(_folder, kept, "a", "c"), "s.path1.lst")));
    }

    [Fact]
    public void DeleteBisyncWorkDirs_NoneYet_NothingHappens()
    {
        _store.DeleteBisyncWorkDirs(Guid.NewGuid());

        Assert.False(Directory.Exists(Path.Combine(_folder, "bisync")));
    }
}
