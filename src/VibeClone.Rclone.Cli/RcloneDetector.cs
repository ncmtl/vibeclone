using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli;

/// <summary>Exit code and standard output of a process.</summary>
public record ProcessOutput(int ExitCode, string Output);

/// <summary>Finds rclone (see <see cref="RcloneLocator"/>) and checks it with "rclone version".</summary>
public class RcloneDetector
{
    /// <summary>
    /// Oldest supported version: 1.66 brought the reworked bisync (--resilient, --recover, --conflict-resolve)
    /// that the "Bidirectionnel" mode relies on.
    /// </summary>
    public static readonly Version MinimumVersion = new(1, 66);

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly Func<string, CancellationToken, Task<ProcessOutput>> _runVersion;
    private readonly Func<string?> _pathVariable;

    /// <summary>Detector used by the application: real processes, real PATH.</summary>
    public RcloneDetector()
        : this((path, ct) => RunVersionAsync(path, DefaultTimeout, ct),
            () => Environment.GetEnvironmentVariable("PATH"))
    {
    }

    /// <param name="runVersion">Runs "&lt;path&gt; version"; may throw (Win32Exception, TimeoutException…).</param>
    public RcloneDetector(Func<string, CancellationToken, Task<ProcessOutput>> runVersion, Func<string?> pathVariable)
    {
        _runVersion = runVersion;
        _pathVariable = pathVariable;
    }

    /// <summary>Looks for rclone (<paramref name="configuredPath"/> if set) and checks its version.</summary>
    public Task<RcloneInfo> DetectAsync(string? configuredPath, CancellationToken cancellationToken = default) =>
        CheckAsync(RcloneLocator.Locate(configuredPath, _pathVariable(), RcloneLocator.UsualFolders), cancellationToken);

    public async Task<RcloneInfo> CheckAsync(RcloneLocation location, CancellationToken cancellationToken = default)
    {
        if (location.Path is not { } path || !File.Exists(path))
            return new(RcloneState.NotFound, location.Path, location.IsConfigured);

        RcloneInfo Unusable(RcloneFailure failure, string? detail) =>
            new(RcloneState.Unusable, path, location.IsConfigured, Failure: failure, Detail: detail);

        ProcessOutput result;
        try
        {
            result = await _runVersion(path, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return Unusable(RcloneFailure.Timeout, null);
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return Unusable(RcloneFailure.StartFailed, ex.Message);
        }

        if (result.ExitCode != 0) return Unusable(RcloneFailure.ExitCode, result.ExitCode.ToString());
        var version = RcloneVersion.Parse(result.Output);
        if (version is null) return Unusable(RcloneFailure.UnrecognizedOutput, FirstLine(result.Output));
        return version < MinimumVersion
            ? new(RcloneState.TooOld, path, location.IsConfigured, version, RequiredVersion: MinimumVersion)
            : new(RcloneState.Ready, path, location.IsConfigured, version);
    }

    /// <summary>
    /// Runs "&lt;path&gt; version" without a window and returns its output.
    /// Throws Win32Exception if it cannot be started, TimeoutException (after killing it) if it does not end in time.
    /// </summary>
    public static async Task<ProcessOutput> RunVersionAsync(string path, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(path)
        {
            ArgumentList = { "version" },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The process did not start.");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException();
        }
        await error.ConfigureAwait(false);
        return new(process.ExitCode, await output.ConfigureAwait(false));
    }

    private static string? FirstLine(string output) =>
        output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
}
