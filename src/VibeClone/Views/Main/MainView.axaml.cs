using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using VibeClone.Localization;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Services.Logs;
using VibeClone.Services.Rclone;
using VibeClone.Services.Settings;
using VibeClone.Services.Shell;
using VibeClone.Services.Updates;
using VibeClone.Views.Dialogs;
using VibeClone.Views.Main.JobDetail;
using VibeClone.Views.Main.JobDetail.Compare;
using VibeClone.Views.Main.Messages;
using VibeClone.Views.Main.Run;

namespace VibeClone.Views.Main;

// Main content: owns the job list and wires JobListView and JobDetailView together. Jobs are persisted by JobStore;
// previews and runs go through IRclone (the real rclone, or its simulation with VIBECLONE_RCLONE=mock).
public partial class MainView : UserControl, IJobRunView
{
    private readonly List<BackupJob> _jobs = new();
    private readonly JobStore _store;
    private readonly SettingsStore _settingsStore;
    private readonly IRclone _rclone;
    private readonly IShellLauncher _launcher;
    private readonly JobRunner _runner;
    private readonly IAppUpdater _updater;
    // Version found by the last update check (null: none), installed by "Install and restart" or on exit.
    private string? _availableUpdate;
    // The update is being downloaded: its progress is shown (late progress reports are ignored afterwards).
    private bool _downloadingUpdate;
    // Version downloaded (null: none yet), installed when VibeClone closes unless installed at once.
    private string? _downloadedUpdate;
    // The installer was started (install and restart, or on exit): not again.
    private bool _updateInstallStarted;
    // Incremented on each update check: a startup check answered after one asked by the user is ignored.
    private int _updateCheckNumber;
    // A "not available yet" message is open ("Run all jobs" would show one per job otherwise).
    private bool _unavailableShown;

    // Jobs being compared for a preview, with what cancels it.
    private readonly Dictionary<BackupJob, CancellationTokenSource> _comparisons = new();

    private AppSettings _settings = new();
    // The settings file could not be read: do not overwrite it.
    private bool _settingsSaveDisabled;
    // Latest rclone check (started at load and after each settings change).
    private Task<RcloneInfo> _rcloneCheck = Task.FromResult(new RcloneInfo(RcloneState.NotFound));
    // Incremented on each check: only the latest result is shown.
    private int _rcloneCheckNumber;

    // The jobs file could not be read: do not overwrite it.
    private bool _saveDisabled;
    // The save error has already been reported (no new message while it keeps failing).
    private bool _saveErrorShown;
    // Messages to show once the window is open (loading problems).
    private readonly List<(string Heading, string Message)> _startupMessages = new();

    /// <summary>The application's view: real data folder, real rclone unless VIBECLONE_RCLONE=mock.</summary>
    public MainView() : this(JobStore.Default, SettingsStore.Default, RcloneSelector.FromEnvironment())
    {
    }

    /// <summary>
    /// View working on the given stores and rclone (tests: temporary folder, fake rclone); log files and folders opened
    /// by <paramref name="launcher"/> (the system shell by default), updates through <paramref name="updater"/> (Velopack
    /// by default, from the repository set at build time).
    /// </summary>
    public MainView(JobStore store, SettingsStore settingsStore, IRclone rclone, IShellLauncher? launcher = null,
        IAppUpdater? updater = null)
    {
        _store = store;
        _settingsStore = settingsStore;
        _rclone = rclone;
        _launcher = launcher ?? new ShellLauncher();
        _updater = updater ?? VelopackUpdater.FromAssembly();
        _runner = new JobRunner(rclone, this, () => _settings, store.FolderPath);
        InitializeComponent();
        SubscribeToViews();
        ctlJobList.SetMockNote(rclone.IsMock);
        ctlSettings.SetMockNote(rclone.IsMock);
        ctlJobList.SetVersion(AppVersion.Current);
        ctlSettings.SetVersion(AppVersion.Current);
        ctlSettings.SetUpdateStatus(UpdateDisplay.NotChecked);

        LoadSettings();
        ctlJobDetail.SetCompareColumns(CompareColumnLayout.FromSaved(_settings.PreviewSizeColumnWidth, _settings.PreviewDateColumnWidth));
        _rcloneCheck = CheckRcloneAsync();
        LoadJobs();
        foreach (var job in _jobs)
            ctlJobList.AddJob(job);
        ctlJobList.SelectFirst();
        // No job to select: show the empty state.
        if (ctlJobList.SelectedJob is null) ShowJob(null);
    }

