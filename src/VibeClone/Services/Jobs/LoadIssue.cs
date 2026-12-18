namespace VibeClone.Services.Jobs;

public enum LoadIssueKind
{
    /// <summary>jobs.json could not be read at all: moved aside, no job loaded.</summary>
    JobsFileUnreadable,
    /// <summary>Some jobs could not be read: saved aside, the others are loaded.</summary>
    JobsSkipped,
    /// <summary>runs.json could not be read at all: moved aside, jobs loaded without history.</summary>
    RunsFileUnreadable,
    /// <summary>Some run states could not be read: saved aside, those jobs start without history.</summary>
    RunsSkipped,
}

/// <summary>A problem met while loading, and the file where the data that could not be read was kept.</summary>
public record LoadIssue(LoadIssueKind Kind, string SavedTo, int Count = 1);
