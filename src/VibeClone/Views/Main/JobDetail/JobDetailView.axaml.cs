using System;
using System.Collections.Generic;
using System.Reactive;
using System.Reactive.Subjects;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using VibeClone.Localization;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Views.Main.JobDetail;

/// <summary>
/// Details of the selected job: header (name, mode, status), the 3 tabs (JobConfigView, CompareView, JobRunsView),
/// the action buttons and the progress of a run.
/// </summary>
public partial class JobDetailView : UserControl
{
    private readonly Subject<BackupJob> _jobEdited = new();
    private readonly Subject<BackupJob> _previewRequested = new();
    private readonly Subject<BackupJob> _previewCancelRequested = new();
    private readonly Subject<BackupJob> _runRequested = new();
    private readonly Subject<BackupJob> _stopRequested = new();
    private readonly Subject<BackupJob> _duplicateRequested = new();
    private readonly Subject<BackupJob> _deleteRequested = new();
    private readonly Subject<BackupJob> _logsFolderRequested = new();
    private readonly Subject<(BackupJob Job, IReadOnlyList<string> Removed)> _bisyncExclusionsRemoved = new();

    /// <summary>The job's definition changed (form copied into it): to save. Not raised when nothing changed.</summary>
    public IObservable<BackupJob> JobEdited => _jobEdited;

    /// <summary>
    /// Exclusions were removed from a bidirectional job (see <see cref="BisyncExclusions.Removed"/>): what is no longer
    /// excluded, to warn about what rclone bisync will do with those files (raised before JobEdited).
    /// </summary>
    public IObservable<(BackupJob Job, IReadOnlyList<string> Removed)> BisyncExclusionsRemoved => _bisyncExclusionsRemoved;

    /// <summary>The user clicked "Run".</summary>
    public IObservable<BackupJob> RunRequested => _runRequested;

    /// <summary>The user clicked "Preview" (form saved): MainView asks rclone, then calls <see cref="ShowPreview"/>.</summary>
    public IObservable<BackupJob> PreviewRequested => _previewRequested;

    /// <summary>The user clicked "Annuler" while rclone was comparing for a preview: MainView stops it, then calls <see cref="CompareEnded"/>.</summary>
    public IObservable<BackupJob> PreviewCancelRequested => _previewCancelRequested;

    /// <summary>The user clicked "Stop".</summary>
    public IObservable<BackupJob> StopRequested => _stopRequested;

    /// <summary>The user chose "Dupliquer" in the ⋯ menu.</summary>
    public IObservable<BackupJob> DuplicateRequested => _duplicateRequested;

    /// <summary>The user chose "Supprimer" in the ⋯ menu.</summary>
    public IObservable<BackupJob> DeleteRequested => _deleteRequested;

    /// <summary>The user resized a column of the preview grid (to remember for the next preview and the next start).</summary>
    public IObservable<CompareColumnLayout> CompareColumnsResized => ctlCompare.ColumnsResized;

    /// <summary>A log file to open (path): of the current or last run, or of a run of the history ("Runs" tab).</summary>
    public IObservable<string> LogFileRequested => ctlRuns.LogFileRequested;

    /// <summary>The folder of the job's logs to open ("Runs" tab).</summary>
    public IObservable<BackupJob> LogsFolderRequested => _logsFolderRequested;

    private BackupJob? _currentJob;
    private bool _loading;
    // Preview of each job, kept while other jobs are displayed (actions chosen, files a run did).
    private readonly JobPreviews _previews = new();

    public JobDetailView()
    {
        InitializeComponent();
        ctlConfig.Changed.Subscribe(ctlConfig_Changed);
        ctlConfig.ModeChanged.Subscribe(ctlConfig_ModeChanged);
        ctlRuns.LogsFolderRequested.Subscribe(ctlRuns_LogsFolderRequested);
        ctlCompare.ExcludeRequested.Subscribe(ctlCompare_ExcludeRequested);
        ctlCompare.CancelRequested.Subscribe(ctlCompare_CancelRequested);
    }

