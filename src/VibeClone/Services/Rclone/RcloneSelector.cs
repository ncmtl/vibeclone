using System;
using VibeClone.Rclone;
using VibeClone.Rclone.Cli;
using VibeClone.Rclone.Mock;

namespace VibeClone.Services.Rclone;

/// <summary>Chooses the real rclone or the simulation from the VIBECLONE_RCLONE environment variable.</summary>
public static class RcloneSelector
{
    public const string EnvironmentVariable = "VIBECLONE_RCLONE";

    /// <summary>Value of <see cref="EnvironmentVariable"/> that turns the simulation on (case ignored).</summary>
    public const string MockValue = "mock";

    public static bool IsMockRequested(string? variableValue) =>
        string.Equals(variableValue?.Trim(), MockValue, StringComparison.OrdinalIgnoreCase);

    /// <summary>The simulation if <paramref name="variableValue"/> asks for it, otherwise the real rclone.</summary>
    public static IRclone Create(string? variableValue) =>
        IsMockRequested(variableValue) ? new RcloneMock() : new RcloneCli(new RcloneDetector());

    /// <summary>rclone used by the application, from this process's environment.</summary>
    public static IRclone FromEnvironment() => Create(Environment.GetEnvironmentVariable(EnvironmentVariable));
}
