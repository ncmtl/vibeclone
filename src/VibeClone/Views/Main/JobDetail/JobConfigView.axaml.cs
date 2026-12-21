using System;
using System.Reactive;
using System.Reactive.Subjects;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using VibeClone.Localization;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Views.Main.JobDetail;

/// <summary>
/// "Configuration" tab of a job: paths, mode, options and filters (everything but the name, in the header of
/// JobDetailView). Reports each change at once (text boxes: when they lose the focus); JobDetailView copies the
/// form into the job.
/// </summary>
public partial class JobConfigView : UserControl
{
    private readonly Subject<Unit> _changed = new();
    private readonly Subject<SyncMode> _modeChanged = new();
    // While Load fills the controls: their change events are not reported.
    private bool _loading;
    // Puts "Copier" back on the button a moment after a copy.
    private readonly DispatcherTimer _copiedTimer = new() { Interval = CopiedFor };

    /// <summary>How long the copy button shows "✓ Copied".</summary>
    public static readonly TimeSpan CopiedFor = TimeSpan.FromSeconds(1.5);

    public JobConfigView()
    {
        InitializeComponent();
        _copiedTimer.Tick += (_, _) =>
        {
            _copiedTimer.Stop();
            ShowCopied(false);
        };
    }

    /// <summary>A field changed (not raised while loading a job).</summary>
    public IObservable<Unit> Changed => _changed;

    /// <summary>The mode changed (after Changed): the header and the preview depend on it.</summary>
    public IObservable<SyncMode> ModeChanged => _modeChanged;

    public SyncMode SelectedMode =>
        rdoSync.IsChecked == true ? SyncMode.Sync : rdoBisync.IsChecked == true ? SyncMode.Bisync : SyncMode.Copy;

    /// <summary>Fills the form from a job's definition, without reporting changes.</summary>
    public void Load(JobDefinition def)
    {
        _loading = true;
        txtSource.Text = def.Source;
        txtDestination.Text = def.Destination;
        rdoCopy.IsChecked = def.Mode == SyncMode.Copy;
        rdoSync.IsChecked = def.Mode == SyncMode.Sync;
        rdoBisync.IsChecked = def.Mode == SyncMode.Bisync;
        cboCompare.SelectedIndex = JobForm.CompareToIndex(def.Compare);
        cboDeletion.SelectedIndex = JobForm.DeletionToIndex(def.Deletion);
        txtBackupDir.Text = def.BackupDir;
        txtBackupDir.IsVisible = def.Deletion == DeletionMode.MoveToBackupDir;
        numTransfers.Value = def.Transfers;
        txtBwLimit.Text = def.BwLimit;
        txtInclude.Text = JobForm.RulesToText(def.Include);
        txtExclude.Text = JobForm.RulesToText(def.Exclude);
        chkExcludeSystem.IsChecked = def.ExcludeSystem;
        chkExcludeTemp.IsChecked = def.ExcludeTemp;
        chkExcludeDev.IsChecked = def.ExcludeDev;
        UpdateLocationHints();
        UpdateExcludeWarning();
        UpdateModeDisplay();
        txtCommand.Text = ""; // the parent shows the new job's command (ShowCommand)
        ShowCopied(false);
        _loading = false;
    }

    /// <summary>Shows the rclone command of the job (read-only, can be selected and copied).</summary>
    public void ShowCommand(string command) => txtCommand.Text = command;

    private async void btnCopyCommand_Click(object? sender, RoutedEventArgs e)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null || string.IsNullOrEmpty(txtCommand.Text)) return;
        await clipboard.SetTextAsync(txtCommand.Text);
        ShowCopied(true);
        _copiedTimer.Stop(); // a new click restarts the wait
        _copiedTimer.Start();
    }

    /// <summary>"✓ Copied" instead of "Copy" on the button (or back).</summary>
    private void ShowCopied(bool copied)
    {
        lblCopy.Opacity = copied ? 0 : 1;
        lblCopied.Opacity = copied ? 1 : 0;
    }

    /// <summary>Copies the form into a job's definition (the name aside).</summary>
    public void CopyTo(JobDefinition def)
    {
        def.Source = JobForm.TextToPath(txtSource.Text);
        def.Destination = JobForm.TextToPath(txtDestination.Text);
        def.Mode = SelectedMode;
        def.Compare = JobForm.IndexToCompare(cboCompare.SelectedIndex);
        def.Deletion = JobForm.IndexToDeletion(cboDeletion.SelectedIndex);
        def.BackupDir = JobForm.TextToPath(txtBackupDir.Text);
        def.Transfers = (int)(numTransfers.Value ?? SyncRequest.DefaultTransfers);
        def.BwLimit = txtBwLimit.Text ?? "";
        def.Include.Clear();
        def.Include.AddRange(JobForm.TextToRules(txtInclude.Text));
        def.Exclude.Clear();
        def.Exclude.AddRange(JobForm.TextToRules(txtExclude.Text));
        def.ExcludeSystem = chkExcludeSystem.IsChecked == true;
        def.ExcludeTemp = chkExcludeTemp.IsChecked == true;
        def.ExcludeDev = chkExcludeDev.IsChecked == true;
    }

    private void ReportChange()
    {
        if (!_loading) _changed.OnNext(Unit.Default);
    }

    private void UpdateLocationHints()
    {
        lblSourceInfo.Text = JobForm.DescribeLocation(txtSource.Text);
        lblDestinationInfo.Text = JobForm.DescribeLocation(txtDestination.Text);
    }

    private void UpdateExcludeWarning()
    {
        var warning = JobForm.FolderRulesWarning(JobForm.TextToRules(txtExclude.Text));
        lblExcludeWarning.Text = warning;
        pnlExcludeWarning.IsVisible = warning is not null;
    }

    private void UpdateModeDisplay()
    {
        lblArrow.Text = JobDisplay.ModeArrow(SelectedMode);
        lblModeDescription.Text = JobDisplay.ModeDescription(SelectedMode);
    }

    // ------------------------------------------------------------------ Events

    private void txtField_LostFocus(object? sender, FocusChangedEventArgs e)
    {
        if (_loading) return;
        UpdateLocationHints();
        UpdateExcludeWarning();
        ReportChange();
    }

    // Combo boxes, number of transfers, exclusion check boxes
    private void field_Changed(object? sender, RoutedEventArgs e) => ReportChange();

    private void rdoMode_Changed(object? sender, RoutedEventArgs e)
    {
        if (_loading) return;
        UpdateModeDisplay();
        ReportChange();
        _modeChanged.OnNext(SelectedMode);
    }

    private void cboDeletion_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // Also raised while InitializeComponent builds the combo box, before txtBackupDir exists
        if (txtBackupDir is not null) txtBackupDir.IsVisible = JobForm.IndexToDeletion(cboDeletion.SelectedIndex) == DeletionMode.MoveToBackupDir;
        ReportChange();
    }

    private async void btnBrowseSource_Click(object? sender, RoutedEventArgs e) => await BrowseInto(txtSource);

    private async void btnBrowseDestination_Click(object? sender, RoutedEventArgs e) => await BrowseInto(txtDestination);

    private async Task BrowseInto(TextBox target)
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) return;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Strings.Config_ChooseFolder, AllowMultiple = false });
        var path = folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
        if (path is null) return;
        target.Text = path;
        UpdateLocationHints();
        ReportChange();
    }
}