    /// <summary>
    /// An exclusion chosen with a right-click in the preview: added to the job's exclusions (shown in the
    /// Configuration tab, saved) unless they already have it; the preview drops what it leaves out at once, without a
    /// new comparison, so the actions chosen for the other files are kept.
    /// </summary>
    private void ctlCompare_ExcludeRequested(ExcludePattern pattern)
    {
        if (_currentJob is not { } job) return;
        // Pending edits of the form first: the form is then reloaded from the job
        SaveJob();
        var def = job.Definition;
        var added = !def.Exclude.Contains(pattern.Rule);
        if (added)
        {
            def.Exclude.Add(pattern.Rule);
            ctlConfig.Load(def);
        }
        ctlCompare.Exclude(pattern);
        UpdateRunState();
        if (added) _jobEdited.OnNext(job);
    }

    private void ctlCompare_CancelRequested(Unit _)
    {
        if (_currentJob is { } job) _previewCancelRequested.OnNext(job);
    }

    private void ctlRuns_LogsFolderRequested(Unit _)
    {
        if (_currentJob is { } job) _logsFolderRequested.OnNext(job);
    }

    public BackupJob? CurrentJob => _currentJob;

    // ------------------------------------------------------------------ Public API

    /// <summary>Shows a job (null = none). The current form is saved first.</summary>
    public void LoadJob(BackupJob? job)
    {
        SaveJob();
        _currentJob = job;
        _loading = true;
        // No job: nothing to show (MainView displays NoJobView instead)
        if (job is null)
        {
            pnlProgress.IsVisible = false;
            _loading = false;
            return;
        }

        txtJobName.Text = job.Definition.Name;
        ctlConfig.Load(job.Definition);
        ctlRuns.Load(job.RunState);
        ShowCurrentPreview();
        UpdateRunState();
        _loading = false;
    }

    /// <summary>
    /// Copies the form into the displayed job and raises JobEdited if that changed it.
    /// Called as soon as a field changes (text boxes: when they lose the focus), and before any action on the job.
    /// </summary>
    public void SaveJob()
    {
        var job = _currentJob;
        if (job is null || _loading) return;
        var def = job.Definition;
        var before = def.Clone();
        def.Name = string.IsNullOrWhiteSpace(txtJobName.Text) ? Strings.Job_NoName : txtJobName.Text.Trim();
        ctlConfig.CopyTo(def);
        // Empty name: show the name actually given to the job.
        if (string.IsNullOrWhiteSpace(txtJobName.Text)) txtJobName.Text = def.Name;
        // Other files or other default actions: the preview no longer says what a run would do.
        if (!def.HasSameComparison(before))
        {
            ForgetPreview(job);
            UpdateRunState();
        }
        if (BisyncExclusions.Removed(before, def) is { Count: > 0 } removed) _bisyncExclusionsRemoved.OnNext((job, removed));
        if (!def.HasSameSettings(before)) _jobEdited.OnNext(job);
    }

    /// <summary>
    /// What a run of the job must do, as chosen in its preview (see <see cref="ComparePreview.Plan"/>), whether the
    /// job is displayed or not; null if it has no preview, or its preview was already followed by a run that
    /// completed: the run then starts from a new comparison.
    /// </summary>
    public IReadOnlyList<FileTransfer>? PreviewPlan(BackupJob job) => _previews.Plan(job);

    /// <summary>Forgets the job's preview (job deleted).</summary>
    public void ForgetJob(BackupJob job) => _previews.Forget(job);

    /// <summary>Updates the run state and the log if the job is the displayed one.</summary>
    public void RefreshJob(BackupJob job)
    {
        if (job != _currentJob) return;
        UpdateRunState();
        ctlRuns.RefreshLog();
    }

