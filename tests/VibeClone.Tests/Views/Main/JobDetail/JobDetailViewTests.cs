using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Rclone.Mock;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail;
using VibeClone.Views.Main.JobDetail.Compare;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main.JobDetail;

// Headless UI tests of the job form: every change is copied into the job and reported (JobEdited) right away,
// text boxes when they lose the focus; nothing is reported when nothing changed.
public class JobDetailViewTests
{
    private readonly JobDetailView _view = new();
    private readonly Window _window;
    private readonly List<BackupJob> _edited = new();
    private readonly BackupJob _job;

    public JobDetailViewTests()
    {
        _window = new Window { Content = _view, Width = 1100, Height = 800 };
        _window.Show();
        _view.JobEdited.Subscribe(_edited.Add);
        _job = NewJob("Photos");
        _view.LoadJob(_job);
    }

    private static BackupJob NewJob(string name) =>
        new(new JobDefinition { Name = name, Source = @"C:\Photos", Destination = @"D:\Backup" });

    /// <summary>A control of the view, or of its Configuration tab (JobConfigView).</summary>
    private T Control<T>(string name) where T : Control =>
        _view.FindControl<T>(name) ?? _view.FindControl<JobConfigView>("ctlConfig")!.FindControl<T>(name)!;

    /// <summary>Focuses the text box and replaces its text by typing (the focus stays there).</summary>
    private void Type(string textBoxName, string text)
    {
        var textBox = Control<TextBox>(textBoxName);
        textBox.Focus();
        textBox.SelectAll();
        _window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        _window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Moves the focus to a control outside the text boxes.</summary>
    private void LeaveField()
    {
        Control<Button>("btnPreview").Focus();
        Dispatcher.UIThread.RunJobs();
    }

    // ------------------------------------------------------------------ Load

    [AvaloniaFact]
    public void LoadJob_NothingReported()
    {
        _view.LoadJob(NewJob("Documents"));
        _view.LoadJob(_job);

        Assert.Empty(_edited);
    }

    [AvaloniaFact]
    public void SaveJob_NothingChanged_NothingReported()
    {
        _view.SaveJob();

        Assert.Empty(_edited);
    }

    [AvaloniaFact]
    public void FocusLeftWithoutChange_NothingReported()
    {
        Control<TextBox>("txtSource").Focus();
        LeaveField();

        Assert.Empty(_edited);
    }

    // ------------------------------------------------------------------ Text boxes

    [AvaloniaFact]
    public void Source_SavedWhenFocusLost()
    {
        Type("txtSource", "nas:photos");
        Assert.Empty(_edited);

        LeaveField();

        Assert.Same(_job, Assert.Single(_edited));
        Assert.Equal("nas:photos", _job.Definition.Source);
        Assert.Equal("Remote rclone « nas »", Control<TextBlock>("lblSourceInfo").Text);
    }

    [AvaloniaFact]
    public void Name_SavedTrimmedWhenFocusLost()
    {
        Type("txtJobName", "  Mes photos  ");
        LeaveField();

        Assert.Single(_edited);
        Assert.Equal("Mes photos", _job.Definition.Name);
    }

    [AvaloniaFact]
    public void Name_Cleared_SavedAsSansNomAndShown()
    {
        Type("txtJobName", "");
        LeaveField();

        Assert.Equal("Sans nom", _job.Definition.Name);
        Assert.Equal("Sans nom", Control<TextBox>("txtJobName").Text);
    }

    [AvaloniaFact]
    public void OtherTextBoxes_SavedWhenFocusLost()
    {
        Type("txtDestination", @"E:\Backup");
        Type("txtBwLimit", "10M");
        Type("txtExclude", "*.tmp");
        LeaveField();

        Assert.Equal(3, _edited.Count); // each field reported when it lost the focus
        Assert.Equal(@"E:\Backup", _job.Definition.Destination);
        Assert.Equal("10M", _job.Definition.BwLimit);
        Assert.Equal(["*.tmp"], _job.Definition.Exclude);
    }

    [AvaloniaFact]
    public void SameEditReportedOnce()
    {
        Type("txtSource", @"C:\Autre");
        LeaveField();
        Control<TextBox>("txtSource").Focus();
        LeaveField();

        Assert.Single(_edited);
    }

    // ------------------------------------------------------------------ Immediate controls

    [AvaloniaFact]
    public void Mode_SavedAtOnce()
    {
        Control<RadioButton>("rdoSync").IsChecked = true;

        Assert.Single(_edited);
        Assert.Equal(SyncMode.Sync, _job.Definition.Mode);
    }

    [AvaloniaFact]
    public void Compare_SavedAtOnce()
    {
        Control<ComboBox>("cboCompare").SelectedIndex = JobForm.CompareToIndex(CompareMode.Checksum);

        Assert.Single(_edited);
        Assert.Equal(CompareMode.Checksum, _job.Definition.Compare);
    }

    [AvaloniaFact]
    public void Deletion_SavedAtOnceAndShowsBackupDir()
    {
        Control<ComboBox>("cboDeletion").SelectedIndex = JobForm.DeletionToIndex(DeletionMode.MoveToBackupDir);

        Assert.Single(_edited);
        Assert.Equal(DeletionMode.MoveToBackupDir, _job.Definition.Deletion);
        Assert.True(Control<TextBox>("txtBackupDir").IsVisible);
    }

    [AvaloniaFact]
    public void Transfers_SavedAtOnce()
    {
        Control<NumericUpDown>("numTransfers").Value = 8;

        Assert.Single(_edited);
        Assert.Equal(8, _job.Definition.Transfers);
    }

    [AvaloniaFact]
    public void ExcludeCheckBoxes_SavedAtOnce()
    {
        Control<CheckBox>("chkExcludeSystem").IsChecked = false;
        Control<CheckBox>("chkExcludeDev").IsChecked = true;

        Assert.Equal(2, _edited.Count);
        Assert.False(_job.Definition.ExcludeSystem);
        Assert.True(_job.Definition.ExcludeDev);
    }

    // ------------------------------------------------------------------ Comparing

    private CompareView Compare => _view.FindControl<CompareView>("ctlCompare")!;

    [AvaloniaFact]
    public void CompareStarted_AperçuSaysSo_PreviewAndRunDisabled()
    {
        _view.CompareStarted(_job, DateTime.Now.AddSeconds(-12));

        Assert.Equal(1, _view.FindControl<TabControl>("tabDetail")!.SelectedIndex);
        Assert.True(Compare.IsComparing);
        Assert.Contains("en cours… (12 s)", Compare.FindControl<TextBlock>("lblComparing")!.Text);
        Assert.False(Compare.FindControl<TextBlock>("lblPreviewEmpty")!.IsVisible);
        Assert.False(Control<Button>("btnPreview").IsEnabled);
        Assert.False(Control<Button>("btnRun").IsEnabled);
    }

    [AvaloniaFact]
    public void CompareEnded_PreviewShown_ButtonsEnabledAgain()
    {
        _view.CompareStarted(_job, DateTime.Now);

        _view.CompareEnded(_job);
        _view.ShowPreview(_job, RcloneMockData.Small(DateTime.Now));

        Assert.False(Compare.IsComparing);
        Assert.NotNull(Compare.Preview);
        Assert.True(Control<Button>("btnPreview").IsEnabled);
        Assert.True(Control<Button>("btnRun").IsEnabled);
    }

    [AvaloniaFact]
    public void CompareEnded_Failed_PreviousPreviewShownAgain()
    {
        _view.ShowPreview(_job, RcloneMockData.Small(DateTime.Now));
        var previous = Compare.Preview;
        _view.CompareStarted(_job, DateTime.Now);
        Assert.Null(Compare.Preview);

        _view.CompareEnded(_job);

        Assert.False(Compare.IsComparing);
        Assert.Same(previous, Compare.Preview);
    }

    [AvaloniaFact]
    public void Comparing_OtherJobDisplayed_NotShownThere_ShownAgainOnReturn()
    {
        var other = NewJob("Documents");
        _view.CompareStarted(_job, DateTime.Now);

        _view.LoadJob(other);

        Assert.False(Compare.IsComparing);
        Assert.True(Control<Button>("btnPreview").IsEnabled);
        Assert.True(Control<Button>("btnRun").IsEnabled);

        _view.LoadJob(_job);

        Assert.True(Compare.IsComparing);
        Assert.False(Control<Button>("btnPreview").IsEnabled);
    }

    [AvaloniaFact]
    public void CompareStarted_OtherJob_DisplayedJobUntouched()
    {
        _view.CompareStarted(NewJob("Documents"), DateTime.Now);

        Assert.Equal(0, _view.FindControl<TabControl>("tabDetail")!.SelectedIndex);
        Assert.False(Compare.IsComparing);
        Assert.True(Control<Button>("btnPreview").IsEnabled);
    }

    [AvaloniaFact]
    public void Comparing_SettingsChanged_StillComparing()
    {
        _view.CompareStarted(_job, DateTime.Now);

        Control<RadioButton>("rdoSync").IsChecked = true;

        Assert.True(Compare.IsComparing);
    }

    // ------------------------------------------------------------------ Stale preview

    /// <summary>
    /// Shows a comparison (which opens the Aperçu tab), then goes back to Configuration to edit the job, like the user
    /// would. PreviewPlan is null again once the preview is cleared.
    /// </summary>
    private void ShowPreview()
    {
        _view.ShowPreview(_job, RcloneMockData.Small(DateTime.Now));
        Assert.NotNull(_view.PreviewPlan(_job));
        _view.FindControl<TabControl>("tabDetail")!.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Preview_SourceChanged_Cleared()
    {
        ShowPreview();

        Type("txtSource", @"C:\Autre");
        LeaveField();

        Assert.Null(_view.PreviewPlan(_job));
    }

    [AvaloniaFact]
    public void Preview_ModeChanged_Cleared()
    {
        ShowPreview();

        Control<RadioButton>("rdoSync").IsChecked = true;

        Assert.Null(_view.PreviewPlan(_job));
    }

    [AvaloniaFact]
    public void Preview_ExcludeRuleChanged_Cleared()
    {
        ShowPreview();

        Type("txtExclude", "*.tmp");
        LeaveField();

        Assert.Null(_view.PreviewPlan(_job));
    }

    [AvaloniaFact]
    public void Preview_RunSettingsChanged_Kept()
    {
        ShowPreview();

        Type("txtJobName", "Mes photos");
        Type("txtBwLimit", "10M");
        LeaveField();
        Control<NumericUpDown>("numTransfers").Value = 8;
        Control<ComboBox>("cboDeletion").SelectedIndex = JobForm.DeletionToIndex(DeletionMode.MoveToBackupDir);

        Assert.Equal(4, _edited.Count);
        Assert.NotNull(_view.PreviewPlan(_job));
    }

    [AvaloniaFact]
    public void Preview_FocusLeftWithoutChange_Kept()
    {
        ShowPreview();

        Control<TextBox>("txtSource").Focus();
        LeaveField();

        Assert.NotNull(_view.PreviewPlan(_job));
    }

    // ------------------------------------------------------------------ Exclude from the preview

    /// <summary>Chooses an exclusion in the right-click menu of a preview row (index in the "Exclure" submenu).</summary>
    private void ExcludeFromPreview(string name, int choice)
    {
        Dispatcher.UIThread.RunJobs();
        var compare = _view.FindControl<CompareView>("ctlCompare")!;
        var row = compare.FindControl<Panel>("pnlCompare")!.Children.OfType<CompareRow>().Single(r => r.Entry.Name == name);
        var exclude = ((MenuFlyout)row.ContextFlyout!).Items.OfType<MenuItem>().Single(i => (i.Header as string) == CompareExcludeMenu.Header);
        exclude.Items.OfType<MenuItem>().ElementAt(choice).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void ExcludeFromPreview_RuleAddedShownAndSaved_PreviewKeptWithoutThem()
    {
        var job = NewJob("Avec exclusions");
        job.Definition.Exclude.Add("*.tmp");
        _view.LoadJob(job);
        _view.ShowPreview(job, RcloneMockData.Small(DateTime.Now));

        ExcludeFromPreview("maquette.png", choice: 2);

        Assert.Equal(["*.tmp", "*.png"], job.Definition.Exclude);
        Assert.Equal("*.tmp\n*.png", Control<TextBox>("txtExclude").Text?.ReplaceLineEndings("\n"));
        Assert.Same(job, Assert.Single(_edited));
        Assert.NotNull(_view.PreviewPlan(job));
        Assert.DoesNotContain(_view.PreviewPlan(job)!, t => t.Path.EndsWith(".png"));
    }

    [AvaloniaFact]
    public void ExcludeFromPreview_Bisync_RuleAdded_PreviewKept()
    {
        var job = NewJob("Bidirectionnel");
        job.Definition.Mode = SyncMode.Bisync;
        _view.LoadJob(job);
        _view.ShowPreview(job, RcloneMockData.Small(DateTime.Now));

        ExcludeFromPreview("maquette.png", choice: 0);

        Assert.Equal(["/Projets/VibeClone/maquette.png"], job.Definition.Exclude);
        Assert.Same(job, Assert.Single(_edited));
        Assert.DoesNotContain(_view.FindControl<CompareView>("ctlCompare")!.Preview!.Files(), f => f.Name == "maquette.png");
    }

    [AvaloniaFact]
    public void ExcludeFromPreview_PendingFormEditKept()
    {
        ShowPreview();
        Type("txtBwLimit", "10M");

        ExcludeFromPreview("maquette.png", choice: 0);

        Assert.Equal("10M", _job.Definition.BwLimit);
        Assert.Equal(["/Projets/VibeClone/maquette.png"], _job.Definition.Exclude);
        Assert.Equal("10M", Control<TextBox>("txtBwLimit").Text);
    }

    [AvaloniaFact]
    public void ExcludeFromPreview_RuleAlreadyThere_NotAddedTwice()
    {
        var job = NewJob("Avec exclusions");
        job.Definition.Exclude.Add("*.png");
        _view.LoadJob(job);
        _view.ShowPreview(job, RcloneMockData.Small(DateTime.Now));

        ExcludeFromPreview("maquette.png", choice: 2);

        Assert.Equal(["*.png"], job.Definition.Exclude);
        Assert.Empty(_edited);
    }

    // ------------------------------------------------------------------ Switching jobs

    [AvaloniaFact]
    public void SwitchingJob_FieldBeingEditedSavedIntoPreviousJob()
    {
        var other = NewJob("Documents");
        Type("txtSource", @"C:\Nouveau");

        _view.LoadJob(other);
        LeaveField();

        Assert.Same(_job, Assert.Single(_edited));
        Assert.Equal(@"C:\Nouveau", _job.Definition.Source);
        Assert.Equal(@"C:\Photos", other.Definition.Source);
    }
}
