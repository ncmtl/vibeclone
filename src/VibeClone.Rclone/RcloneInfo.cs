using System;

namespace VibeClone.Rclone;

public enum RcloneState
{
    /// <summary>Found, and recent enough.</summary>
    Ready,
    /// <summary>No executable found automatically, or the configured file does not exist.</summary>
    NotFound,
    /// <summary>Found, but older than the oldest version supported (see <see cref="RcloneInfo.RequiredVersion"/>).</summary>
    TooOld,
    /// <summary>Found, but "rclone version" failed (see <see cref="RcloneInfo.Failure"/>).</summary>
    Unusable,
}

public enum RcloneFailure
{
    None,
    /// <summary>The process could not be started (not an executable, access denied…).</summary>
    StartFailed,
    /// <summary>"rclone version" did not answer in time.</summary>
    Timeout,
    /// <summary>"rclone version" ended with a non-zero exit code.</summary>
    ExitCode,
    /// <summary>The output of "rclone version" is not recognized.</summary>
    UnrecognizedOutput,
}

/// <summary>Result of looking for rclone and checking its version.</summary>
/// <param name="Path">Executable checked (null if none was found automatically).</param>
/// <param name="IsConfigured">The path comes from the settings.</param>
/// <param name="Detail">For <see cref="RcloneState.Unusable"/>: system message, exit code or first output line.</param>
/// <param name="RequiredVersion">For <see cref="RcloneState.TooOld"/>: the oldest version the check accepts.</param>
public record RcloneInfo(
    RcloneState State,
    string? Path = null,
    bool IsConfigured = false,
    Version? Version = null,
    RcloneFailure Failure = RcloneFailure.None,
    string? Detail = null,
    Version? RequiredVersion = null)
{
    public bool IsReady => State == RcloneState.Ready;
}