    /// <summary>
    /// Once a run ended: tells the job's preview (displayed or not), then updates the run state and the "Runs"
    /// tab (log and history) if the job is the displayed one. The form and the preview are left as they are (the
    /// preview keeps the files marked done); after a completed run the preview no longer gives a plan, after a stopped
    /// or failed one it gives the files left, and the run button says "Resume" (see <see cref="ComparePreview.EndRun"/>).
    /// A bidirectional run that completed marks done the changes its preview showed (see <see cref="ComparePreview.BisyncChanges"/>).
    /// </summary>
    public void RefreshRuns(BackupJob job, bool completed)
    {
        if (completed && _previews.For(job)?.BisyncChanges() is { Count: > 0 } changes)
        {
            if (job == _currentJob) ctlCompare.MarkDone(changes);
            else _previews.MarkDone(job, changes);
        }
        _previews.EndRun(job, completed);
        if (job != _currentJob) return;
        ctlRuns.Load(job.RunState);
        UpdateRunState();
    }

    /// <summary>
    /// Takes a progress report of a run of the job: the files it processed are marked done in the job's preview,
    /// displayed or not; if it is displayed, the grid follows and the files transferred slowly get a progress bar.
    /// </summary>
    public void ShowRunProgress(BackupJob job, RunProgress report, DateTime now)
    {
        if (job != _currentJob)
        {
            if (report.Files.Count > 0) _previews.MarkDone(job, report.Files);
            return;
        }
        if (report.Files.Count > 0) ctlCompare.MarkDone(report.Files);
        ctlCompare.ShowTransfers(report.Transferring, now);
    }

    /// <summary>Keeps the header (job name) clear of the system buttons on the right (0 if the window has its native title bar).</summary>
    public void SetCaptionInset(double width) =>
        grdHeader.Margin = new Avalonia.Thickness(0, 0, width, grdHeader.Margin.Bottom);

    /// <summary>Column widths of the preview grid (saved settings).</summary>
    public void SetCompareColumns(CompareColumnLayout layout) => ctlCompare.SetColumnLayout(layout);

    /// <summary>
    /// Takes the comparison made by rclone as the job's preview (replacing the previous one); shown in the "Preview"
    /// tab if the job is the displayed one, kept for when it is displayed again otherwise.
    /// </summary>
    public void ShowPreview(BackupJob job, IReadOnlyList<CompareItem> items)
    {
        var preview = _previews.Set(job, items);
        if (job != _currentJob) return;
        ctlCompare.Show(preview);
        tabDetail.SelectedItem = tabPreview;
        UpdateRunState();
    }

    /// <summary>
    /// rclone started comparing the job's source and destination ("Preview"): until <see cref="CompareEnded"/>,
    /// the "Preview" tab says so (selected if the job is displayed) and the job can be neither previewed nor run.
    /// </summary>
    public void CompareStarted(BackupJob job, DateTime now)
    {
        _previews.StartCompare(job, now);
        if (job != _currentJob) return;
        ShowCurrentPreview();
        tabDetail.SelectedItem = tabPreview;
        UpdateRunState();
    }

    /// <summary>The comparison of the job ended: its preview is shown again (the previous one if it failed or was cancelled, until <see cref="ShowPreview"/>).</summary>
    public void CompareEnded(BackupJob job)
    {
        _previews.EndCompare(job);
        if (job != _currentJob) return;
        ShowCurrentPreview();
        UpdateRunState();
    }

    /// <summary>The job's settings changed what a comparison would find: its preview no longer says what a run would do.</summary>
    private void ForgetPreview(BackupJob job)
    {
        _previews.Forget(job);
        if (job == _currentJob) ShowCurrentPreview();
    }

    /// <summary>Shows the displayed job's preview in the "Preview" tab, or that rclone is comparing it.</summary>
    private void ShowCurrentPreview()
    {
        if (_currentJob is not { } job) return;
        if (_previews.ComparingSince(job) is { } since) ctlCompare.ShowComparing(since);
        else ctlCompare.Show(_previews.For(job));
    }

    /// <summary>Shows the rclone command of the job, if it is still the displayed one (Configuration tab, read-only).</summary>
    public void ShowCommand(BackupJob job, string command)
    {
        if (job == _currentJob) ctlConfig.ShowCommand(command);
    }

