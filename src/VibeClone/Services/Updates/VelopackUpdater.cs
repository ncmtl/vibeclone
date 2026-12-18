using System;
using System.IO;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace VibeClone.Services.Updates;

/// <summary>
/// Updates through Velopack, from the releases of a GitHub or Forgejo repository or from a folder. Thin wrapper over Velopack's
/// UpdateManager, not unit-tested: the views are tested with a fake <see cref="IAppUpdater"/>.
/// </summary>
public sealed class VelopackUpdater : IAppUpdater
{
    private readonly UpdateManager? _manager;
    // Version found by the last check, downloaded then installed.
    private UpdateInfo? _update;

    /// <param name="address">Repository or folder holding the releases (see <see cref="UpdateSource"/>); null: no update.</param>
    public VelopackUpdater(string? address)
    {
        if (address is null) return;
        // Public repositories: no access token (it would be readable by anyone in the application)
        IUpdateSource source =
            UpdateSource.IsFolder(address) ? new SimpleFileSource(new DirectoryInfo(address))
            : UpdateSource.IsGitHub(address) ? new GithubSource(address, accessToken: null, prerelease: false)
            : new GiteaSource(address, accessToken: null, prerelease: false);
        _manager = new UpdateManager(source);
    }

    /// <summary>Updater of the application, from the address set at build time.</summary>
    public static VelopackUpdater FromAssembly() => new(UpdateSource.FromAssembly(typeof(VelopackUpdater).Assembly));

    public async Task<UpdateCheckResult> CheckAsync()
    {
        if (_manager is null) return new(UpdateCheckState.NoSource);
        if (!_manager.IsInstalled) return new(UpdateCheckState.NotInstalled);
        try
        {
            _update = await _manager.CheckForUpdatesAsync();
            return _update is null
                ? new(UpdateCheckState.UpToDate)
                : new(UpdateCheckState.Available, Version: _update.TargetFullRelease.Version.ToString());
        }
        catch (Exception ex)
        {
            _update = null;
            return new(UpdateCheckState.Failed, Error: ex.Message);
        }
    }

    public async Task DownloadAsync(Action<int> progress)
    {
        if (_manager is null || _update is null) throw new InvalidOperationException("No update to download.");
        // Off the UI thread: part of Velopack's download (checking, extracting the package) runs synchronously
        var update = _update;
        await Task.Run(() => _manager.DownloadUpdatesAsync(update, progress));
    }

    public void InstallOnExit(bool restart)
    {
        if (_manager is null || _update is null) throw new InvalidOperationException("No update to install.");
        _manager.WaitExitThenApplyUpdates(_update.TargetFullRelease, silent: !restart, restart: restart);
    }
}
