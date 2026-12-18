using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace VibeClone.Rclone.Cli;

/// <summary>Where the rclone executable was looked for, and what was found.</summary>
/// <param name="Path">Executable to use; null if none was found automatically.</param>
/// <param name="IsConfigured">The path comes from the settings (it is not checked to exist).</param>
public record RcloneLocation(string? Path, bool IsConfigured);

/// <summary>Finds the rclone executable.</summary>
public static class RcloneLocator
{
    public static string ExecutableName => OperatingSystem.IsWindows() ? "rclone.exe" : "rclone";

    /// <summary>
    /// Folders where rclone is usually installed, looked in after the PATH. macOS: Homebrew (Apple silicon, then Intel) and
    /// rclone's own installer; an application started from the Finder does not get the PATH of the terminal.
    /// </summary>
    public static IReadOnlyList<string> UsualFolders { get; } =
        OperatingSystem.IsMacOS() ? ["/opt/homebrew/bin", "/usr/local/bin"] : [];

    /// <summary>
    /// The path chosen by the user if any (environment variables expanded), otherwise the first rclone executable
    /// found in the folders of <paramref name="pathVariable"/>, then of <paramref name="usualFolders"/> (in order). Not next to the application: once installed, its
    /// folder is replaced by each update.
    /// </summary>
    public static RcloneLocation Locate(string? configuredPath, string? pathVariable, IReadOnlyList<string>? usualFolders = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
            return new(Environment.ExpandEnvironmentVariables(configuredPath.Trim().Trim('"')), IsConfigured: true);

        foreach (var folder in SplitPath(pathVariable).Concat(usualFolders ?? []))
        {
            string candidate;
            try
            {
                candidate = System.IO.Path.Combine(folder, ExecutableName);
            }
            catch (ArgumentException)
            {
                continue; // Invalid characters in a PATH entry.
            }
            if (File.Exists(candidate)) return new(System.IO.Path.GetFullPath(candidate), IsConfigured: false);
        }
        return new(null, IsConfigured: false);
    }

    /// <summary>Folders of a PATH-like variable: empty entries skipped, quotes and spaces trimmed.</summary>
    public static string[] SplitPath(string? pathVariable) =>
        (pathVariable ?? "")
            .Split(System.IO.Path.PathSeparator)
            .Select(p => p.Trim().Trim('"').Trim())
            .Where(p => p.Length > 0)
            .ToArray();
}
