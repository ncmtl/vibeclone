using System.Reactive;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main;
using VibeClone.Views.Main.JobDetail;

namespace VibeClone.Tests.Views.Main.JobDetail;

// Headless UI tests of the "Configuration" tab on its own: loading a definition, copying the form back,
// change and mode notifications. The saving itself is tested through JobDetailView (JobDetailViewTests).
public class JobConfigViewTests
{
    private readonly JobConfigView _view = new();
    private int _changes;
    private readonly List<SyncMode> _modes = new();

    public JobConfigViewTests()
    {
        new Window { Content = _view, Width = 1000, Height = 700 }.Show();
        _view.Changed.Subscribe((Unit _) => _changes++);
        _view.ModeChanged.Subscribe(_modes.Add);
    }

    private T Control<T>(string name) where T : Control => _view.FindControl<T>(name)!;

    private static JobDefinition Definition() => new()
    {
        Name = "Photos", Source = @"C:\Photos", Destination = "nas:backup/photos", Mode = SyncMode.Bisync,
        Compare = CompareMode.Checksum, Deletion = DeletionMode.MoveToBackupDir, BackupDir = "nas:versions",
        Transfers = 8, BwLimit = "10M", Include = { "*.jpg", "*.heic" }, Exclude = { "Cache/**" },
        ExcludeSystem = true, ExcludeTemp = false, ExcludeDev = true,
    };

    [AvaloniaFact]
    public void Load_FillsTheForm_NothingReported()
    {
        _view.Load(Definition());

        Assert.Equal(@"C:\Photos", Control<TextBox>("txtSource").Text);
        Assert.True(Control<RadioButton>("rdoBisync").IsChecked);
        Assert.Equal(1, Control<ComboBox>("cboCompare").SelectedIndex);
        Assert.True(Control<TextBox>("txtBackupDir").IsVisible);
        Assert.Equal("*.jpg\n*.heic", Control<TextBox>("txtInclude").Text);
        Assert.Equal(0, _changes);
        Assert.Empty(_modes);
    }

    [AvaloniaFact]
    public void Load_LocationHintsAndModeDisplay()
    {
        _view.Load(Definition());

        Assert.Equal("Dossier local", Control<TextBlock>("lblSourceInfo").Text);
        Assert.Equal("Remote rclone « nas »", Control<TextBlock>("lblDestinationInfo").Text);
        Assert.Equal(JobDisplay.ModeArrow(SyncMode.Bisync), Control<TextBlock>("lblArrow").Text);
        Assert.Equal(JobDisplay.ModeDescription(SyncMode.Bisync), Control<TextBlock>("lblModeDescription").Text);
    }

    [AvaloniaFact]
    public void CopyTo_RoundTrip_SameSettings()
    {
        var original = Definition();
        _view.Load(original);
        var copy = new JobDefinition { Name = "Autre" };

        _view.CopyTo(copy);

        Assert.Equal("Autre", copy.Name); // the name is in JobDetailView's header, not here
        copy.Name = original.Name;
        Assert.True(copy.HasSameSettings(original));
    }

    [AvaloniaFact]
    public void CopyTo_PathsWithoutTheSpacesAroundThem()
    {
        _view.Load(Definition());
        Control<TextBox>("txtSource").Text = @" C:\Mes photos ";
        Control<TextBox>("txtDestination").Text = "nas:mes sauvegardes ";
        Control<TextBox>("txtBackupDir").Text = " nas:anciennes versions";
        var copy = new JobDefinition();

        _view.CopyTo(copy);

        Assert.Equal((@"C:\Mes photos", "nas:mes sauvegardes", "nas:anciennes versions"), (copy.Source, copy.Destination, copy.BackupDir));
    }

