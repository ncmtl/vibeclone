using System.Collections.Generic;
using System.Linq;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>
/// The preview of one job, kept while other jobs are displayed: its comparison tree (with the actions chosen and the
/// files a run did), the run going on it and whether a run that followed it has completed. CompareView displays it;
/// JobDetailView keeps one per job, so changing job and coming back finds it as it was, runs included.
/// </summary>
public sealed class ComparePreview
{
    /// <summary>Takes a comparison tree of the job's source and destination, each file with its default action for the job's mode.</summary>
    public ComparePreview(JobDefinition job, IEnumerable<CompareEntry> tree)
    {
        Roots = tree.ToList();
        foreach (var file in Files()) file.Action = file.DefaultAction = SyncActions.Default(file.State, job.Mode, file.Changed);
        Tracker.Load(Files());
        Source = job.Source;
        Destination = job.Destination;
        Mode = job.Mode;
    }

    /// <summary>Takes the comparison made by rclone (real or simulated), see <see cref="CompareTree"/>.</summary>
    public ComparePreview(JobDefinition job, IEnumerable<CompareItem> items) : this(job, CompareTree.Build(items))
    {
    }

    /// <summary>Top-level entries (the view sorts them in place).</summary>
    public List<CompareEntry> Roots { get; }

    public string Source { get; }
    public string Destination { get; }
    public SyncMode Mode { get; }

    /// <summary>
    /// Bidirectional: the actions cannot be changed, "rclone bisync" decides; the preview shows what it should do
    /// (<see cref="Plan"/> is null).
    /// </summary>
    public bool IsReadOnly => Mode == SyncMode.Bisync;

    /// <summary>
    /// Bidirectional: rclone bisync has run before and its listings say what changed on each side since
    /// (<see cref="CompareEntry.Changed"/>). Without them its next run is a first one (--resync): nothing is deleted.
    /// </summary>
    public bool HasBisyncListings => IsReadOnly && Files().Any(f => f.Changed is not null);

    /// <summary>The run using this comparison: files done, following, slow transfers.</summary>
    public CompareRunTracker Tracker { get; } = new();

    /// <summary>A run that followed this comparison has completed: it shows what was done, a new run needs a new comparison.</summary>
    public bool Ran { get; private set; }

    public IEnumerable<CompareEntry> Files() => Roots.SelectMany(r => r.Files());

    /// <summary>
    /// What a run must do: the files and empty folders whose action copies (creates) or deletes, not processed yet
    /// (already equal), in the order of the grid (deletions done during the run), then the folders the deletions leave empty
    /// (<see cref="SyncActions.EmptiedFolders"/>, from all the files: those a stopped run deleted count too). Null once
    /// a run that followed it has completed (see <see cref="EndRun"/>), and for a bidirectional job (<see cref="IsReadOnly"/>).
    /// </summary>
    public IReadOnlyList<FileTransfer>? Plan()
    {
        if (Ran || IsReadOnly) return null;
        var files = Files().ToList();
        var left = SyncActions.ToProcess(files.Where(f => f.Done is null).Select(f => new FileTransfer(f.PlanPath, f.Action)));
        // A file a run deleted is no longer on that side (MarkDone): its action still says where it was
        var folders = SyncActions.EmptiedFolders(files.Select(f => (f.PlanPath,
            f.OnLeft || f.Done == SyncAction.DeleteLeft, f.OnRight || f.Done == SyncAction.DeleteRight, f.Action)));
        return [.. left.Concat(folders).Distinct()];
    }

    /// <summary>
    /// An exclusion was added to the job's filters: drops what it leaves out, as the next comparison would (the
    /// actions chosen for the other files are kept). A folder left with nothing in it stays as an empty folder, with
    /// its default action, if the comparison listed it on a side (<see cref="CompareEntry.ListedOnLeft"/>), as rclone
    /// would list it then; otherwise it goes too. False if nothing was dropped.
    /// </summary>
    public bool Exclude(ExcludePattern pattern)
    {
        if (!Prune(Roots, pattern)) return false;
        Tracker.Load(Files());
        return true;
    }

    /// <summary>Drops the entries of a list the pattern leaves out, at any depth; true if any was dropped.</summary>
    private bool Prune(List<CompareEntry> entries, ExcludePattern pattern)
    {
        var dropped = false;
        foreach (var entry in entries.ToList())
        {
            if (pattern.Excludes(entry.PlanPath))
            {
                entries.Remove(entry);
                dropped = true;
                continue;
            }
            if (!entry.IsFolder || entry.Children.Count == 0 || !Prune(entry.Children, pattern)) continue;
            dropped = true;
            if (entry.Children.Count > 0) continue;
            // Emptied: an empty folder of its own now, or gone if rclone would not list it
            if (entry.ListedOnLeft || entry.ListedOnRight)
                entry.Action = entry.DefaultAction = SyncActions.Default(entry.State, Mode, entry.Changed);
            else
                entries.Remove(entry);
        }
        return dropped;
    }

    /// <summary>
    /// A run that followed this comparison has ended. Completed: no plan any more, the next run starts from a new
    /// comparison. Stopped or failed: its plan is the files left (see <see cref="CanResume"/>).
    /// </summary>
    public void EndRun(bool completed)
    {
        if (completed) Ran = true;
    }

    /// <summary>
    /// Bidirectional (<see cref="IsReadOnly"/>): the changes this preview says rclone bisync should make (files and
    /// empty folders, not marked done yet). rclone does not say which way it copied each file: once its run has
    /// completed, these are marked done. Empty in the other modes, and once a run has completed.
    /// </summary>
    public IReadOnlyList<FileTransfer> BisyncChanges() => IsReadOnly && !Ran
        ? [.. Files().Where(f => f.Done is null && SyncActions.Changes(f.Action)).Select(f => new FileTransfer(f.PlanPath, f.Action))]
        : [];

    /// <summary>A run stopped (or failed) midway: some files are done, others are left, and the next run goes on with those.</summary>
    public bool CanResume
    {
        get
        {
            if (Ran || IsReadOnly) return false;
            var files = Files().ToList();
            return files.Any(f => f.Done is not null) && files.Any(f => f.Done is null && SyncActions.Changes(f.Action));
        }
    }
}
