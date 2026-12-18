using VibeClone.Localization;
using VibeClone.Services.Updates;

namespace VibeClone.Views.Main.Messages;

/// <summary>What the "Updates" card of the settings shows.</summary>
/// <param name="Text">Status line (empty: nothing to say yet).</param>
/// <param name="IsError">The status line reports a failure (shown in red).</param>
/// <param name="CanInstall">A version was found: the install button is shown.</param>
/// <param name="IsBusy">A check, download or install is in progress: the buttons are disabled.</param>
public sealed record UpdateStatusDisplay(string Text, bool IsError = false, bool CanInstall = false, bool IsBusy = false);

/// <summary>The sidebar's update button: its text and tooltip.</summary>
public sealed record UpdateButtonDisplay(string Text, string Tip);

/// <summary>Texts of the application updates (settings screen, messages).</summary>
public static class UpdateDisplay
{
    /// <summary>"Installed version: 1.2.0", under the card's title.</summary>
    public static string VersionText(string version) => string.Format(Strings.Updates_InstalledVersion, version);

    /// <summary>"v1.2.0", at the bottom left of the sidebar.</summary>
    public static string ShortVersionText(string version) => $"v{version}";

    /// <summary>Sidebar button: a version was found but is not downloaded (the startup download failed, or found in the settings).</summary>
    public static UpdateButtonDisplay SidebarAvailable(string version) =>
        new(string.Format(Strings.Updates_SidebarAvailable, version), string.Format(Strings.Updates_SidebarAvailableTip, version));

    /// <summary>Sidebar button: the version is being downloaded (at startup, or to install it now).</summary>
    public static UpdateButtonDisplay SidebarDownloading(string version, int percent) =>
        new(string.Format(Strings.Updates_SidebarDownloading, version, percent), string.Format(Strings.Updates_SidebarDownloadingTip, version));

    /// <summary>Sidebar button: the version is downloaded, installed when VibeClone closes.</summary>
    public static UpdateButtonDisplay SidebarReady(string version) =>
        new(string.Format(Strings.Updates_SidebarReady, version), string.Format(Strings.Updates_SidebarReadyTip, version));

    /// <summary>Before any check.</summary>
    public static readonly UpdateStatusDisplay NotChecked = new("");

    public static UpdateStatusDisplay Checking => new(Strings.Updates_Checking, IsBusy: true);

    public static UpdateStatusDisplay CheckResult(UpdateCheckResult result) => result.State switch
    {
        UpdateCheckState.NotInstalled => new(Strings.Updates_NotInstalled),
        UpdateCheckState.NoSource => new(Strings.Updates_NoSource),
        UpdateCheckState.UpToDate => new(Strings.Updates_UpToDate),
        UpdateCheckState.Available => new(string.Format(Strings.Updates_Available, result.Version), CanInstall: true),
        _ => new(string.Format(Strings.Updates_CheckFailed, result.Error), IsError: true),
    };

    public static UpdateStatusDisplay Downloading(string version, int percent) =>
        new(string.Format(Strings.Updates_Downloading, version, percent), IsBusy: true);

    /// <summary>Downloaded (in the background at startup, or a job was started during the download): installed on exit.</summary>
    public static UpdateStatusDisplay Ready(string version) => new(string.Format(Strings.Updates_Ready, version), CanInstall: true);

    /// <summary>The download failed: the version is still available, the install can be tried again.</summary>
    public static UpdateStatusDisplay DownloadFailed(string version, string error) =>
        new(string.Format(Strings.Updates_DownloadFailed, version, error), IsError: true, CanInstall: true);

    public static UpdateStatusDisplay Installing(string version) => new(string.Format(Strings.Updates_Installing, version), IsBusy: true);

    /// <summary>The installer could not be started (or the window stayed open): the install can be tried again.</summary>
    public static UpdateStatusDisplay InstallFailed(string version, string error) =>
        new(string.Format(Strings.Updates_InstallFailed, version, error), IsError: true, CanInstall: true);

    /// <summary>Message when installing while jobs are running (installing restarts VibeClone).</summary>
    public static (string Heading, string Message) RunsInProgress =>
        (Strings.Updates_RunsInProgressHeading, Strings.Updates_RunsInProgress);
}
