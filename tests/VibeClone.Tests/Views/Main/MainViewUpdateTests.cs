using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using VibeClone.Services.Jobs;
using VibeClone.Services.Settings;
using VibeClone.Services.Updates;

namespace VibeClone.Tests.Views.Main;

/// <summary>
/// MainView: updates. Check at startup (quiet, can be turned off), the sidebar button, the "Mises à jour" card of the
/// settings (check, download, install and restart).
/// </summary>
public sealed class MainViewUpdateTests : MainViewTestBase
{
    private Button CheckButton => Find<Button>(Settings, "btnCheckUpdates");
    private Button InstallButton => Find<Button>(Settings, "btnInstallUpdate");
    private string? Status => Find<SelectableTextBlock>(Settings, "lblUpdateStatus").Text;

    /// <summary>Opens the settings and checks for updates, with <paramref name="result"/> as the answer.</summary>
    private void StartAndCheck(UpdateCheckResult result, bool withJob = false)
    {
        if (withJob) WriteJobs(("Photos", @"C:\Photos"));
        _updater.Result = result;
        Start();
        Click(Find<Button>(JobList, "btnSettings"));
        Click(CheckButton);
    }

    private static UpdateCheckResult Available => new(UpdateCheckState.Available, Version: "1.3.0");

    // ------------------------------------------------------------------ Check

    [AvaloniaFact]
    public void Opened_VersionShown_NotCheckedYet()
    {
        Start();
        Click(Find<Button>(JobList, "btnSettings"));

        Assert.Equal("Version installée : 0.0.0-dev", Find<TextBlock>(Settings, "lblVersion").Text);
        Assert.Equal("v0.0.0-dev", Find<TextBlock>(JobList, "lblVersion").Text);
        Assert.Equal(0, _updater.Checks);
        Assert.False(Find<SelectableTextBlock>(Settings, "lblUpdateStatus").IsVisible);
        Assert.False(InstallButton.IsVisible);
    }

    [AvaloniaFact]
    public void Check_UpToDate_SaidSoNoInstall()
    {
        StartAndCheck(new(UpdateCheckState.UpToDate));

        Assert.Equal(1, _updater.Checks);
        Assert.Equal("VibeClone est à jour.", Status);
        Assert.False(InstallButton.IsVisible);
        Assert.True(CheckButton.IsEnabled);
    }

    [AvaloniaFact]
    public void Check_Available_VersionAndInstallButton()
    {
        StartAndCheck(Available);

        Assert.Equal("La version 1.3.0 est disponible.", Status);
        Assert.True(InstallButton.IsVisible);
        Assert.True(InstallButton.IsEnabled);
    }

    [AvaloniaFact]
    public void Check_Failed_ErrorShown()
    {
        StartAndCheck(new(UpdateCheckState.Failed, Error: "Serveur injoignable"));

        Assert.Equal("Impossible de rechercher les mises à jour : Serveur injoignable", Status);
        Assert.False(InstallButton.IsVisible);
    }

    [AvaloniaFact]
    public void CheckAgain_NoLongerAvailable_InstallButtonHidden()
    {
        StartAndCheck(Available);
        _updater.Result = new(UpdateCheckState.UpToDate);

        Click(CheckButton);

        Assert.Equal(2, _updater.Checks);
        Assert.False(InstallButton.IsVisible);
    }

    [AvaloniaFact]
    public void Check_Available_SidebarButtonShown_ThenHiddenWhenUpToDate()
    {
        StartAndCheck(Available);
        Assert.True(SidebarButton.IsVisible);

        _updater.Result = new(UpdateCheckState.UpToDate);
        Click(CheckButton);

        Assert.False(SidebarButton.IsVisible);
    }

    // ------------------------------------------------------------------ At startup: download in the background, install on exit

    private Button SidebarButton => Find<Button>(JobList, "btnUpdate");
    private CheckBox CheckAtStartup => Find<CheckBox>(Settings, "chkCheckUpdatesAtStartup");
    private const string ReadyStatus = "La version 1.3.0 est téléchargée : elle sera installée à la fermeture de VibeClone.";

    /// <summary>Opens the view, then what the window does once shown (OnWindowOpenedAsync); <paramref name="result"/> answers the checks.</summary>
    private void StartAndOpen(UpdateCheckResult result, bool withJob = false)
    {
        if (withJob) WriteJobs(("Photos", @"C:\Photos"));
        _updater.Result = result;
        Start();
        Open();
    }

