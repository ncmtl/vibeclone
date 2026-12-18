using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Services.Settings;
using VibeClone.Tests.Localization;
using VibeClone.Views.Main;
using VibeClone.Views.Main.Messages;

namespace VibeClone.Tests.Views.Main;

// Headless UI tests: the view is shown in a window without a screen; focus and keyboard input are real.
// The browse buttons (📁) are not tested: they need a file picker, which the headless platform does not have.
public class SettingsViewTests
{
    private const string DataFolder = @"C:\data";

    private readonly SettingsView _view = new();
    private readonly Window _window;
    private readonly List<AppSettings> _changes = new();
    private int _testRequests;

    public SettingsViewTests()
    {
        _window = new Window { Content = _view, Width = 900, Height = 600 };
        _window.Show();
        _view.SettingsChanged.Subscribe(_changes.Add);
        _view.RcloneTestRequested.Subscribe(_ => _testRequests++);
    }

    private TextBox RclonePath => _view.FindControl<TextBox>("txtRclonePath")!;
    private TextBox LogsFolder => _view.FindControl<TextBox>("txtLogsFolder")!;
    private Button TestButton => _view.FindControl<Button>("btnTestRclone")!;
    private SelectableTextBlock RcloneStatus => _view.FindControl<SelectableTextBlock>("lblRcloneStatus")!;

    private void Load(string rclonePath = "", string logsFolder = "") =>
        _view.LoadSettings(new AppSettings { RclonePath = rclonePath, LogsFolder = logsFolder }, DataFolder);

    /// <summary>Focuses the text box, replaces its text by typing, and leaves the focus there.</summary>
    private void Type(TextBox textBox, string text)
    {
        textBox.Focus();
        textBox.SelectAll();
        _window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        _window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Moves the focus to another control, so the text box loses it.</summary>
    private void Leave(TextBox textBox)
    {
        (textBox == RclonePath ? LogsFolder : RclonePath).Focus();
        Dispatcher.UIThread.RunJobs();
    }

    private void ClickTest() => TestButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Center of a control, in window coordinates (for real mouse input).</summary>
    private Point CenterOf(Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), _window)!.Value;

