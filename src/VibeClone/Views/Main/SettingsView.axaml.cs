using System;
using System.Linq;
using System.Reactive;
using System.Reactive.Subjects;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using VibeClone.Localization;
using VibeClone.Rclone;
using VibeClone.Services.Rclone;
using VibeClone.Services.Settings;
using VibeClone.Views.Main.Messages;

namespace VibeClone.Views.Main;

/// <summary>Settings panel: language, rclone executable, logs folder, updates (check at startup or not). MainView saves them, checks rclone and updates.</summary>
public partial class SettingsView : UserControl
{
    private readonly Subject<AppSettings> _settingsChanged = new();
    private readonly Subject<Unit> _rcloneTestRequested = new();
    private readonly Subject<Unit> _updateCheckRequested = new();
    private readonly Subject<Unit> _updateInstallRequested = new();

    // Values last loaded or reported: a field that lost focus unchanged is not reported again.
    private AppSettings _settings = new();
    // LoadSettings is filling the fields.
    private bool _loading;

    /// <summary>A field changed: the new settings, to save and apply.</summary>
    public IObservable<AppSettings> SettingsChanged => _settingsChanged;

    /// <summary>The user clicked "Tester" without changing the path: rclone must be checked again.</summary>
    public IObservable<Unit> RcloneTestRequested => _rcloneTestRequested;

    /// <summary>The user clicked "Check for updates".</summary>
    public IObservable<Unit> UpdateCheckRequested => _updateCheckRequested;

    /// <summary>The user clicked "Install and restart" (shown once a version was found).</summary>
    public IObservable<Unit> UpdateInstallRequested => _updateInstallRequested;

    public SettingsView()
    {
        InitializeComponent();
        cboLanguage.Items.Add(new ComboBoxItem { Content = Strings.Settings_LanguageAutomatic, Tag = UiLanguage.Automatic });
        foreach (var language in UiLanguage.All)
            cboLanguage.Items.Add(new ComboBoxItem { Content = language.Name, Tag = language.Code });
    }

