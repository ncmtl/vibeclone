using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace VibeClone.Rclone;

/// <summary>
/// rclone as the application uses it: the real executable (RcloneCli, in VibeClone.Rclone.Cli) or a simulation
/// (RcloneMock, in VibeClone.Rclone.Mock). The application picks one at startup; its screens are fed the same way by both.
/// </summary>
public interface IRclone
{
    /// <summary>True for the simulation: the UI says so, no file is read or copied.</summary>
    bool IsMock { get; }

    /// <summary>The preview can be computed (true for both implementations; when false, a run has no plan: rclone decides as it goes).</summary>
    bool CanCompare { get; }

    /// <summary>Jobs can be run.</summary>
    bool CanRun { get; }

    /// <summary>
    /// The command this rclone starts to run the job without a plan, to show (not meant to be executed through a
    /// shell). The simulation starts none and gives a look-alike, marked as such.
    /// </summary>
    string CommandLine(SyncRequest job);

    /// <summary>Looks for rclone (<paramref name="configuredPath"/> if set) and checks its version.</summary>
    Task<RcloneInfo> DetectAsync(string? configuredPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Compares the job's source and destination: one item per file present on either side (a destination that does
    /// not exist yet is empty), and one per folder when the folders themselves are known (<see cref="CompareItem.Folder"/>:
    /// an empty folder too). In bidirectional mode, with <see cref="SyncRequest.BisyncWorkDir"/>, each item tells on which
    /// side it changed since the last run of rclone bisync (<see cref="CompareItem.Changed"/>). Throws <see cref="RcloneOperationException"/> when rclone cannot (source not found,
    /// unknown remote…), <see cref="OperationCanceledException"/> when cancelled.
    /// </summary>
    Task<IReadOnlyList<CompareItem>> CompareAsync(SyncRequest job, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs the job, reporting its progress (the files processed in <see cref="RunProgress.Files"/>), and tells how it
    /// ended. Cancelling the token stops it (<see cref="RunOutcomeKind.Cancelled"/>, not an exception): the caller
    /// resumes it later by running the plan's files not done yet.
    /// </summary>
    /// <param name="plan">
    /// Files to process and what to do with each, as fixed before the run (the preview's choices, a comparison made
    /// just before, or what a stopped run left): only those; empty means nothing to do. Null when the caller could not
    /// compare: rclone decides, with the default actions of the job's mode. Bidirectional mode: not used, "rclone bisync"
    /// decides (the preview only shows what it should do).
    /// </param>
    Task<RunOutcome> RunAsync(SyncRequest job, IReadOnlyList<FileTransfer>? plan, IProgress<RunProgress> progress,
        CancellationToken cancellationToken = default);
}
