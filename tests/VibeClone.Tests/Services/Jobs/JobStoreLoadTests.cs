using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Tests.Services.Jobs;

/// <summary>LoadAll and the save/load round trip, from readable files.</summary>
public sealed class JobStoreLoadTests : JobStoreTestBase
{
    [Fact]
    public void SaveLoad_RoundTripsDefinitionAndRunState()
    {
        var definition = new JobDefinition
        {
            Name = "Photos « été » → NAS",
            Source = @"C:\Mes photos",
            Destination = "nas:backup/photos",
            Mode = SyncMode.Bisync,
            Compare = CompareMode.Checksum,
            Deletion = DeletionMode.MoveToBackupDir,
            BackupDir = "nas:_versions",
            Transfers = 8,
            BwLimit = "20M",
            ExcludeSystem = false,
            ExcludeTemp = false,
            ExcludeDev = true,
        };
        definition.Include.AddRange(["*.jpg", "*.heic"]);
        definition.Exclude.Add("/tmp/**");
        var runState = new JobRunState { Status = JobStatus.Error, LastRun = new DateTime(2026, 12, 7, 9, 30, 0) };
        runState.History.Add(new JobRunRecord { Ended = new DateTime(2026, 12, 7, 9, 30, 0), Duration = TimeSpan.FromSeconds(8), Result = RunResult.Error, Files = 0, Bytes = 0, ExitCode = 1, Message = "injoignable" });
        runState.History.Add(new JobRunRecord { Ended = new DateTime(2026, 12, 6, 9, 30, 0), Duration = TimeSpan.FromMinutes(2), Result = RunResult.Success, Files = 12, Bytes = 3_400_000, Percent = 100, ExitCode = 0 });

        _store.SaveAll([new BackupJob(definition, runState)]);
        var loaded = Assert.Single(_store.LoadAll().Jobs);

        var d = loaded.Definition;
        Assert.Equal(definition.Id, d.Id);
        Assert.Equal(definition.Name, d.Name);
        Assert.Equal(definition.Source, d.Source);
        Assert.Equal(definition.Destination, d.Destination);
        Assert.Equal(definition.Mode, d.Mode);
        Assert.Equal(definition.Compare, d.Compare);
        Assert.Equal(definition.Deletion, d.Deletion);
        Assert.Equal(definition.BackupDir, d.BackupDir);
        Assert.Equal(definition.Transfers, d.Transfers);
        Assert.Equal(definition.BwLimit, d.BwLimit);
        Assert.Equal(definition.Include, d.Include);
        Assert.Equal(definition.Exclude, d.Exclude);
        Assert.Equal(definition.ExcludeSystem, d.ExcludeSystem);
        Assert.Equal(definition.ExcludeTemp, d.ExcludeTemp);
        Assert.Equal(definition.ExcludeDev, d.ExcludeDev);
        Assert.Equal(runState.Status, loaded.RunState.Status);
        Assert.Equal(runState.LastRun, loaded.RunState.LastRun);
        Assert.Equal(runState.History, loaded.RunState.History);
    }

    [Fact]
    public void SaveLoad_KeepsJobOrder()
    {
        _store.SaveAll([Job("B"), Job("A"), Job("C")]);

        Assert.Equal(["B", "A", "C"], _store.LoadAll().Jobs.Select(j => j.Definition.Name));
    }

    [Fact]
    public void SaveLoad_EachJobGetsItsOwnRunState()
    {
        _store.SaveAll([Job("A", JobStatus.Success), Job("B", JobStatus.Error)]);

        var jobs = _store.LoadAll().Jobs;

        Assert.Equal(JobStatus.Success, jobs[0].RunState.Status);
        Assert.Equal(JobStatus.Error, jobs[1].RunState.Status);
    }