    /// <summary>Width of the system buttons at the top right (0 if the window keeps its native title bar).</summary>
    public void SetCaptionInset(double width)
    {
        ctlJobDetail.SetCaptionInset(width);
        ctlSettings.SetCaptionInset(width);
    }

    /// <summary>
    /// Called by the window once shown: looks for an update in the background (see CheckUpdatesAtStartupAsync), reports
    /// any loading problem, then a missing or unusable rclone.
    /// </summary>
    public async Task OnWindowOpenedAsync()
    {
        // In the background: the messages below do not wait for it
        _ = CheckUpdatesAtStartupAsync();
        if (OwnerWindow is not { } owner) return;
        var messages = _startupMessages.ToList();
        _startupMessages.Clear();
        foreach (var (heading, message) in messages)
            await MessageDialog.ShowAsync(owner, heading, message);
        await ReportRcloneProblemAsync(await _rcloneCheck, Strings.Window_Later);
    }

    /// <summary>
    /// Saves the current forms (job, settings) then all jobs (called on close).
    /// Returns false with the jobs save error message if saving failed.
    /// </summary>
    public bool TrySaveAll(out string? error)
    {
        error = null;
        ctlJobDetail.SaveJob();
        ctlSettings.CommitChanges();
        if (_saveDisabled) return true;
        try
        {
            _store.SaveAll(_jobs);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>How long closing waits for the stopped runs to end.</summary>
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Jobs are running: to ask about before closing (<see cref="ConfirmStopRunsAsync"/>), rclone would go on alone.</summary>
    public bool HasRuns => _runner.Running.Count > 0;

    /// <summary>
    /// Asks whether to stop the running jobs to close the window. If so, stops them, waits until their outcome is in the
    /// history and returns true; false to keep the window open.
    /// </summary>
    public async Task<bool> ConfirmStopRunsAsync()
    {
        if (OwnerWindow is not { } owner) return true;
        var (heading, message) = CloseMessages.JobsRunning(_runner.Running.Select(j => j.Definition.Name).ToList());
        if (!await MessageDialog.ShowAsync(owner, heading, message, CloseMessages.StopAndQuit, CloseMessages.Continue)) return false;
        await _runner.StopAllAsync(StopTimeout);
        return true;
    }

    /// <summary>Stops the running jobs at once, without asking or waiting (the system is shutting down).</summary>
    public void StopRuns() => _runner.StopAll();

    /// <summary>Cancels the comparisons made for a preview (the window is closing): nothing is lost, so without asking.</summary>
    public void CancelPreviews()
    {
        foreach (var comparison in _comparisons.Values.ToList()) comparison.Cancel();
    }

    /// <summary>Main window as it was at the last close (settings.json); null: never saved.</summary>
    public WindowPlacement? SavedWindowPlacement => _settings.Window;

    /// <summary>
    /// Saves the main window's placement (called on close, after <see cref="TrySaveAll"/>). Quietly: a failure only
    /// means the window opens at its default place next time, not worth a message while quitting.
    /// </summary>
    public void SaveWindowPlacement(WindowPlacement placement)
    {
        _settings.Window = placement;
        if (_settingsSaveDisabled) return;
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    // ------------------------------------------------------------------ Storage

    private Window? OwnerWindow => TopLevel.GetTopLevel(this) as Window;

    private void LoadJobs()
    {
        try
        {
            var result = _store.LoadAll();
            _jobs.AddRange(result.Jobs);
            if (StorageMessages.LoadIssues(result.Issues) is { } message) _startupMessages.Add(message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _saveDisabled = true;
            _startupMessages.Add(StorageMessages.JobsUnreadable(ex.Message, _store.FolderPath));
        }
    }

    private void LoadSettings()
    {
        try
        {
            var result = _settingsStore.Load();
            _settings = result.Settings;
            if (result.MovedAsideTo is { } movedTo) _startupMessages.Add(StorageMessages.SettingsMovedAside(movedTo));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _settingsSaveDisabled = true;
            _startupMessages.Add(StorageMessages.SettingsUnreadable(ex.Message, _settingsStore.FilePath));
        }
    }

    private void SaveSettings()
    {
        if (_settingsSaveDisabled) return;
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (OwnerWindow is not { } owner) return;
            var (heading, message) = StorageMessages.SettingsNotSaved(ex.Message, _settingsStore.FilePath);
            _ = MessageDialog.ShowAsync(owner, heading, message);
        }
    }

    // ------------------------------------------------------------------ rclone and settings

    /// <summary>Looks for rclone with the current settings and shows the result (job list and settings panel).</summary>
    private async Task<RcloneInfo> CheckRcloneAsync()
    {
        var number = ++_rcloneCheckNumber;
        ShowRcloneStatus(null);
        var info = await _rclone.DetectAsync(_settings.RclonePath);
        if (number == _rcloneCheckNumber) ShowRcloneStatus(info);
        return info;
    }

    private void ShowRcloneStatus(RcloneInfo? info)
    {
        ctlJobList.SetRcloneStatus(info);
        ctlSettings.SetRcloneStatus(info);
    }

    /// <summary>True if rclone can be used; otherwise explains why (with a shortcut to the settings).</summary>
    private async Task<bool> EnsureRcloneReadyAsync()
    {
        var info = await _rcloneCheck;
        if (info.IsReady) return true;
        await ReportRcloneProblemAsync(info, Strings.Common_Close);
        return false;
    }

    private async Task ReportRcloneProblemAsync(RcloneInfo info, string closeText)
    {
        if (RcloneDisplay.Problem(info) is not { } problem || OwnerWindow is not { } owner) return;
        if (await MessageDialog.ShowAsync(owner, problem.Heading, problem.Message, Strings.Window_OpenSettings, closeText))
            ShowSettings();
    }

    private void ctlSettings_SettingsChanged(AppSettings settings)
    {
        var rcloneChanged = settings.RclonePath != _settings.RclonePath;
        // Only what the settings screen edits: it never writes back its copy of the others (column widths, window)
        _settings.Language = settings.Language;
        _settings.RclonePath = settings.RclonePath;
        _settings.LogsFolder = settings.LogsFolder;
        _settings.LogsToKeep = settings.LogsToKeep;
        _settings.CheckUpdatesAtStartup = settings.CheckUpdatesAtStartup;
        SaveSettings();
        if (rcloneChanged) _rcloneCheck = CheckRcloneAsync();
    }

    private void ctlSettings_RcloneTestRequested(Unit _) => _rcloneCheck = CheckRcloneAsync();

    // ------------------------------------------------------------------ Updates

    /// <summary>
    /// Quiet check when the window opens, unless turned off in the settings. A version found is downloaded in the
    /// background, then installed when VibeClone closes (see <see cref="InstallUpdateOnExit"/>), or at once from the
    /// sidebar button. Nothing is said when up to date, not installed or when the check fails (offline…); a download that
    /// fails leaves the version offered, to install by hand.
    /// </summary>
    private async Task CheckUpdatesAtStartupAsync()
    {
        if (!_settings.CheckUpdatesAtStartup) return;
        var number = ++_updateCheckNumber;
        var result = await _updater.CheckAsync();
        if (number != _updateCheckNumber || result.State != UpdateCheckState.Available || result.Version is not { } version)
            return;
        _availableUpdate = version;
        if (await DownloadUpdateAsync(version) is null) ShowUpdateReady(version);
        else ShowUpdateCheck(result);
    }

    private async void ctlSettings_UpdateCheckRequested(Unit _)
    {
        var number = ++_updateCheckNumber;
        ctlSettings.SetUpdateStatus(UpdateDisplay.Checking);
        var result = await _updater.CheckAsync();
        if (number == _updateCheckNumber) ShowUpdateCheck(result);
    }

    /// <summary>
    /// Remembers the version found (if any) and shows it in the settings and the sidebar (ready if already downloaded).
    /// </summary>
    private void ShowUpdateCheck(UpdateCheckResult result)
    {
        _availableUpdate = result.State == UpdateCheckState.Available ? result.Version : null;
        if (_availableUpdate is { } version && version == _downloadedUpdate)
        {
            ShowUpdateReady(version);
            return;
        }
        ctlSettings.SetUpdateStatus(UpdateDisplay.CheckResult(result));
        ctlJobList.SetUpdateButton(_availableUpdate is { } available ? UpdateDisplay.SidebarAvailable(available) : null);
    }

    /// <summary>The version is downloaded: installed when VibeClone closes, or at once from the sidebar or the settings.</summary>
    private void ShowUpdateReady(string version)
    {
        ctlSettings.SetUpdateStatus(UpdateDisplay.Ready(version));
        ctlJobList.SetUpdateButton(UpdateDisplay.SidebarReady(version));
    }

    /// <summary>
    /// Downloads <paramref name="version"/>, its progress shown in the sidebar button and in the settings (their buttons
    /// disabled meanwhile). Returns null once downloaded, otherwise the download's error message.
    /// </summary>
    private async Task<string?> DownloadUpdateAsync(string version)
    {
        ShowDownloadProgress(version, 0);
        _downloadingUpdate = true;
        try
        {
            // Reported from Velopack's download thread
            await _updater.DownloadAsync(percent => Dispatcher.UIThread.Post(() =>
            {
                if (_downloadingUpdate) ShowDownloadProgress(version, percent);
            }));
            _downloadedUpdate = version;
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
        finally
        {
            _downloadingUpdate = false;
        }
    }

    private void ShowDownloadProgress(string version, int percent)
    {
        ctlSettings.SetUpdateStatus(UpdateDisplay.Downloading(version, percent));
        ctlJobList.SetUpdateButton(UpdateDisplay.SidebarDownloading(version, percent));
    }

    /// <summary>The sidebar's update button: shows the settings, where the download and install are followed.</summary>
    private void ctlJobList_UpdateRequested(Unit _)
    {
        ShowSettings();
        InstallUpdate();
    }

    private void ctlSettings_UpdateInstallRequested(Unit _) => InstallUpdate();

    /// <summary>
    /// Installs the version found now: downloads it unless already done, then closes the window (jobs and settings saved
    /// as usual) so the installer can replace the application and restart it. Not while jobs are running: closing would
    /// stop them.
    /// </summary>
    private async void InstallUpdate()
    {
        // Already downloading (button clicked again, or the startup download is not over)
        if (_downloadingUpdate || _availableUpdate is not { } version) return;
        if (IsAnyJobRunning)
        {
            ShowMessage(UpdateDisplay.RunsInProgress);
            return;
        }

        if (_downloadedUpdate != version)
        {
            if (await DownloadUpdateAsync(version) is { } error)
            {
                ctlSettings.SetUpdateStatus(UpdateDisplay.DownloadFailed(version, error));
                ctlJobList.SetUpdateButton(UpdateDisplay.SidebarAvailable(version));
                return;
            }
            // A job may have been started during the download: the version is installed when VibeClone closes instead
            if (IsAnyJobRunning)
            {
                ShowUpdateReady(version);
                ShowMessage(UpdateDisplay.RunsInProgress);
                return;
            }
        }

        ctlSettings.SetUpdateStatus(UpdateDisplay.Installing(version));
        try
        {
            _updater.InstallOnExit(restart: true);
        }
        catch (Exception ex)
        {
            ctlSettings.SetUpdateStatus(UpdateDisplay.InstallFailed(version, ex.Message));
            return;
        }
        _updateInstallStarted = true;
        OwnerWindow?.Close();
    }

    /// <summary>
    /// Called by the window when it closes: a version downloaded but not installed yet is installed once VibeClone has
    /// quit, quietly and without restarting it. A failure is not reported (the window is closing): the version is found
    /// again at the next start.
    /// </summary>
    public void InstallUpdateOnExit()
    {
        if (_updateInstallStarted || _downloadedUpdate is not { } version || version != _availableUpdate) return;
        _updateInstallStarted = true;
        try
        {
            _updater.InstallOnExit(restart: false);
        }
        catch (Exception)
        {
            // Nothing to tell: the window is closing
        }
    }

    private bool IsAnyJobRunning => _jobs.Any(j => j.RunState.Status == JobStatus.Running);

    private void ctlJobDetail_CompareColumnsResized(CompareColumnLayout layout)
    {
        _settings.PreviewSizeColumnWidth = layout.SizeWidth;
        _settings.PreviewDateColumnWidth = layout.DateWidth;
        SaveSettings();
    }

    // ------------------------------------------------------------------ Log files

    /// <summary>Opens a run's log file (the application set for .log files); says so if it is gone or cannot be opened.</summary>
    private void ctlJobDetail_LogFileRequested(string path)
    {
        if (!File.Exists(path)) ShowMessage(LogMessages.FileMissing(path));
        else if (_launcher.Open(path) is { } error) ShowMessage(LogMessages.NotOpened(path, error));
    }

    /// <summary>Opens the folder of the job's logs in Explorer; says so if the job has no log yet.</summary>
    private void ctlJobDetail_LogsFolderRequested(BackupJob job)
    {
        var folder = RunLogFile.JobFolder(_settings.ResolveLogsFolder(_store.FolderPath), job.Definition.Id);
        if (!Directory.Exists(folder)) ShowMessage(LogMessages.FolderMissing(folder));
        else if (_launcher.Open(folder) is { } error) ShowMessage(LogMessages.NotOpened(folder, error));
    }

    private void ShowMessage((string Heading, string Message) message)
    {
        if (OwnerWindow is { } owner) _ = MessageDialog.ShowAsync(owner, message.Heading, message.Message);
    }

    private void SaveJobs()
    {
        if (_saveDisabled) return;
        try
        {
            _store.SaveAll(_jobs);
            _saveErrorShown = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (_saveErrorShown || OwnerWindow is not { } owner) return;
            _saveErrorShown = true;
            var (heading, message) = StorageMessages.JobsNotSaved(ex.Message, _store.FolderPath);
            _ = MessageDialog.ShowAsync(owner, heading, message);
        }
    }

    // ------------------------------------------------------------------ Job list

    private void ctlJobList_JobSelected(BackupJob? job) => ShowJob(job);

    private void ctlJobList_NewJobRequested(Unit _) => AddNewJob();

    /// <summary>The user moved a job: the jobs are saved in the list's order (also the order of "Run all jobs").</summary>
    private void ctlJobList_JobsReordered(IReadOnlyList<BackupJob> order)
    {
        _jobs.Clear();
        _jobs.AddRange(order);
        SaveJobs();
    }

    private async void ctlJobList_RunAllRequested(Unit _)
    {
        ctlJobDetail.SaveJob();
        if (!await EnsureRcloneReadyAsync() || !await EnsureCanRunAsync()) return;
        // All at once; each one records its own outcome.
        await Task.WhenAll(_jobs.Where(j => j.RunState.Status != JobStatus.Running).ToList().Select(_runner.RunAsync));
    }

    // ------------------------------------------------------------------ Job details

    private void ctlJobDetail_JobEdited(BackupJob job)
    {
        ctlJobList.RefreshJob(job);
        ShowCommand(job);
        SaveJobs();
    }

    /// <summary>
    /// Exclusions removed from a bidirectional job: if rclone bisync has already run it (its listings are there), says
    /// what its next run will do with the files they left out. Nothing to say before a first run (--resync).
    /// </summary>
    private void ctlJobDetail_BisyncExclusionsRemoved((BackupJob Job, IReadOnlyList<string> Removed) change)
    {
        if (!_store.HasBisyncListings(change.Job.Definition) || OwnerWindow is not { } owner) return;
        var (heading, message) = BisyncMessages.ExclusionsRemoved(change.Removed);
        _ = MessageDialog.ShowAsync(owner, heading, message);
    }

    /// <summary>Shows the rclone command of the job in its details (the real one, or the simulation's look-alike).</summary>
    private void ShowCommand(BackupJob job) => ctlJobDetail.ShowCommand(job, _rclone.CommandLine(JobDisplay.CommandRequest(job.Definition)));

    private void ctlJobList_SettingsRequested(Unit _) => ShowSettings();

    private async void ctlJobDetail_RunRequested(BackupJob job)
    {
        if (await EnsureRcloneReadyAsync() && await EnsureCanRunAsync()) await _runner.RunAsync(job);
    }

    private async void ctlJobDetail_PreviewRequested(BackupJob job)
    {
        if (!await EnsureRcloneReadyAsync()) return;
        if (!_rclone.CanCompare)
        {
            await ShowUnavailableAsync(RcloneDisplay.PreviewUnavailable);
            return;
        }
        // "Preview" clicked twice before the first comparison started
        if (_comparisons.ContainsKey(job)) return;
        IReadOnlyList<CompareItem>? items = null;
        string? error = null;
        using var cancel = new CancellationTokenSource();
        _comparisons[job] = cancel;
        // Big folders take long to list: the job says it is being compared meanwhile
        ctlJobDetail.CompareStarted(job, DateTime.Now);
        try
        {
            items = await _rclone.CompareAsync(job.Definition.ToSyncRequest(_store.FolderPath), cancel.Token);
        }
        catch (OperationCanceledException)
        {
            // Handled below, like a cancellation that came too late to stop rclone
        }
        catch (RcloneOperationException ex)
        {
            error = ex.Message;
        }
        finally
        {
            _comparisons.Remove(job);
            ctlJobDetail.CompareEnded(job);
        }
        // Cancelled: the previous preview is shown again, if any
        if (cancel.IsCancellationRequested) return;
        if (error is not null)
        {
            await ShowUnavailableAsync(RcloneDisplay.PreviewFailed(error));
            return;
        }
        ctlJobDetail.ShowPreview(job, items!);
    }

    private void ctlJobDetail_PreviewCancelRequested(BackupJob job) => CancelPreview(job);

    private void CancelPreview(BackupJob job)
    {
        if (_comparisons.TryGetValue(job, out var comparison)) comparison.Cancel();
    }

    private void ctlNoJob_NewJobRequested(Unit _) => AddNewJob();

    private void ctlJobDetail_DuplicateRequested(BackupJob job)
    {
        var copy = job.Definition.Clone();
        copy.Name = JobDisplay.CopyName(copy.Name);
        AddJob(new BackupJob(copy));
    }

    private void ctlJobDetail_DeleteRequested(BackupJob job)
    {
        _runner.Stop(job);
        CancelPreview(job);
        _jobs.Remove(job);
        _store.DeleteBisyncWorkDirs(job.Definition.Id);
        ctlJobDetail.ForgetJob(job);
        ctlJobList.RemoveJob(job);
        if (ctlJobList.SelectedJob is null) ShowJob(null);
        SaveJobs();
    }

    private void ctlJobDetail_StopRequested(BackupJob job) => _runner.Stop(job);

    /// <summary>Wires the child views' notifications to the handlers below (before any job is loaded).</summary>
    private void SubscribeToViews()
    {
        ctlJobList.JobSelected.Subscribe(ctlJobList_JobSelected);
        ctlJobList.NewJobRequested.Subscribe(ctlJobList_NewJobRequested);
        ctlJobList.RunAllRequested.Subscribe(ctlJobList_RunAllRequested);
        ctlJobList.SettingsRequested.Subscribe(ctlJobList_SettingsRequested);
        ctlJobList.UpdateRequested.Subscribe(ctlJobList_UpdateRequested);
        ctlJobList.JobsReordered.Subscribe(ctlJobList_JobsReordered);

        ctlJobDetail.JobEdited.Subscribe(ctlJobDetail_JobEdited);
        ctlJobDetail.BisyncExclusionsRemoved.Subscribe(ctlJobDetail_BisyncExclusionsRemoved);
        ctlJobDetail.RunRequested.Subscribe(ctlJobDetail_RunRequested);
        ctlJobDetail.PreviewRequested.Subscribe(ctlJobDetail_PreviewRequested);
        ctlJobDetail.PreviewCancelRequested.Subscribe(ctlJobDetail_PreviewCancelRequested);
        ctlJobDetail.StopRequested.Subscribe(ctlJobDetail_StopRequested);
        ctlJobDetail.DuplicateRequested.Subscribe(ctlJobDetail_DuplicateRequested);
        ctlJobDetail.DeleteRequested.Subscribe(ctlJobDetail_DeleteRequested);
        ctlJobDetail.CompareColumnsResized.Subscribe(ctlJobDetail_CompareColumnsResized);
        ctlJobDetail.LogFileRequested.Subscribe(ctlJobDetail_LogFileRequested);
        ctlJobDetail.LogsFolderRequested.Subscribe(ctlJobDetail_LogsFolderRequested);

        ctlNoJob.NewJobRequested.Subscribe(ctlNoJob_NewJobRequested);

        ctlSettings.SettingsChanged.Subscribe(ctlSettings_SettingsChanged);
        ctlSettings.RcloneTestRequested.Subscribe(ctlSettings_RcloneTestRequested);
        ctlSettings.UpdateCheckRequested.Subscribe(ctlSettings_UpdateCheckRequested);
        ctlSettings.UpdateInstallRequested.Subscribe(ctlSettings_UpdateInstallRequested);
    }

    /// <summary>Shows the job's details, or the empty state if there is no job.</summary>
    private void ShowJob(BackupJob? job)
    {
        ctlJobDetail.LoadJob(job);
        if (job is not null) ShowCommand(job);
        ctlJobDetail.IsVisible = job is not null;
        ctlNoJob.IsVisible = job is null;
        ctlSettings.IsVisible = false;
        ctlJobList.SetSettingsActive(false);
    }

    /// <summary>Shows the settings in the right panel; selecting a job goes back to its details.</summary>
    private void ShowSettings()
    {
        // Deselecting saves the current job and shows the empty state, replaced just below.
        ctlJobList.ClearSelection();
        ctlJobDetail.LoadJob(null);
        ctlSettings.LoadSettings(_settings, _store.FolderPath);
        ctlJobDetail.IsVisible = false;
        ctlNoJob.IsVisible = false;
        ctlSettings.IsVisible = true;
        ctlJobList.SetSettingsActive(true);
    }

    private void AddNewJob() => AddJob(new BackupJob(new JobDefinition { Name = JobDisplay.NewJobName }));

    private void AddJob(BackupJob job)
    {
        _jobs.Add(job);
        ctlJobList.AddJob(job, select: true);
        ctlJobDetail.FocusName();
        SaveJobs();
    }

    /// <summary>True if rclone can run jobs; otherwise says it is not available yet (real rclone before step 2).</summary>
    private async Task<bool> EnsureCanRunAsync()
    {
        if (_rclone.CanRun) return true;
        await ShowUnavailableAsync(RcloneDisplay.RunUnavailable);
        return false;
    }

    private async Task ShowUnavailableAsync((string Heading, string Message) unavailable)
    {
        if (_unavailableShown || OwnerWindow is not { } owner) return;
        _unavailableShown = true;
        try
        {
            await MessageDialog.ShowAsync(owner, unavailable.Heading, unavailable.Message);
        }
        finally
        {
            _unavailableShown = false;
        }
    }

    // ------------------------------------------------------------------ Runs (IJobRunView, for JobRunner)

    bool IJobRunView.CanResume(BackupJob job) => ctlJobDetail.CanResume(job);

    IReadOnlyList<FileTransfer>? IJobRunView.PreviewPlan(BackupJob job) => ctlJobDetail.PreviewPlan(job);

    void IJobRunView.ShowPreview(BackupJob job, IReadOnlyList<CompareItem> items) => ctlJobDetail.ShowPreview(job, items);

    void IJobRunView.JobChanged(BackupJob job)
    {
        ctlJobList.RefreshJob(job);
        ctlJobDetail.RefreshJob(job);
    }

    void IJobRunView.ShowRunProgress(BackupJob job, RunProgress report, DateTime now) => ctlJobDetail.ShowRunProgress(job, report, now);

    void IJobRunView.RunEnded(BackupJob job, bool completed)
    {
        ctlJobDetail.RefreshRuns(job, completed);
        SaveJobs();
    }
}