    /// <summary>Shows the settings; <paramref name="dataFolder"/> gives the default logs folder.</summary>
    public void LoadSettings(AppSettings settings, string dataFolder)
    {
        _settings = settings.Clone();
        // Setting the number and the box raises their change events: nothing to report while the fields are filled
        _loading = true;
        cboLanguage.SelectedItem = cboLanguage.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string?)i.Tag == settings.Language)
            ?? cboLanguage.Items[0];
        txtRclonePath.Text = settings.RclonePath;
        txtLogsFolder.Text = settings.LogsFolder;
        numLogsToKeep.Value = settings.LogsToKeep;
        chkCheckUpdatesAtStartup.IsChecked = settings.CheckUpdatesAtStartup;
        _loading = false;
        txtLogsFolder.PlaceholderText = new AppSettings().ResolveLogsFolder(dataFolder);
    }

    /// <summary>Shows (or hides) the note saying rclone is simulated, under its status.</summary>
    public void SetMockNote(bool isMock)
    {
        pnlMockNote.IsVisible = isMock;
        lblMockNote.Text = RcloneDisplay.SettingsMockNote;
    }

    /// <summary>Shows the application's version in the "Updates" card.</summary>
    public void SetVersion(string version) => lblVersion.Text = UpdateDisplay.VersionText(version);

    /// <summary>Shows the state of the update check, download or install.</summary>
    public void SetUpdateStatus(UpdateStatusDisplay status)
    {
        lblUpdateStatus.Text = status.Text;
        lblUpdateStatus.IsVisible = status.Text.Length > 0;
        if (status.IsError) lblUpdateStatus.Foreground = Brushes.IndianRed;
        else lblUpdateStatus.ClearValue(TextBlock.ForegroundProperty);
        lblUpdateStatus.Opacity = status.IsError ? 1 : 0.65;
        btnInstallUpdate.IsVisible = status.CanInstall;
        btnCheckUpdates.IsEnabled = !status.IsBusy;
        btnInstallUpdate.IsEnabled = !status.IsBusy;
    }

    /// <summary>Shows the result of the rclone check (null: in progress).</summary>
    public void SetRcloneStatus(RcloneInfo? info)
    {
        lblRcloneStatus.Text = RcloneDisplay.SettingsStatus(info);
        var problem = info is { IsReady: false };
        if (problem) lblRcloneStatus.Foreground = Brushes.IndianRed;
        else lblRcloneStatus.ClearValue(TextBlock.ForegroundProperty);
        lblRcloneStatus.Opacity = problem ? 1 : 0.65;
    }

    /// <summary>Width of the system buttons at the top right (0 if the window keeps its native title bar).</summary>
    public void SetCaptionInset(double width) =>
        pnlHeader.Margin = new Avalonia.Thickness(0, 0, width, pnlHeader.Margin.Bottom);

    /// <summary>Reports a field still being edited (the window closes before it loses focus).</summary>
    public void CommitChanges() => ReportIfChanged();

    /// <summary>Reports the fields if they differ from the last reported values. Returns true if something changed.</summary>
    private bool ReportIfChanged()
    {
        if (_loading) return false;
        // From the loaded settings: the ones this view does not edit (preview column widths…) are kept.
        var settings = _settings.Clone();
        if (cboLanguage.SelectedItem is ComboBoxItem { Tag: string language }) settings.Language = language;
        settings.RclonePath = txtRclonePath.Text?.Trim() ?? "";
        settings.LogsFolder = txtLogsFolder.Text?.Trim() ?? "";
        // Box emptied: the number kept so far
        if (numLogsToKeep.Value is { } keep) settings.LogsToKeep = (int)keep;
        settings.CheckUpdatesAtStartup = chkCheckUpdatesAtStartup.IsChecked == true;
        if (settings.Language == _settings.Language && settings.RclonePath == _settings.RclonePath && settings.LogsFolder == _settings.LogsFolder
            && settings.LogsToKeep == _settings.LogsToKeep
            && settings.CheckUpdatesAtStartup == _settings.CheckUpdatesAtStartup) return false;
        _settings = settings;
        _settingsChanged.OnNext(settings.Clone());
        return true;
    }

    // ------------------------------------------------------------------ Events

    private void cboLanguage_SelectionChanged(object? sender, SelectionChangedEventArgs e) => ReportIfChanged();

    private void txtRclonePath_LostFocus(object? sender, FocusChangedEventArgs e)
    {
        // Focus going to "Tester" (pressed): its click reports the change, so rclone is checked only once.
        if (e.NewFocusedElement == btnTestRclone) return;
        ReportIfChanged();
    }

    // "Tester" got the focus but was not clicked (pointer released elsewhere, Tab): report what the path box left pending.
    private void btnTestRclone_LostFocus(object? sender, FocusChangedEventArgs e) => ReportIfChanged();

    private void txtLogsFolder_LostFocus(object? sender, FocusChangedEventArgs e) => ReportIfChanged();

    private void numLogsToKeep_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e) => ReportIfChanged();

    private void chkCheckUpdatesAtStartup_IsCheckedChanged(object? sender, RoutedEventArgs e) => ReportIfChanged();

    private void btnTestRclone_Click(object? sender, RoutedEventArgs e)
    {
        // A changed path is checked by MainView when it applies the new settings.
        if (!ReportIfChanged()) _rcloneTestRequested.OnNext(Unit.Default);
    }

    private void btnCheckUpdates_Click(object? sender, RoutedEventArgs e) => _updateCheckRequested.OnNext(Unit.Default);

    private void btnInstallUpdate_Click(object? sender, RoutedEventArgs e) => _updateInstallRequested.OnNext(Unit.Default);

    private async void btnBrowseRclone_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Settings_ChooseRclone,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("rclone") { Patterns = [RcloneExecutable.FileName(OperatingSystem.IsWindows())] }, FilePickerFileTypes.All],
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        txtRclonePath.Text = path;
        ReportIfChanged();
    }

    private async void btnBrowseLogs_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Strings.Settings_ChooseLogsFolder,
            AllowMultiple = false,
        });
        if (folders.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        txtLogsFolder.Text = path;
        ReportIfChanged();
    }
}
