using System;
using System.Collections.Generic;
using System.Linq;
using VibeClone.Rclone;

namespace VibeClone.Services.Jobs;

/// <summary>What a backup job does: a source → destination pair run by rclone. Persisted in jobs.json.</summary>
public class JobDefinition
{
    /// <summary>Stable identifier (does not change when the job is renamed).</summary>
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Source { get; set; } = "";
    public string Destination { get; set; } = "";
    public SyncMode Mode { get; set; } = SyncMode.Copy;

    public CompareMode Compare { get; set; } = CompareMode.SizeAndDate;
    public DeletionMode Deletion { get; set; } = DeletionMode.Delete;
    /// <summary>Where replaced/deleted files go when <see cref="Deletion"/> is MoveToBackupDir.</summary>
    public string BackupDir { get; set; } = "";
    public int Transfers { get; set; } = SyncRequest.DefaultTransfers;
    public string BwLimit { get; set; } = "";

    /// <summary>rclone filter rules, one per item (e.g. "*.jpg", "/tmp/**").</summary>
    public List<string> Include { get; } = new();
    public List<string> Exclude { get; } = new();
    public bool ExcludeSystem { get; set; } = true;
    public bool ExcludeTemp { get; set; } = true;
    public bool ExcludeDev { get; set; }

    /// <summary>True if both jobs have the same configuration (everything but <see cref="Id"/>).</summary>
    public bool HasSameSettings(JobDefinition other) =>
        Name == other.Name
        && Deletion == other.Deletion
        && BackupDir == other.BackupDir
        && Transfers == other.Transfers
        && BwLimit == other.BwLimit
        && HasSameComparison(other);

    /// <summary>
    /// True if both jobs compare the same files the same way, with the same default actions: same source,
    /// destination, mode, comparison method and filters. A preview made for one is valid for the other.
    /// </summary>
    public bool HasSameComparison(JobDefinition other) =>
        Source == other.Source
        && Destination == other.Destination
        && Mode == other.Mode
        && Compare == other.Compare
        && Include.SequenceEqual(other.Include)
        && Exclude.SequenceEqual(other.Exclude)
        && ExcludeSystem == other.ExcludeSystem
        && ExcludeTemp == other.ExcludeTemp
        && ExcludeDev == other.ExcludeDev;

    /// <summary>What rclone needs to compare or run this job (everything but its name and Id).</summary>
    public SyncRequest ToSyncRequest() => new()
    {
        Source = Source,
        Destination = Destination,
        Mode = Mode,
        Compare = Compare,
        Deletion = Deletion,
        BackupDir = BackupDir,
        Transfers = Transfers,
        BwLimit = BwLimit,
        Include = [.. Include],
        Exclude = [.. Exclude],
        ExcludeSystem = ExcludeSystem,
        ExcludeTemp = ExcludeTemp,
        ExcludeDev = ExcludeDev,
    };

    /// <summary>
    /// What rclone needs to compare or run this job, with, for a bidirectional job, the working folder of rclone bisync
    /// (its listings) in the data folder <paramref name="dataFolder"/> (<see cref="JobStore.BisyncWorkDir"/>).
    /// </summary>
    public SyncRequest ToSyncRequest(string dataFolder) => ToSyncRequest() with
    {
        BisyncWorkDir = Mode == SyncMode.Bisync ? JobStore.BisyncWorkDir(dataFolder, Id, Source, Destination) : null,
    };

    /// <summary>Copy of the configuration with a new Id (same name: the caller renames it if needed).</summary>
    public JobDefinition Clone()
    {
        var clone = new JobDefinition
        {
            Name = Name,
            Source = Source,
            Destination = Destination,
            Mode = Mode,
            Compare = Compare,
            Deletion = Deletion,
            BackupDir = BackupDir,
            Transfers = Transfers,
            BwLimit = BwLimit,
            ExcludeSystem = ExcludeSystem,
            ExcludeTemp = ExcludeTemp,
            ExcludeDev = ExcludeDev,
        };
        clone.Include.AddRange(Include);
        clone.Exclude.AddRange(Exclude);
        return clone;
    }
}