    /// <summary>Goes back to the Configuration tab and focuses the name (new job).</summary>
    public void FocusName()
    {
        tabDetail.SelectedIndex = 0;
        // Done once the layout has run: when the view has just been made visible (job created from the empty
        // state), the hidden "Create a job" button loses the focus during the layout, which would undo an earlier Focus().
        Dispatcher.UIThread.Post(() =>
        {
            txtJobName.Focus();
            txtJobName.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    // ------------------------------------------------------------------ Form

    // Every field is saved as soon as it changes; text boxes when they lose the focus.

    private void txtJobName_LostFocus(object? sender, FocusChangedEventArgs e) => SaveJob();

    private void ctlConfig_Changed(Unit _) => SaveJob();

    private void ctlConfig_ModeChanged(SyncMode _)
    {
        if (_currentJob is not null) ForgetPreview(_currentJob); // default actions depend on the mode
        UpdateRunState(); // the header shows the mode
    }

    // ------------------------------------------------------------------ Buttons and ⋯ menu

    private void btnPreview_Click(object? sender, RoutedEventArgs e)
    {
        if (_currentJob is null) return;
        SaveJob();
        _previewRequested.OnNext(_currentJob);
    }

    private void btnRun_Click(object? sender, RoutedEventArgs e)
    {
        if (_currentJob is null) return;
        SaveJob();
        _runRequested.OnNext(_currentJob);
    }

    private void btnStop_Click(object? sender, RoutedEventArgs e)
    {
        if (_currentJob is null) return;
        _stopRequested.OnNext(_currentJob);
    }

    private void mnuDuplicate_Click(object? sender, RoutedEventArgs e)
    {
        if (_currentJob is null) return;
        SaveJob();
        _duplicateRequested.OnNext(_currentJob);
    }

    private void mnuDelete_Click(object? sender, RoutedEventArgs e)
    {
        if (_currentJob is null) return;
        _deleteRequested.OnNext(_currentJob);
    }

    // ------------------------------------------------------------------ Run state

    private void UpdateRunState()
    {
        var job = _currentJob;
        if (job is null) return;
        var def = job.Definition;
        var run = job.RunState;
        var running = run.Status == JobStatus.Running;
        btnRun.IsVisible = !running;
        btnStop.IsVisible = running;
        // A run stopped midway left files in the preview: the next one goes on with them
        var resume = !running && ctlCompare.CanResume;
        lblRun.Opacity = resume ? 0 : 1;
        lblResume.Opacity = resume ? 1 : 0;
        ToolTip.SetTip(btnRun, resume ? Strings.Job_ResumeTip : null);
        // While rclone compares, the preview a run would follow is not known yet
        var comparing = _previews.ComparingSince(job) is not null;
        btnPreview.IsEnabled = !running && !comparing;
        btnRun.IsEnabled = !comparing;
        // A stopped run that "Resume" goes on with keeps its bar where it stopped
        pnlProgress.IsVisible = running || (resume && run.Stats is not null);
        // The run follows the actions chosen in the preview: they cannot change while it goes.
        ctlCompare.SetReadOnly(running);
        lblJobInfo.Text = $"{JobDisplay.ModeLabel(def.Mode)} · rclone {SyncModes.Subcommand(def.Mode)} · {JobDisplay.StatusText(run)}";

        if (pnlProgress.IsVisible)
        {
            prgJob.Value = run.Progress;
            lblProgressPercent.Text = string.Format(Strings.Common_Percent, run.Progress);
            lblProgressTitle.Text = JobProgressDisplay.Title(def, running);
            ToolTip.SetTip(lblProgressTitle, lblProgressTitle.Text);
            lblProgressStats.Text = run.Stats is not { } stats ? ""
                : running ? JobProgressDisplay.Stats(def, stats) : JobProgressDisplay.StoppedStats(stats);
        }
    }

    /// <summary>Whether the next run of the job goes on with the files a stopped run left in its preview, displayed or not (see <see cref="ComparePreview.CanResume"/>).</summary>
    public bool CanResume(BackupJob job) => _previews.For(job)?.CanResume ?? false;
}
