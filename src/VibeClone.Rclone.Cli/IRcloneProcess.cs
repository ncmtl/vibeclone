using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace VibeClone.Rclone.Cli;

/// <summary>
/// Starts rclone commands: real processes (<see cref="RcloneProcessRunner"/>), or a fake in the tests, which replays
/// rclone's output as the test decides.
/// </summary>
public interface IRcloneProcessRunner
{
    /// <summary>
    /// Starts <paramref name="executable"/> with <paramref name="arguments"/> (one per item, never through a shell).
    /// Each line it writes is passed as it comes, possibly from a background thread: standard output to
    /// <paramref name="onOutput"/> (data: lsjson's JSON), standard error to <paramref name="onError"/> (rclone's log).
    /// Throws if the process cannot be started (Win32Exception…).
    /// </summary>
    IRcloneProcess Start(string executable, IReadOnlyList<string> arguments, Action<string> onOutput, Action<string> onError);
}

/// <summary>An rclone process started by <see cref="IRcloneProcessRunner"/>.</summary>
public interface IRcloneProcess
{
    /// <summary>Its exit code, once it has ended and all its output has been passed on.</summary>
    Task<int> Exited { get; }

    /// <summary>Ends it at once, with the processes it started. Nothing once ended.</summary>
    void Kill();
}
