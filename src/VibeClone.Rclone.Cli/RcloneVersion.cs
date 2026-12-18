using System;
using System.Text.RegularExpressions;

namespace VibeClone.Rclone.Cli;

/// <summary>Reads the output of "rclone version".</summary>
public static partial class RcloneVersion
{
    /// <summary>
    /// Version from the first line of "rclone version" ("rclone v1.68.2", "rclone v1.69.0-beta.8360.abc", "rclone v1.70.0-DEV"),
    /// pre-release suffix ignored; null if the output is not recognized.
    /// </summary>
    public static Version? Parse(string? output)
    {
        if (output is null) return null;
        var match = VersionRegex().Match(output);
        if (!match.Success) return null;
        var major = int.Parse(match.Groups[1].Value);
        var minor = int.Parse(match.Groups[2].Value);
        return match.Groups[3].Success ? new Version(major, minor, int.Parse(match.Groups[3].Value)) : new Version(major, minor);
    }

    [GeneratedRegex(@"^\s*rclone\s+v(\d{1,6})\.(\d{1,6})(?:\.(\d{1,6}))?", RegexOptions.IgnoreCase)]
    private static partial Regex VersionRegex();
}