    [AvaloniaFact]
    public void ExcludeWarning_FollowsTheRules()
    {
        var def = Definition();
        _view.Load(def);
        Assert.False(Control<Border>("pnlExcludeWarning").IsVisible);

        // Typed, then the focus goes elsewhere
        var exclude = Control<TextBox>("txtExclude");
        exclude.Focus();
        exclude.Text = "Cache";
        Control<TextBox>("txtInclude").Focus();
        Assert.True(Control<Border>("pnlExcludeWarning").IsVisible);
        Assert.Contains("Cache/**", Control<TextBlock>("lblExcludeWarning").Text);

        _view.Load(def); // another job
        Assert.False(Control<Border>("pnlExcludeWarning").IsVisible);
    }

    [AvaloniaFact]
    public void ModeClicked_ReportedAfterChange_DisplayFollows()
    {
        _view.Load(Definition());

        Control<RadioButton>("rdoCopy").IsChecked = true;

        Assert.Equal(SyncMode.Copy, _view.SelectedMode);
        Assert.Contains(SyncMode.Copy, _modes);
        Assert.True(_changes > 0);
        Assert.Equal(JobDisplay.ModeArrow(SyncMode.Copy), Control<TextBlock>("lblArrow").Text);
    }

    [AvaloniaFact]
    public void CheckBoxComboOrNumber_ReportedOnce()
    {
        _view.Load(Definition());

        Control<CheckBox>("chkExcludeTemp").IsChecked = true;
        Assert.Equal(1, _changes);
        Control<ComboBox>("cboCompare").SelectedIndex = 2;
        Assert.Equal(2, _changes);
        Control<NumericUpDown>("numTransfers").Value = 2;
        Assert.Equal(3, _changes);
        Assert.Empty(_modes);
    }

    [AvaloniaFact]
    public void Deletion_BackupDirShownOnlyWhenMovingToVersions()
    {
        _view.Load(Definition());

        Control<ComboBox>("cboDeletion").SelectedIndex = 0;
        Assert.False(Control<TextBox>("txtBackupDir").IsVisible);

        Control<ComboBox>("cboDeletion").SelectedIndex = 1;
        Assert.True(Control<TextBox>("txtBackupDir").IsVisible);
    }

    [AvaloniaFact]
    public async Task CopyCommand_ShownCommandInTheClipboard()
    {
        _view.Load(Definition());
        _view.ShowCommand(@"rclone bisync C:\Photos nas:backup/photos");

        Control<Button>("btnCopyCommand").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(@"rclone bisync C:\Photos nas:backup/photos", await TopLevel.GetTopLevel(_view)!.Clipboard!.TryGetTextAsync());
        Assert.Equal(0, Control<TextBlock>("lblCopy").Opacity);
        Assert.Equal(1, Control<TextBlock>("lblCopied").Opacity);
    }

    [AvaloniaFact]
    public void CopyCommand_NotCopiedYet_ShowsCopier()
    {
        Assert.Equal(1, Control<TextBlock>("lblCopy").Opacity);
        Assert.Equal(0, Control<TextBlock>("lblCopied").Opacity);
    }

    [AvaloniaFact]
    public void CopyCommand_OtherJobLoaded_CopierAgain()
    {
        _view.Load(Definition());
        _view.ShowCommand("rclone copy a b");
        Control<Button>("btnCopyCommand").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        _view.Load(Definition());

        Assert.Equal(1, Control<TextBlock>("lblCopy").Opacity);
        Assert.Equal(0, Control<TextBlock>("lblCopied").Opacity);
    }

    [AvaloniaFact]
    public void Load_ClearsTheCommand()
    {
        _view.ShowCommand("rclone copy a b");

        _view.Load(Definition());

        Assert.Equal("", Control<TextBox>("txtCommand").Text);
    }

    [AvaloniaFact]
    public void TextBoxLeft_HintUpdatedAndReported()
    {
        _view.Load(Definition());
        var source = Control<TextBox>("txtSource");
        source.Focus();
        source.Text = "gdrive:photos";

        Control<CheckBox>("chkExcludeDev").Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Remote rclone « gdrive »", Control<TextBlock>("lblSourceInfo").Text);
        Assert.Equal(1, _changes);
    }
}
