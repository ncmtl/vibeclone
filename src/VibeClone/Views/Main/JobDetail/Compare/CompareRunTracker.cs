using System;
using System.Collections.Generic;
using VibeClone.Rclone;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>
/// What the preview knows of the run going on its comparison, out of CompareView so it can be tested without a
/// screen: the files processed (marked done) and the slow transfers that show a progress bar.
/// <para>
/// The grid does not scroll with the run: rclone checks and copies several folders at once, in an order of its own
/// (not the grid's), so following the files processed made the grid jump from one part to another all the time.
/// </para>
/// </summary>
public sealed class CompareRunTracker
{
    // Files of the comparison by plan path ("Factures/2026/facture.pdf", "Vide/" for an empty folder), to mark those a run processes.
    private readonly Dictionary<string, CompareEntry> _filesByPath = new();
    private readonly CompareTransfers _transfers = new();
    // Time of the last transfers report, to tell the slow transfers of the rows that scroll in.
    private DateTime _transfersTime;

    /// <summary>A run uses the comparison: its actions cannot be changed.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Takes the files of a new comparison (the first one of a path wins); forgets the previous one.</summary>
    public void Load(IEnumerable<CompareEntry> files)
    {
        Clear();
        foreach (var file in files) _filesByPath.TryAdd(file.PlanPath, file);
    }

    /// <summary>Forgets the comparison, the files processed and the transfers (not whether a run goes).</summary>
    public void Clear()
    {
        _filesByPath.Clear();
        _transfers.Clear();
    }

    /// <summary>A run starts or ends: the transfers are forgotten. False if nothing changed.</summary>
    public bool SetRunning(bool running)
    {
        if (IsRunning == running) return false;
        IsRunning = running;
        _transfers.Clear();
        return true;
    }

    /// <summary>
    /// Marks the files a run processed (<see cref="CompareEntry.MarkDone"/>); paths not in the comparison are ignored.
    /// True if any was marked: the rows and counters must be redrawn.
    /// </summary>
    public bool MarkDone(IEnumerable<FileTransfer> files)
    {
        var marked = false;
        foreach (var transfer in files)
        {
            if (!_filesByPath.TryGetValue(transfer.Path, out var file)) continue;
            file.MarkDone(transfer.Action);
            marked = true;
        }
        return marked;
    }

    /// <summary>Takes the files in flight of a progress report (see <see cref="CompareTransfers.Update"/>).</summary>
    public void UpdateTransfers(IEnumerable<FileProgress> transferring, DateTime now)
    {
        _transfers.Update(transferring, now);
        _transfersTime = now;
    }

    /// <summary>Slow transfer to show on the entry's row, as of the last report (see <see cref="CompareTransfers.For"/>).</summary>
    public CompareTransfer? TransferOf(CompareEntry entry) => _transfers.For(entry, _transfersTime);
}
