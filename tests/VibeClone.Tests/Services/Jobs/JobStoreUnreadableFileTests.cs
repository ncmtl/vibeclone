using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Tests.Services.Jobs;

/// <summary>LoadAll on unreadable, too new or locked files: set aside or refused, never lost.</summary>
public sealed class JobStoreUnreadableFileTests : JobStoreTestBase
{
    [Fact]
    public void LoadAll_UnversionedFiles_AreUnreadable()
    {
        // Bare array / bare object: format from before versioning, no longer supported.
        WriteJobsFile("""[ { "Name": "Ancien" } ]""");
        WriteRunsFile($$"""{ "{{Guid.NewGuid()}}": { "Status": "Success" } }""");

        var result = _store.LoadAll();

        Assert.Empty(result.Jobs);
        Assert.Equal([LoadIssueKind.JobsFileUnreadable, LoadIssueKind.RunsFileUnreadable], result.Issues.Select(i => i.Kind));
        Assert.Contains("Ancien", File.ReadAllText(result.Issues[0].SavedTo));
    }

    [Fact]
    public void LoadAll_InvalidJobsFile_MovesFileAsideAndReturnsEmptyList()
    {
        WriteJobsFile("{ this is not json");

        var result = _store.LoadAll();

        Assert.Empty(result.Jobs);
        var issue = Assert.Single(result.Issues);
        Assert.Equal(LoadIssueKind.JobsFileUnreadable, issue.Kind);
        Assert.False(File.Exists(_store.FilePath));
        Assert.Equal("{ this is not json", File.ReadAllText(issue.SavedTo));
        Assert.StartsWith("jobs.unreadable-", Path.GetFileName(issue.SavedTo));
    }

    [Fact]
    public void LoadAll_UnreadableJob_OthersLoadedAndEntrySavedAside()
    {
        WriteJobsFile("""
            { "Version": 2, "Jobs": [
                { "Name": "A" },
                { "Name": "Cassé", "Mode": "Inconnu" },
                "pas un job",
                { "Name": "B" } ] }
            """);

        var result = _store.LoadAll();

        Assert.Equal(["A", "B"], result.Jobs.Select(j => j.Definition.Name));
        var issue = Assert.Single(result.Issues);
        Assert.Equal(LoadIssueKind.JobsSkipped, issue.Kind);
        Assert.Equal(2, issue.Count);
        Assert.StartsWith("jobs.skipped-", Path.GetFileName(issue.SavedTo));
        var saved = File.ReadAllText(issue.SavedTo);
        Assert.Contains("Cassé", saved);
        Assert.Contains("Inconnu", saved);
        Assert.Contains("pas un job", saved);
        Assert.True(File.Exists(_store.FilePath));   // the file itself is kept as is until the next save
    }

    [Fact]
    public void LoadAll_InvalidRunsFile_MovesFileAsideAndKeepsJobs()
    {
        _store.SaveAll([Job("A", JobStatus.Success)]);
        WriteRunsFile("{ this is not json");

        var result = _store.LoadAll();

        var job = Assert.Single(result.Jobs);
        Assert.Equal("A", job.Definition.Name);
        Assert.Equal(JobStatus.Never, job.RunState.Status);
        var issue = Assert.Single(result.Issues);
        Assert.Equal(LoadIssueKind.RunsFileUnreadable, issue.Kind);
        Assert.False(File.Exists(_store.RunsFilePath));
        Assert.Equal("{ this is not json", File.ReadAllText(issue.SavedTo));
        Assert.StartsWith("runs.unreadable-", Path.GetFileName(issue.SavedTo));
    }

    [Fact]
    public void LoadAll_UnreadableRunState_OthersLoadedAndEntrySavedAside()
    {
        var a = Job("A", JobStatus.Success);
        var b = Job("B", JobStatus.Error);
        _store.SaveAll([a, b]);
        WriteRunsFile($$"""
            { "Version": 2, "Runs": {
                "{{a.Definition.Id}}": { "Status": "Success" },
                "{{b.Definition.Id}}": { "Status": "Bizarre" } } }
            """);

        var result = _store.LoadAll();

        Assert.Equal(JobStatus.Success, result.Jobs[0].RunState.Status);
        Assert.Equal(JobStatus.Never, result.Jobs[1].RunState.Status);
        var issue = Assert.Single(result.Issues);
        Assert.Equal(LoadIssueKind.RunsSkipped, issue.Kind);
        Assert.Equal(1, issue.Count);
        Assert.StartsWith("runs.skipped-", Path.GetFileName(issue.SavedTo));
        Assert.Contains(b.Definition.Id.ToString(), File.ReadAllText(issue.SavedTo));
    }

    [Fact]
    public void LoadAll_FileFromNewerVersion_ThrowsWithoutTouchingFiles()
    {
        WriteJobsFile("""{ "Version": 99, "Jobs": [ { "Name": "Futur" } ] }""");

        var ex = Assert.Throws<FileTooNewException>(() => _store.LoadAll());

        Assert.Equal(99, ex.Version);
        Assert.Contains("version plus récente", ex.Message);
        Assert.Equal([_store.FilePath], Directory.GetFiles(_folder));
        Assert.Contains("Futur", File.ReadAllText(_store.FilePath));
    }

    [Fact]
    public void LoadAll_LockedJobsFile_ThrowsWithoutTouchingFiles()
    {
        _store.SaveAll([Job()]);
        using var lockHandle = new FileStream(_store.FilePath, FileMode.Open, FileAccess.Read, FileShare.None);

        Assert.Throws<IOException>(() => _store.LoadAll());
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    [Fact]
    public void LoadAll_LockedRunsFile_ThrowsWithoutMovingInvalidJobsFile()
    {
        _store.SaveAll([Job()]);
        File.WriteAllText(_store.FilePath, "{ this is not json");
        using var lockHandle = new FileStream(_store.RunsFilePath, FileMode.Open, FileAccess.Read, FileShare.None);

        Assert.Throws<IOException>(() => _store.LoadAll());
        // Both files are read before anything is moved.
        Assert.True(File.Exists(_store.FilePath));
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }
}
