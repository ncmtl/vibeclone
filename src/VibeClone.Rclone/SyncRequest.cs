using System.Collections.Generic;

namespace VibeClone.Rclone;

/// <summary>How rclone decides that a file has changed.</summary>
public enum CompareMode { SizeAndDate, Checksum, SizeOnly }

/// <summary>What happens to destination files that must be deleted or overwritten.</summary>
public enum DeletionMode { Delete, MoveToBackupDir }

/// <summary>
/// What rclone is asked to compare or run: a source → destination pair and how to synchronize it. Built by the
/// application from its job definitions; knows nothing of how they are named or stored.
/// </summary>
public sealed record SyncRequest
{
    public string Source { get; init; } = "";
    public string Destination { get; init; } = "";
    public SyncMode Mode { get; init; } = SyncMode.Copy;
    public CompareMode Compare { get; init; } = CompareMode.SizeAndDate;
    public DeletionMode Deletion { get; init; } = DeletionMode.Delete;

    /// <summary>Where replaced/deleted files go when <see cref="Deletion"/> is MoveToBackupDir.</summary>
    public string BackupDir { get; init; } = "";

    /// <summary>
    /// Files copied at the same time ("--transfers"). One by default: towards a disk or a NAS, several at once compete
    /// for the same drive and rarely go faster.
    /// </summary>
    public const int DefaultTransfers = 1;

    public int Transfers { get; init; } = DefaultTransfers;
    public string BwLimit { get; init; } = "";

    /// <summary>rclone filter rules, one per item (e.g. "*.jpg", "/tmp/**").</summary>
    public IReadOnlyList<string> Include { get; init; } = [];
    public IReadOnlyList<string> Exclude { get; init; } = [];
    public bool ExcludeSystem { get; init; }
    public bool ExcludeTemp { get; init; }
    public bool ExcludeDev { get; init; }

    /// <summary>
    /// Bidirectional mode: the working folder of "rclone bisync" (its --workdir), where it keeps the listings of both
    /// sides at its last run; the comparison reads them to tell a file deleted on one side from a file new on the other.
    /// Null: rclone's own default folder, the dates decide in the comparison.
    /// </summary>
    public string? BisyncWorkDir { get; init; }
}
