using System;
using System.Collections.Generic;
using System.Globalization;

namespace VibeClone.Rclone;

/// <summary>Progress report of a run: transfer statistics, and the log lines written since the previous report.</summary>
public sealed record RunProgress(RunStats Stats, IReadOnlyList<string> LogLines)
{
    /// <summary>Files processed (copied or deleted) since the previous report, in order.</summary>
    public IReadOnlyList<FileTransfer> Files { get; init; } = [];

    /// <summary>Files being transferred at the time of the report, with their progress (rclone's stats "transferring").</summary>
    public IReadOnlyList<FileProgress> Transferring { get; init; } = [];
}

/// <summary>Transfer statistics of a running job, as rclone reports them.</summary>
/// <param name="Eta">Time left, null when unknown.</param>
public sealed record RunStats(long BytesDone, long BytesTotal, double BytesPerSecond, TimeSpan? Eta)
{
    /// <summary>Percentage done, 0 to 100 (0 while the total is unknown).</summary>
    public double Percent => BytesTotal > 0 ? Math.Clamp(BytesDone * 100.0 / BytesTotal, 0, 100) : 0;
}

/// <summary>A file being transferred: bytes sent so far out of its size.</summary>
public sealed record FileProgress(string Path, long BytesDone, long BytesTotal)
{
    /// <summary>Part sent, 0 to 1 (0 while the size is unknown).</summary>
    public double Fraction => BytesTotal > 0 ? Math.Clamp((double)BytesDone / BytesTotal, 0, 1) : 0;
}

public enum RunOutcomeKind { Completed, Cancelled, Failed }

/// <summary>
/// How a run ended: completed (with its number of errors), stopped by the user, or failed (with rclone's message).
/// <paramref name="ExitCode"/>: exit code of the last rclone command, null when none ended by itself (not started,
/// nothing to do, stopped by the user).
/// </summary>
public sealed record RunOutcome(RunOutcomeKind Kind, int Errors = 0, string? Message = null, int? ExitCode = null);

/// <summary>Log lines in rclone's format: "2026/12/10 14:05:30 NOTICE: message".</summary>
public static class RcloneLog
{
    public const string Notice = "NOTICE";
    public const string Info = "INFO  ";
    public const string Error = "ERROR ";

    // Invariant culture: "/" and ":" in a date format are the machine's separators otherwise.
    public static string Line(DateTime when, string level, string message) =>
        string.Create(CultureInfo.InvariantCulture, $"{when:yyyy/MM/dd HH:mm:ss} {level}: {message}");
}
