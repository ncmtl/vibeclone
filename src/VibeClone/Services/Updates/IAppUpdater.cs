using System;
using System.Threading.Tasks;

namespace VibeClone.Services.Updates;

/// <summary>
/// Updates of the installed application (Velopack in the application, a fake in the tests): check for a newer version,
/// download it, then install it when the application quits and restart it.
/// </summary>
public interface IAppUpdater
{
    /// <summary>Looks for a newer version. Never throws: a failure is returned as <see cref="UpdateCheckState.Failed"/>.</summary>
    Task<UpdateCheckResult> CheckAsync();

    /// <summary>
    /// Downloads the version found by the last <see cref="CheckAsync"/> (<paramref name="progress"/>: 0 to 100).
    /// Throws <see cref="InvalidOperationException"/> if no version was found, any exception of the download otherwise.
    /// </summary>
    Task DownloadAsync(Action<int> progress);

    /// <summary>
    /// Starts the installer of the downloaded version: it waits for the application to quit (one minute at most) and
    /// installs the version. <paramref name="restart"/>: it shows its progress and restarts the application (install now,
    /// the caller then closes the application); otherwise it works silently (install when the user quits).
    /// </summary>
    void InstallOnExit(bool restart);
}

/// <summary>Result of an update check.</summary>
public enum UpdateCheckState
{
    /// <summary>The application was not installed by its installer (development, copied folder): no update.</summary>
    NotInstalled,

    /// <summary>This build does not say where to find the updates (built without an update address).</summary>
    NoSource,

    UpToDate,

    /// <summary>A newer version can be downloaded: <see cref="UpdateCheckResult.Version"/>.</summary>
    Available,

    /// <summary>The check failed (server unreachable…): <see cref="UpdateCheckResult.Error"/>.</summary>
    Failed,
}

/// <param name="Version">Version available (<see cref="UpdateCheckState.Available"/>).</param>
/// <param name="Error">Why the check failed (<see cref="UpdateCheckState.Failed"/>).</param>
public sealed record UpdateCheckResult(UpdateCheckState State, string? Version = null, string? Error = null);
