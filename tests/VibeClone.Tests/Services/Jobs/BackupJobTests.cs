using VibeClone.Services.Jobs;

namespace VibeClone.Tests.Services.Jobs;

public class BackupJobTests
{
    [Fact]
    public void NewJob_HasDefaultDefinitionAndFreshRunState()
    {
        var job = new BackupJob();

        Assert.Equal("", job.Definition.Name);
        Assert.Equal(JobStatus.Never, job.RunState.Status);
        Assert.Null(job.RunState.LastRun);
        Assert.Empty(job.RunState.History);
        Assert.Equal(0, job.RunState.Progress);
        Assert.Equal("", job.RunState.Log);
    }

    [Fact]
    public void Constructor_KeepsGivenDefinitionAndRunState()
    {
        var definition = new JobDefinition { Name = "Docs" };
        var runState = new JobRunState { Status = JobStatus.Success };

        var job = new BackupJob(definition, runState);

        Assert.Same(definition, job.Definition);
        Assert.Same(runState, job.RunState);
    }

    [Fact]
    public void JobFromClonedDefinition_StartsWithoutHistory()
    {
        var job = new BackupJob(new JobDefinition { Name = "Docs" },
            new JobRunState { Status = JobStatus.Error, LastRun = DateTime.Now, Log = "x" });
        job.RunState.History.Add(new JobRunRecord { Ended = DateTime.Now, Result = RunResult.Success });

        var copy = new BackupJob(job.Definition.Clone());

        Assert.Equal(JobStatus.Never, copy.RunState.Status);
        Assert.Null(copy.RunState.LastRun);
        Assert.Empty(copy.RunState.History);
        Assert.Equal("", copy.RunState.Log);
    }
}