    private void Open()
    {
        _ = _view.OnWindowOpenedAsync();
        Dispatcher.UIThread.RunJobs();
    }

    private void OpenSettings() => Click(Find<Button>(JobList, "btnSettings"));

    [AvaloniaFact]
    public void Startup_Available_DownloadedInBackground_ReadyInSidebarAndSettings()
    {
        StartAndOpen(Available);

        Assert.Equal(1, _updater.Checks);
        Assert.Equal(1, _updater.Downloads);
        Assert.Equal(0, _updater.Installs);
        Assert.True(SidebarButton.IsVisible);
        Assert.Equal("⬆  Redémarrer pour installer 1.3.0", SidebarButton.Content);
        OpenSettings();
        Assert.Equal(ReadyStatus, Status);
        Assert.True(InstallButton.IsVisible);
        Assert.True(InstallButton.IsEnabled);
    }

    [AvaloniaFact]
    public void Startup_WhileDownloading_ProgressInSidebar_SettingsBusy()
    {
        var gate = new TaskCompletionSource();
        _updater.DownloadGate = gate;
        _updater.Progress.Add(40);
        StartAndOpen(Available);

        Assert.True(SidebarButton.IsVisible);
        Assert.Equal("⬇  Téléchargement de 1.3.0… 40 %", SidebarButton.Content);
        OpenSettings();
        Assert.Equal("Téléchargement de la version 1.3.0… 40 %", Status);
        Assert.False(CheckButton.IsEnabled);

        gate.SetResult();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ReadyStatus, Status);
        Assert.Equal("⬆  Redémarrer pour installer 1.3.0", SidebarButton.Content);
        Assert.True(CheckButton.IsEnabled);
    }

    [AvaloniaFact]
    public void Startup_SidebarClickedWhileDownloading_ShowsSettings_NotDownloadedTwice()
    {
        var gate = new TaskCompletionSource();
        _updater.DownloadGate = gate;
        StartAndOpen(Available);

        Click(SidebarButton);

        Assert.True(Settings.IsVisible);
        Assert.Equal("Téléchargement de la version 1.3.0… 0 %", Status);
        Assert.Equal(1, _updater.Downloads);
        Assert.Equal(0, _updater.Installs);
        gate.SetResult();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Startup_DownloadFails_Quiet_OfferedToInstallByHand()
    {
        _updater.DownloadError = new IOException("Connexion perdue");
        StartAndOpen(Available);

        Assert.Equal("⬆  Mise à jour 1.3.0 disponible", SidebarButton.Content);
        OpenSettings();
        Assert.Equal("La version 1.3.0 est disponible.", Status);

        // Nothing downloaded: nothing installed on exit
        _view.InstallUpdateOnExit();
        Assert.Equal(0, _updater.Installs);

        // By hand: downloaded again, then installed and restarted
        _updater.DownloadError = null;
        Click(SidebarButton);
        Assert.Equal(2, _updater.Downloads);
        Assert.Equal(1, _updater.Installs);
        Assert.True(_updater.InstallRestart);
    }

    [AvaloniaTheory]
    [InlineData(UpdateCheckState.UpToDate)]
    [InlineData(UpdateCheckState.NotInstalled)]
    [InlineData(UpdateCheckState.NoSource)]
    [InlineData(UpdateCheckState.Failed)]
    public void Startup_NothingNew_NothingSaid_NothingDownloaded(UpdateCheckState state)
    {
        StartAndOpen(new(state, Error: "Serveur injoignable"));

        Assert.Equal(1, _updater.Checks);
        Assert.Equal(0, _updater.Downloads);
        Assert.False(SidebarButton.IsVisible);
        OpenSettings();
        Assert.False(Find<SelectableTextBlock>(Settings, "lblUpdateStatus").IsVisible);
        Assert.False(InstallButton.IsVisible);
    }

    [AvaloniaFact]
    public void Startup_TurnedOff_NoCheck()
    {
        new SettingsStore(_folder).Save(new AppSettings { CheckUpdatesAtStartup = false });

        StartAndOpen(Available);

        Assert.Equal(0, _updater.Checks);
        Assert.Equal(0, _updater.Downloads);
        Assert.False(SidebarButton.IsVisible);
        OpenSettings();
        Assert.False(CheckAtStartup.IsChecked);
    }

    [AvaloniaFact]
    public void TurnedOffInSettings_Saved_NoCheckAtNextStart()
    {
        StartAndOpen(new(UpdateCheckState.UpToDate));
        OpenSettings();
        Assert.True(CheckAtStartup.IsChecked);

        CheckAtStartup.IsChecked = false;
        Dispatcher.UIThread.RunJobs();

        Assert.False(new SettingsStore(_folder).Load().Settings.CheckUpdatesAtStartup);
        Restart();
        Open();
        Assert.Equal(1, _updater.Checks);
    }

    [AvaloniaFact]
    public void Exit_UpdateDownloaded_InstalledQuietlyWithoutRestart_Once()
    {
        StartAndOpen(Available);

        _view.InstallUpdateOnExit();
        _view.InstallUpdateOnExit();

        Assert.Equal(1, _updater.Installs);
        Assert.False(_updater.InstallRestart);
    }

    [AvaloniaFact]
    public void Exit_NothingFound_NothingInstalled()
    {
        StartAndOpen(new(UpdateCheckState.UpToDate));

        _view.InstallUpdateOnExit();

        Assert.Equal(0, _updater.Installs);
    }

    [AvaloniaFact]
    public void Exit_InstallerFails_NothingSaid()
    {
        StartAndOpen(Available);
        _updater.InstallError = new InvalidOperationException("Update.exe introuvable");

        _view.InstallUpdateOnExit();

        Assert.Equal(0, _updater.Installs);
    }

    [AvaloniaFact]
    public void SidebarButton_Ready_ShowsSettings_InstallsAndRestartsWithoutDownloadingAgain()
    {
        StartAndOpen(Available, withJob: true);
        var closed = false;
        _window.Closed += (_, _) => closed = true;

        Click(SidebarButton);
        Dispatcher.UIThread.RunJobs();

        Assert.True(Settings.IsVisible);
        Assert.Equal(1, _updater.Downloads);
        Assert.Equal(1, _updater.Installs);
        Assert.True(_updater.InstallRestart);
        Assert.True(closed);

        // The window closing: not installed a second time
        _view.InstallUpdateOnExit();
        Assert.Equal(1, _updater.Installs);
    }

    [AvaloniaFact]
    public void SidebarButton_JobRunning_RefusedWithMessage_StillInstalledOnExit()
    {
        StartAndOpen(Available, withJob: true);
        Select(ListedJobs[0]);
        Click(InDetail<Button>("btnRun"));
        Assert.Equal(JobStatus.Running, ListedJobs[0].RunState.Status);

        Click(SidebarButton);

        Assert.Equal("Exécution en cours", DialogHeading());
        Assert.Equal(0, _updater.Installs);
        Assert.True(SidebarButton.IsVisible);
        _view.InstallUpdateOnExit();
        Assert.Equal(1, _updater.Installs);
        Assert.False(_updater.InstallRestart);
    }

    [AvaloniaFact]
    public void CheckByHand_AfterDownload_StillReady()
    {
        StartAndOpen(Available);
        OpenSettings();

        Click(CheckButton);

        Assert.Equal(ReadyStatus, Status);
        Assert.Equal(1, _updater.Downloads);
        Assert.Equal("⬆  Redémarrer pour installer 1.3.0", SidebarButton.Content);
    }

    [AvaloniaFact]
    public void CheckByHand_NewerVersionThanDownloaded_Offered_NotInstalledOnExit()
    {
        StartAndOpen(Available);
        _updater.Result = new(UpdateCheckState.Available, Version: "1.4.0");
        OpenSettings();

        Click(CheckButton);

        Assert.Equal("La version 1.4.0 est disponible.", Status);
        Assert.Equal("⬆  Mise à jour 1.4.0 disponible", SidebarButton.Content);
        _view.InstallUpdateOnExit();
        Assert.Equal(0, _updater.Installs);
    }

    [AvaloniaFact]
    public void StartupCheck_AnsweredAfterACheckAskedByTheUser_Ignored()
    {
        var startupGate = new TaskCompletionSource();
        _updater.CheckGate = startupGate;
        StartAndOpen(Available);
        _updater.CheckGate = null;
        _updater.Result = new(UpdateCheckState.UpToDate);
        OpenSettings();
        Click(CheckButton);
        Assert.Equal("VibeClone est à jour.", Status);

        startupGate.SetResult();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("VibeClone est à jour.", Status);
        Assert.Equal(0, _updater.Downloads);
        Assert.False(SidebarButton.IsVisible);
        Assert.False(InstallButton.IsVisible);
    }

    // ------------------------------------------------------------------ Install

    [AvaloniaFact]
    public void Install_DownloadsInstallsAndClosesTheWindow()
    {
        StartAndCheck(Available, withJob: true);
        var closed = false;
        _window.Closed += (_, _) => closed = true;

        Click(InstallButton);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, _updater.Downloads);
        Assert.Equal(1, _updater.Installs);
        Assert.True(_updater.InstallRestart);
        Assert.True(closed);
    }

    [AvaloniaFact]
    public void Install_WhileDownloading_ProgressShownButtonsDisabled()
    {
        _updater.Progress.AddRange([10, 55]);
        _updater.DownloadGate = new TaskCompletionSource();
        StartAndCheck(Available);

        Click(InstallButton);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Téléchargement de la version 1.3.0… 55 %", Status);
        Assert.Equal("⬇  Téléchargement de 1.3.0… 55 %", SidebarButton.Content);
        Assert.False(InstallButton.IsEnabled);
        Assert.False(CheckButton.IsEnabled);
        Assert.Equal(0, _updater.Installs);

        _updater.DownloadGate.SetResult();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, _updater.Installs);
    }

    [AvaloniaFact]
    public void Install_DownloadFails_ErrorAndCanRetry()
    {
        _updater.DownloadError = new HttpRequestException("Délai dépassé");
        StartAndCheck(Available);
        var closed = false;
        _window.Closed += (_, _) => closed = true;

        Click(InstallButton);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Impossible de télécharger la version 1.3.0 : Délai dépassé", Status);
        Assert.Equal("⬆  Mise à jour 1.3.0 disponible", SidebarButton.Content);
        Assert.True(InstallButton.IsVisible);
        Assert.True(InstallButton.IsEnabled);
        Assert.Equal(0, _updater.Installs);
        Assert.False(closed);
    }

    [AvaloniaFact]
    public void Install_InstallerFails_ErrorAndWindowKept()
    {
        _updater.InstallError = new InvalidOperationException("Update.exe introuvable");
        StartAndCheck(Available);
        var closed = false;
        _window.Closed += (_, _) => closed = true;

        Click(InstallButton);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Impossible d'installer la version 1.3.0 : Update.exe introuvable", Status);
        Assert.True(InstallButton.IsEnabled);
        Assert.False(closed);
    }

    [AvaloniaFact]
    public void Install_JobRunning_RefusedWithMessage()
    {
        StartAndCheck(Available, withJob: true);
        Select(ListedJobs[0]);
        Click(InDetail<Button>("btnRun"));
        Assert.Equal(JobStatus.Running, ListedJobs[0].RunState.Status);
        Click(Find<Button>(JobList, "btnSettings"));

        Click(InstallButton);

        Assert.Equal("Exécution en cours", DialogHeading());
        Assert.Equal(0, _updater.Downloads);
        Assert.Equal(0, _updater.Installs);
    }

    [AvaloniaFact]
    public void Install_JobStartedDuringDownload_NotInstalled_InstalledOnExitInstead()
    {
        _updater.DownloadGate = new TaskCompletionSource();
        StartAndCheck(Available, withJob: true);
        Click(InstallButton);
        Dispatcher.UIThread.RunJobs();

        Select(ListedJobs[0]);
        Click(InDetail<Button>("btnRun"));
        _updater.DownloadGate.SetResult();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, _updater.Installs);
        Assert.Equal("Exécution en cours", DialogHeading());
        Assert.Equal(JobStatus.Running, ListedJobs[0].RunState.Status);
        Assert.Equal("La version 1.3.0 est téléchargée : elle sera installée à la fermeture de VibeClone.", Status);

        _view.InstallUpdateOnExit();
        Assert.Equal(1, _updater.Installs);
        Assert.False(_updater.InstallRestart);
    }
}