    [Fact]
    public void LoadAll_NoFile_ReturnsEmptyListWithoutIssue()
    {
        var result = _store.LoadAll();

        Assert.Empty(result.Jobs);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void LoadAll_NoRunsFile_JobsHaveFreshRunState()
    {
        WriteJobs("""[ { "Name": "A" }, { "Name": "B" } ]""");

        var jobs = _store.LoadAll().Jobs;

        Assert.Equal(2, jobs.Count);
        Assert.All(jobs, j => Assert.Equal(JobStatus.Never, j.RunState.Status));
        Assert.NotSame(jobs[0].RunState, jobs[1].RunState);
    }

    [Fact]
    public void LoadAll_RunStateOfUnknownJob_IsIgnored()
    {
        var id = Guid.NewGuid();
        WriteJobs($$"""[ { "Id": "{{id}}", "Name": "A" } ]""");
        WriteRuns($$"""
            {
              "{{Guid.NewGuid()}}": { "Status": "Error" },
              "{{id}}": { "Status": "Success" }
            }
            """);

        var job = Assert.Single(_store.LoadAll().Jobs);

        Assert.Equal(JobStatus.Success, job.RunState.Status);
    }

    [Fact]
    public void LoadAll_NullRunState_GetsFreshRunState()
    {
        var id = Guid.NewGuid();
        WriteJobs($$"""[ { "Id": "{{id}}" } ]""");
        WriteRuns($$"""{ "{{id}}": null }""");

        var job = Assert.Single(_store.LoadAll().Jobs);

        Assert.Equal(JobStatus.Never, job.RunState.Status);
    }

    [Fact]
    public void LoadAll_DuplicateId_SecondJobGetsNewIdAndOwnRunState()
    {
        var id = Guid.NewGuid();
        WriteJobs($$"""[ { "Id": "{{id}}", "Name": "A" }, { "Id": "{{id}}", "Name": "B" } ]""");
        WriteRuns($$"""{ "{{id}}": { "Status": "Success" } }""");

        var jobs = _store.LoadAll().Jobs;

        Assert.Equal(id, jobs[0].Definition.Id);
        Assert.Equal(JobStatus.Success, jobs[0].RunState.Status);
        Assert.NotEqual(id, jobs[1].Definition.Id);
        Assert.Equal(JobStatus.Never, jobs[1].RunState.Status);
    }

    [Fact]
    public void LoadAll_RunningJob_BecomesWarning()
    {
        _store.SaveAll([Job(status: JobStatus.Running), Job(status: JobStatus.Success)]);

        var jobs = _store.LoadAll().Jobs;

        Assert.Equal(JobStatus.Warning, jobs[0].RunState.Status);
        Assert.Equal(JobStatus.Success, jobs[1].RunState.Status);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{ "Version": 2 }""")]
    [InlineData("""{ "Version": 2, "Jobs": [] }""")]
    [InlineData("""{ "Version": 2, "Jobs": [null] }""")]
    public void LoadAll_EmptyJobsContent_ReturnsEmptyList(string json)
    {
        WriteJobsFile(json);

        var result = _store.LoadAll();

        Assert.Empty(result.Jobs);
        Assert.Empty(result.Issues);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{ "Version": 2 }""")]
    [InlineData("""{ "Version": 2, "Runs": {} }""")]
    public void LoadAll_EmptyRunsContent_JobsHaveFreshRunState(string json)
    {
        WriteJobs("""[ { "Name": "A" } ]""");
        WriteRunsFile(json);

        var result = _store.LoadAll();

        Assert.Equal(JobStatus.Never, Assert.Single(result.Jobs).RunState.Status);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void LoadAll_MissingProperties_GetDefaultValues()
    {
        WriteJobs("""[ { "Name": "Minimal" } ]""");

        var job = Assert.Single(_store.LoadAll().Jobs);

        Assert.Equal("Minimal", job.Definition.Name);
        Assert.Equal(SyncMode.Copy, job.Definition.Mode);
        Assert.Equal(4, job.Definition.Transfers);
        Assert.True(job.Definition.ExcludeSystem);
        Assert.NotEqual(Guid.Empty, job.Definition.Id);
        Assert.Empty(job.RunState.History);
    }
}
