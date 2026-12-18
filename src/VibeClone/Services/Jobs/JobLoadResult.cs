using System.Collections.Generic;

namespace VibeClone.Services.Jobs;

/// <summary>Result of JobStore.LoadAll: the jobs, and the problems met (empty if everything was read).</summary>
public record JobLoadResult(List<BackupJob> Jobs, IReadOnlyList<LoadIssue> Issues);
