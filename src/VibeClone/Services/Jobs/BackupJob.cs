namespace VibeClone.Services.Jobs;

/// <summary>A job as handled by the application: its definition and its execution state.</summary>
public class BackupJob
{
    public BackupJob() : this(new JobDefinition()) { }

    public BackupJob(JobDefinition definition, JobRunState? runState = null)
    {
        Definition = definition;
        RunState = runState ?? new JobRunState();
    }

    public JobDefinition Definition { get; }
    public JobRunState RunState { get; }
}