    /// <summary>Real mouse press then release on the "Tester" button (the press moves the focus to it).</summary>
    private void MouseClickTest()
    {
        var center = CenterOf(TestButton);
        _window.MouseDown(center, MouseButton.Left);
        _window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    // ------------------------------------------------------------------ Load

    [AvaloniaFact]
    public void LoadSettings_ShowsValuesAndDefaultLogsFolder()
    {
        Load(@"C:\rclone.exe", @"D:\logs");

        Assert.Equal(@"C:\rclone.exe", RclonePath.Text);
        Assert.Equal(@"D:\logs", LogsFolder.Text);
        Assert.Equal(Path.Combine(DataFolder, "logs"), LogsFolder.PlaceholderText);
    }

    // ------------------------------------------------------------------ Language

    private ComboBox Language => _view.FindControl<ComboBox>("cboLanguage")!;

    [AvaloniaTheory]
    [InlineData("", 0)]
    [InlineData("en", 1)]
    [InlineData("fr", 2)]
    [InlineData("xx", 0)] // from another version: automatic
    public void Language_Loaded_NothingReported(string code, int index)
    {
        _view.LoadSettings(new AppSettings { Language = code }, DataFolder);

        Assert.Equal(index, Language.SelectedIndex);
        Assert.Empty(_changes);
    }

    [AvaloniaFact]
    public void Language_Chosen_Reported()
    {
        Load();

        Language.SelectedIndex = 1;

        Assert.Equal("en", Assert.Single(_changes).Language);
    }

    [AvaloniaFact]
    public void Texts_InTheLanguageOfTheApplication()
    {
        Assert.Equal("Tester", TestButton.Content);

        using var _ = TestLanguage.Use("en");
        Assert.Equal("Test", new SettingsView().FindControl<Button>("btnTestRclone")!.Content);
    }

    // ------------------------------------------------------------------ Changes

    [AvaloniaFact]
    public void FocusLeftWithoutChange_NothingReported()
    {
        Load(@"C:\rclone.exe");

        RclonePath.Focus();
        Leave(RclonePath);
        LogsFolder.Focus();
        Leave(LogsFolder);

        Assert.Empty(_changes);
    }

    [AvaloniaFact]
    public void RclonePathTyped_ReportedOnFocusLostWithTrimmedValues()
    {
        Load(logsFolder: @"D:\logs");

        Type(RclonePath, @"  C:\Outils\rclone.exe  ");
        Assert.Empty(_changes);
        Leave(RclonePath);

        var change = Assert.Single(_changes);
        Assert.Equal(@"C:\Outils\rclone.exe", change.RclonePath);
        Assert.Equal(@"D:\logs", change.LogsFolder);
    }

    [AvaloniaFact]
    public void SameChange_ReportedOnlyOnce()
    {
        Load();

        Type(RclonePath, @"C:\rclone.exe");
        Leave(RclonePath);
        RclonePath.Focus();
        Leave(RclonePath);

        Assert.Single(_changes);
    }

    [AvaloniaFact]
    public void OnlySpacesAdded_NothingReported()
    {
        Load(@"C:\rclone.exe");

        Type(RclonePath, @"C:\rclone.exe   ");
        Leave(RclonePath);

        Assert.Empty(_changes);
    }

    [AvaloniaFact]
    public void LogsFolderTyped_ReportedWithRclonePathKept()
    {
        Load(@"C:\rclone.exe");

        Type(LogsFolder, @"E:\Journaux");
        Leave(LogsFolder);

        var change = Assert.Single(_changes);
        Assert.Equal(@"C:\rclone.exe", change.RclonePath);
        Assert.Equal(@"E:\Journaux", change.LogsFolder);
    }

    [AvaloniaFact]
    public void FieldCleared_ReportedAsEmpty()
    {
        Load(@"C:\rclone.exe");

        Type(RclonePath, "");
        Leave(RclonePath);

        Assert.Equal("", Assert.Single(_changes).RclonePath);
    }

    [AvaloniaFact]
    public void LoadSettings_ResetsReference()
    {
        Load();
        Type(RclonePath, @"C:\a.exe");
        Leave(RclonePath);

        Load(@"C:\b.exe");
        RclonePath.Focus();
        Leave(RclonePath);

        Assert.Equal(@"C:\a.exe", Assert.Single(_changes).RclonePath);
    }

    [AvaloniaFact]
    public void ReportedSettings_AreACopy()
    {
        Load();
        Type(RclonePath, @"C:\a.exe");
        Leave(RclonePath);

        _changes[0].RclonePath = "modifié";
        Type(RclonePath, @"C:\a.exe");
        Leave(RclonePath);

        Assert.Single(_changes);
    }

    [AvaloniaFact]
    public void ReportedSettings_KeepSettingsNotShownHere()
    {
        _view.LoadSettings(new AppSettings { PreviewSizeColumnWidth = 90, PreviewDateColumnWidth = 130 }, DataFolder);
        Type(RclonePath, @"C:\a.exe");
        Leave(RclonePath);

        var reported = Assert.Single(_changes);
        Assert.Equal(@"C:\a.exe", reported.RclonePath);
        Assert.Equal(90, reported.PreviewSizeColumnWidth);
        Assert.Equal(130, reported.PreviewDateColumnWidth);
    }

    // ------------------------------------------------------------------ CommitChanges

    [AvaloniaFact]
    public void CommitChanges_ReportsFieldBeingEdited()
    {
        Load();
        Type(LogsFolder, @"E:\Journaux");

        _view.CommitChanges();

        Assert.Equal(@"E:\Journaux", Assert.Single(_changes).LogsFolder);
    }

    [AvaloniaFact]
    public void CommitChanges_NothingChanged_NothingReported()
    {
        Load(@"C:\rclone.exe");

        _view.CommitChanges();

        Assert.Empty(_changes);
    }

    // ------------------------------------------------------------------ Tester

    [AvaloniaFact]
    public void Tester_UnchangedPath_RequestsCheck()
    {
        Load(@"C:\rclone.exe");

        ClickTest();

        Assert.Equal(1, _testRequests);
        Assert.Empty(_changes);
    }

    [AvaloniaFact]
    public void Tester_ChangedPath_ReportsSettingsInstead()
    {
        Load();
        Type(RclonePath, @"C:\rclone.exe");

        ClickTest();

        Assert.Equal(@"C:\rclone.exe", Assert.Single(_changes).RclonePath);
        Assert.Equal(0, _testRequests);
    }

    [AvaloniaFact]
    public void Tester_MouseClickAfterTyping_ChangeReportedOnceWithoutExtraCheck()
    {
        Load();
        Type(RclonePath, @"C:\rclone.exe");

        MouseClickTest();

        Assert.True(TestButton.IsFocused);
        Assert.Equal(@"C:\rclone.exe", Assert.Single(_changes).RclonePath);
        Assert.Equal(0, _testRequests);
    }

    [AvaloniaFact]
    public void Tester_MouseClickUnchangedPath_RequestsCheck()
    {
        Load(@"C:\rclone.exe");
        RclonePath.Focus();

        MouseClickTest();

        Assert.Empty(_changes);
        Assert.Equal(1, _testRequests);
    }

    [AvaloniaFact]
    public void Tester_FocusedButNotClicked_ChangeReportedWhenItLosesFocus()
    {
        Load();
        Type(RclonePath, @"C:\rclone.exe");

        // Pressed then released elsewhere: the button has the focus, but there is no click.
        TestButton.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(_changes);
        LogsFolder.Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(@"C:\rclone.exe", Assert.Single(_changes).RclonePath);
        Assert.Equal(0, _testRequests);
    }

    // ------------------------------------------------------------------ Status

    [AvaloniaFact]
    public void SetRcloneStatus_Checking()
    {
        _view.SetRcloneStatus(null);

        Assert.Equal("Vérification de rclone…", RcloneStatus.Text);
    }

    [AvaloniaFact]
    public void SetRcloneStatus_Problem_InRed()
    {
        _view.SetRcloneStatus(new RcloneInfo(RcloneState.NotFound));

        Assert.Contains("introuvable dans le PATH", RcloneStatus.Text);
        Assert.Equal(Brushes.IndianRed, RcloneStatus.Foreground);
    }

    [AvaloniaFact]
    public void SetRcloneStatus_ReadyAfterProblem_VisibleDefaultColor()
    {
        _view.SetRcloneStatus(new RcloneInfo(RcloneState.NotFound));

        _view.SetRcloneStatus(new RcloneInfo(RcloneState.Ready, @"C:\rclone.exe", IsConfigured: true, new Version(1, 68, 2)));

        Assert.Equal("✓ rclone v1.68.2", RcloneStatus.Text);
        // The theme's color, not red, and never null (a null brush makes the text invisible).
        Assert.NotNull(RcloneStatus.Foreground);
        Assert.NotEqual(Brushes.IndianRed, RcloneStatus.Foreground);
    }

    // ------------------------------------------------------------------ Logs kept

    private NumericUpDown LogsToKeep => _view.FindControl<NumericUpDown>("numLogsToKeep")!;

    [AvaloniaFact]
    public void LoadSettings_ShowsTheLogsKept_NothingReported()
    {
        _view.LoadSettings(new AppSettings { LogsToKeep = 30 }, DataFolder);

        Assert.Equal(30, LogsToKeep.Value);
        Assert.Empty(_changes);
    }

    [AvaloniaFact]
    public void LogsToKeep_Changed_Reported_OtherSettingsKept()
    {
        _view.LoadSettings(new AppSettings { RclonePath = @"C:\r.exe", LogsFolder = @"D:\logs", PreviewSizeColumnWidth = 90 }, DataFolder);

        LogsToKeep.Value = 20;

        var change = Assert.Single(_changes);
        Assert.Equal(20, change.LogsToKeep);
        Assert.Equal(@"C:\r.exe", change.RclonePath);
        Assert.Equal(@"D:\logs", change.LogsFolder);
        Assert.Equal(90, change.PreviewSizeColumnWidth);
    }

    [AvaloniaFact]
    public void LogsToKeep_Emptied_NumberKeptSoFar()
    {
        _view.LoadSettings(new AppSettings { LogsToKeep = 30 }, DataFolder);

        LogsToKeep.Value = null;

        Assert.Empty(_changes);
    }

    // ------------------------------------------------------------------ Updates

    private Button CheckUpdatesButton => _view.FindControl<Button>("btnCheckUpdates")!;
    private CheckBox CheckAtStartup => _view.FindControl<CheckBox>("chkCheckUpdatesAtStartup")!;
    private Button InstallUpdateButton => _view.FindControl<Button>("btnInstallUpdate")!;
    private SelectableTextBlock UpdateStatus => _view.FindControl<SelectableTextBlock>("lblUpdateStatus")!;

    [AvaloniaFact]
    public void LoadSettings_ShowsCheckAtStartup_NothingReported()
    {
        _view.LoadSettings(new AppSettings { CheckUpdatesAtStartup = false }, DataFolder);
        Assert.False(CheckAtStartup.IsChecked);

        _view.LoadSettings(new AppSettings(), DataFolder);
        Assert.True(CheckAtStartup.IsChecked);

        Assert.Empty(_changes);
    }

    [AvaloniaFact]
    public void LoadSettings_BoxAndNumberBothChange_NothingReported()
    {
        _view.LoadSettings(new AppSettings { LogsToKeep = 100 }, DataFolder);

        _view.LoadSettings(new AppSettings { LogsToKeep = 30, CheckUpdatesAtStartup = false }, DataFolder);
        _view.LoadSettings(new AppSettings { LogsToKeep = 100 }, DataFolder);

        Assert.Empty(_changes);
        Assert.Equal(100, LogsToKeep.Value);
        Assert.True(CheckAtStartup.IsChecked);
    }

    [AvaloniaFact]
    public void CheckAtStartup_Unticked_Reported_OtherSettingsKept()
    {
        _view.LoadSettings(new AppSettings { RclonePath = @"C:\r.exe", LogsToKeep = 30, PreviewSizeColumnWidth = 90 }, DataFolder);

        CheckAtStartup.IsChecked = false;

        var change = Assert.Single(_changes);
        Assert.False(change.CheckUpdatesAtStartup);
        Assert.Equal(@"C:\r.exe", change.RclonePath);
        Assert.Equal(30, change.LogsToKeep);
        Assert.Equal(90, change.PreviewSizeColumnWidth);
    }

    [AvaloniaFact]
    public void CheckAtStartup_TickedAgain_ReportedAgain()
    {
        _view.LoadSettings(new AppSettings(), DataFolder);

        CheckAtStartup.IsChecked = false;
        CheckAtStartup.IsChecked = true;

        Assert.Equal([false, true], _changes.Select(c => c.CheckUpdatesAtStartup));
    }

    [AvaloniaFact]
    public void SetVersion_Shown()
    {
        _view.SetVersion("1.2.0");

        Assert.Equal("Version installée : 1.2.0", _view.FindControl<TextBlock>("lblVersion")!.Text);
    }

    [AvaloniaFact]
    public void UpdateButtons_Clicked_Reported()
    {
        var checks = 0;
        var installs = 0;
        _view.UpdateCheckRequested.Subscribe(_ => checks++);
        _view.UpdateInstallRequested.Subscribe(_ => installs++);

        CheckUpdatesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        InstallUpdateButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(1, checks);
        Assert.Equal(1, installs);
    }

    [AvaloniaFact]
    public void SetUpdateStatus_NothingToSay_LineHidden()
    {
        _view.SetUpdateStatus(UpdateDisplay.NotChecked);

        Assert.False(UpdateStatus.IsVisible);
        Assert.False(InstallUpdateButton.IsVisible);
        Assert.True(CheckUpdatesButton.IsEnabled);
    }

    [AvaloniaFact]
    public void SetUpdateStatus_Available_InstallButtonShown()
    {
        _view.SetUpdateStatus(new UpdateStatusDisplay("La version 1.3.0 est disponible.", CanInstall: true));

        Assert.True(UpdateStatus.IsVisible);
        Assert.Equal("La version 1.3.0 est disponible.", UpdateStatus.Text);
        Assert.True(InstallUpdateButton.IsVisible);
        Assert.True(InstallUpdateButton.IsEnabled);
    }

    [AvaloniaFact]
    public void SetUpdateStatus_Busy_ButtonsDisabled()
    {
        _view.SetUpdateStatus(new UpdateStatusDisplay("Téléchargement…", CanInstall: true, IsBusy: true));

        Assert.False(CheckUpdatesButton.IsEnabled);
        Assert.False(InstallUpdateButton.IsEnabled);
    }

    [AvaloniaFact]
    public void SetUpdateStatus_ErrorThenOk_RedThenDefaultColor()
    {
        _view.SetUpdateStatus(new UpdateStatusDisplay("Échec", IsError: true));
        Assert.Equal(Brushes.IndianRed, UpdateStatus.Foreground);

        _view.SetUpdateStatus(new UpdateStatusDisplay("VibeClone est à jour."));
        Assert.NotEqual(Brushes.IndianRed, UpdateStatus.Foreground);
    }
}
