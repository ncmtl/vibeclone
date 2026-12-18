using System;

namespace VibeClone.Services.Jobs;

/// <summary>How a finished run ended.</summary>
public enum RunResult { Success, Warning, Interrupted, Error }

/// <summary>One finished run in a job's history (runs.json, newest first in <see cref="JobRunState.History"/>).</summary>
public sealed record JobRunRecord
{
    /// <summary>When the run ended.</summary>
    public DateTime Ended { get; init; }

    /// <summary>How long it took; null when unknown.</summary>
    public TimeSpan? Duration { get; init; }

    public RunResult Result { get; init; }

    /// <summary>Files processed (copied, moved or deleted) as rclone reported them; null when unknown (older history).</summary>
    public int? Files { get; init; }

    /// <summary>Bytes transferred; null when unknown (older history).</summary>
    public long? Bytes { get; init; }

    /// <summary>Files that failed in a completed run (<see cref="RunResult.Warning"/>).</summary>
    public int Errors { get; init; }

    /// <summary>Part done when the run ended, 0 to 100.</summary>
    public double Percent { get; init; }

    /// <summary>Exit code of the last rclone command; null when none ended by itself (not started, stopped…).</summary>
    public int? ExitCode { get; init; }

    /// <summary>Why the run failed (<see cref="RunResult.Error"/>), as rclone or VibeClone reported it.</summary>
    public string? Message { get; init; }

    /// <summary>Path of the run's log file; null when it could not be created (or older history).</summary>
    public string? LogFile { get; init; }
}
