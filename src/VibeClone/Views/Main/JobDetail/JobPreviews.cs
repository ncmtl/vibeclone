using System;
using System.Collections.Generic;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Views.Main.JobDetail;

/// <summary>
/// The preview of each job (see <see cref="ComparePreview"/>), kept while other jobs are displayed, out of
/// JobDetailView so it can be tested without a screen: a new comparison replaces the job's preview, the runs of the
/// job update it whether it is displayed or not, and it is forgotten when it no longer says what a run would do.
/// </summary>
public sealed class JobPreviews
{
    private readonly Dictionary<BackupJob, ComparePreview> _previews = new();
    // Jobs rclone is comparing for a new preview, and since when.
    private readonly Dictionary<BackupJob, DateTime> _comparing = new();

    /// <summary>rclone started comparing the job's source and destination for a new preview.</summary>
    public void StartCompare(BackupJob job, DateTime now) => _comparing[job] = now;

    /// <summary>The comparison of the job ended (preview set, or failed: the previous preview stays).</summary>
    public void EndCompare(BackupJob job) => _comparing.Remove(job);

    /// <summary>When the comparison of the job started; null if it is not being compared.</summary>
    public DateTime? ComparingSince(BackupJob job) => _comparing.TryGetValue(job, out var since) ? since : null;

    /// <summary>The job's preview, null if it has none.</summary>
    public ComparePreview? For(BackupJob job) => _previews.GetValueOrDefault(job);

    /// <summary>Takes a comparison made by rclone as the job's preview, replacing the previous one.</summary>
    public ComparePreview Set(BackupJob job, IEnumerable<CompareItem> items) =>
        _previews[job] = new ComparePreview(job.Definition, items);

    /// <summary>Forgets the job's preview (settings changed what a comparison would find, or job deleted).</summary>
    public void Forget(BackupJob job) => _previews.Remove(job);

    /// <summary>
    /// What a run of the job must do, as chosen in its preview (see <see cref="ComparePreview.Plan"/>); null if it has
    /// none, or its preview was already followed by a run that completed.
    /// </summary>
    public IReadOnlyList<FileTransfer>? Plan(BackupJob job) => For(job)?.Plan();

    /// <summary>Marks the files a run of the job processed in its preview (see <see cref="CompareRunTracker.MarkDone"/>); false if none was marked.</summary>
    public bool MarkDone(BackupJob job, IEnumerable<FileTransfer> files) => For(job)?.Tracker.MarkDone(files) ?? false;

    /// <summary>A run of the job ended (see <see cref="ComparePreview.EndRun"/>); nothing if it has no preview.</summary>
    public void EndRun(BackupJob job, bool completed) => For(job)?.EndRun(completed);
}
