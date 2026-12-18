using System;
using System.Collections.Generic;
using VibeClone.Rclone;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>
/// Files a run is transferring, from its progress reports, and which of them are slow: in flight for
/// <see cref="SlowAfter"/> or more. Only those get a progress bar on their row, so quick files do not make the
/// grid flicker.
/// </summary>
public sealed class CompareTransfers
{
    /// <summary>Time in flight after which a transfer is slow enough to show its progress.</summary>
    public static readonly TimeSpan SlowAfter = TimeSpan.FromSeconds(1);

    // Files in flight by path: when they were first reported, and their latest progress.
    private readonly Dictionary<string, (DateTime Since, FileProgress Progress)> _inFlight = new();

    /// <summary>
    /// Takes the files in flight of a report: those no longer listed are done (or stopped), the new ones start
    /// their clock now, the others keep theirs with their new progress.
    /// </summary>
    public void Update(IEnumerable<FileProgress> transferring, DateTime now)
    {
        var current = new Dictionary<string, (DateTime, FileProgress)>();
        foreach (var file in transferring)
            current[file.Path] = (_inFlight.TryGetValue(file.Path, out var known) ? known.Since : now, file);
        _inFlight.Clear();
        foreach (var (path, value) in current) _inFlight[path] = value;
    }

    /// <summary>Progress to show on the file's row: null unless it has been in flight for <see cref="SlowAfter"/> or more.</summary>
    public FileProgress? Shown(string path, DateTime now) =>
        _inFlight.TryGetValue(path, out var file) && now - file.Since >= SlowAfter ? file.Progress : null;

    /// <summary>
    /// Progress to show on an entry's row: a file's slow transfer; for a folded folder, its slow transfers together
    /// (their rows are hidden); nothing for an open folder, whose files show their own. The action (side and color
    /// of the bar) is the file's, or for a folder the first of its files transferred, in the grid's order.
    /// </summary>
    public CompareTransfer? For(CompareEntry entry, DateTime now)
    {
        if (!entry.IsFolder)
            return Shown(entry.RelativePath, now) is { } file ? new CompareTransfer(file.BytesDone, file.BytesTotal, entry.Action, 1) : null;
        if (entry.IsExpanded || _inFlight.Count == 0) return null;

        CompareTransfer? total = null;
        foreach (var f in entry.Files())
        {
            if (Shown(f.RelativePath, now) is not { } file) continue;
            total = total is null
                ? new CompareTransfer(file.BytesDone, file.BytesTotal, f.Action, 1)
                : total with { BytesDone = total.BytesDone + file.BytesDone, BytesTotal = total.BytesTotal + file.BytesTotal, Files = total.Files + 1 };
        }
        return total;
    }

    /// <summary>Forgets every transfer (run over, or another comparison shown).</summary>
    public void Clear() => _inFlight.Clear();
}

/// <summary>
/// Slow transfer shown on a row: bytes sent out of the size, for one file or the files of a folded folder, and the
/// action that says which side is written to.
/// </summary>
public sealed record CompareTransfer(long BytesDone, long BytesTotal, SyncAction Action, int Files)
{
    /// <summary>Part sent, 0 to 1 (0 while the size is unknown).</summary>
    public double Fraction => BytesTotal > 0 ? Math.Clamp((double)BytesDone / BytesTotal, 0, 1) : 0;
}
