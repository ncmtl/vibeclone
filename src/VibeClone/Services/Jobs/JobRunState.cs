using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json.Serialization;
using VibeClone.Rclone;

namespace VibeClone.Services.Jobs;

public enum JobStatus { Never, Success, Warning, Error, Running }

/// <summary>
/// Execution state of a job. The outcome of past runs (Status, LastRun, History) is persisted in runs.json;
/// the current run (StartedAt, Progress, Stats, Log) only lives in memory.
/// </summary>
public class JobRunState
{
    public JobStatus Status { get; set; } = JobStatus.Never;
    public DateTime? LastRun { get; set; }
    /// <summary>Finished runs, newest first.</summary>
    public List<JobRunRecord> History { get; } = new();

    [JsonIgnore] public DateTime? StartedAt { get; set; }

    /// <summary>Files processed (copied, moved or deleted) so far by the current run.</summary>
    [JsonIgnore] public int FilesDone { get; set; }

    /// <summary>Log file of the current (or last) run of this session, null if none could be created.</summary>
    [JsonIgnore] public string? LogFile { get; set; }

    /// <summary>
    /// Bytes transferred by the earlier stopped runs the current one resumes (0 for a new run): Stats and Progress
    /// count them too, so a resumed run goes on from where the previous one stopped.
    /// </summary>
    [JsonIgnore] public long BytesBefore { get; set; }

    [JsonIgnore] public double Progress { get; set; }
    [JsonIgnore] public RunStats? Stats { get; set; }
    // The log grows line by line during a run (thousands of lines): appended to a builder, its text made only when read.
    private readonly StringBuilder _log = new();
    private string? _logText = "";

    /// <summary>Log of the current (or last) run of this session; setting it replaces the whole text.</summary>
    [JsonIgnore]
    public string Log
    {
        get => _logText ??= _log.ToString();
        set
        {
            _log.Clear().Append(value);
            _logText = value;
        }
    }

    /// <summary>Length of <see cref="Log"/>, without making its text.</summary>
    [JsonIgnore] public int LogLength => _log.Length;

    /// <summary>Adds a line (and its line break) at the end of <see cref="Log"/>.</summary>
    public void AppendLog(string line)
    {
        _log.Append(line).Append('\n');
        _logText = null;
    }

    /// <summary>The end of <see cref="Log"/> from <paramref name="start"/>: what was added since it had that length.</summary>
    public string LogFrom(int start) => _log.ToString(start, _log.Length - start);
}
