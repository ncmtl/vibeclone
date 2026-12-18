using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Tests.Services.Jobs;

/// <summary>Shared setup of the JobStore tests: each test works in its own temporary folder, never in the real %APPDATA%.</summary>
public abstract class JobStoreTestBase : IDisposable
{
    protected readonly string _folder = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));
    protected readonly JobStore _store;

    protected JobStoreTestBase()
    {
        _store = new JobStore(_folder);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    protected static BackupJob Job(string name = "Nouveau job", JobStatus status = JobStatus.Never) =>
        new(new JobDefinition { Name = name }, new JobRunState { Status = status });

    protected void WriteJobsFile(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_store.FilePath, json);
    }

    protected void WriteRunsFile(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_store.RunsFilePath, json);
    }

    /// <summary>Writes jobs.json in the current format with the given "Jobs" array.</summary>
    protected void WriteJobs(string jobsArray) =>
        WriteJobsFile($$"""{ "Version": {{JobsSerializer.CurrentVersion}}, "Jobs": {{jobsArray}} }""");

    /// <summary>Writes runs.json in the current format with the given "Runs" object.</summary>
    protected void WriteRuns(string runsObject) =>
        WriteRunsFile($$"""{ "Version": {{RunsSerializer.CurrentVersion}}, "Runs": {{runsObject}} }""");
}
