using VibeClone.Services.Updates;

namespace VibeClone.Tests;

/// <summary>Updater for the UI tests: results decided by the test, nothing downloaded or installed.</summary>
public sealed class FakeAppUpdater : IAppUpdater
{
    /// <summary>Result of the next checks.</summary>
    public UpdateCheckResult Result { get; set; } = new(UpdateCheckState.UpToDate);

    /// <summary>Set: the checks wait for it before answering (null: they answer at once), with the result of their start.</summary>
    public TaskCompletionSource? CheckGate { get; set; }

    /// <summary>Progress reported by each download, in order.</summary>
    public List<int> Progress { get; } = new();

    /// <summary>Set: the downloads wait for it (null: they end at once).</summary>
    public TaskCompletionSource? DownloadGate { get; set; }

    /// <summary>Thrown by the downloads (null: they succeed).</summary>
    public Exception? DownloadError { get; set; }

    /// <summary>Thrown by <see cref="InstallOnExit"/> (null: it succeeds).</summary>
    public Exception? InstallError { get; set; }

    public int Checks { get; private set; }
    public int Downloads { get; private set; }
    public int Installs { get; private set; }

    /// <summary>The last install restarts VibeClone (install now) or not (on exit); null: none yet.</summary>
    public bool? InstallRestart { get; private set; }

    public async Task<UpdateCheckResult> CheckAsync()
    {
        Checks++;
        var result = Result;
        if (CheckGate is { } gate) await gate.Task;
        return result;
    }

    public async Task DownloadAsync(Action<int> progress)
    {
        Downloads++;
        foreach (var percent in Progress) progress(percent);
        if (DownloadGate is { } gate) await gate.Task;
        if (DownloadError is { } error) throw error;
    }

    public void InstallOnExit(bool restart)
    {
        if (InstallError is { } error) throw error;
        Installs++;
        InstallRestart = restart;
    }
}
