using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using VibeClone.Rclone.Cli.Localization;

namespace VibeClone.Rclone.Cli;

/// <summary>
/// Why a run of the real rclone failed (shown in the log and the history), and the errors read from
/// rclone's own log lines.
/// </summary>
public static partial class RcloneCliMessages
{
    public static string NotDetected => Strings.NotDetected;

    public static string StartFailed(string detail) => string.Format(Strings.StartFailed, detail);

    public static string ExitCode(int code) => string.Format(Strings.ExitCode, code);

    /// <summary>The comparison could not read the source or the destination: <paramref name="detail"/> is rclone's error.</summary>
    public static string CannotList(bool source, string detail) =>
        string.Format(source ? Strings.CannotListSource : Strings.CannotListDestination, detail);

    /// <summary>Log line: first bidirectional run, rclone bisync has no listing yet and is run with --resync.</summary>
    public static string BisyncFirstRun => Strings.BisyncFirstRun;

    /// <summary>rclone answered something the application could not read (a version it does not know?).</summary>
    public static string UnreadableOutput(string command) => string.Format(Strings.UnreadableOutput, command);

    /// <summary>
    /// The file of a log line saying rclone processed it ("2026/12/10 14:05:31 INFO  : a/b.txt: Copied (new)" →
    /// "a/b.txt"; same for "Copied (replaced existing)", "Deleted", "Moved (server-side)"…), or the folder rclone created
    /// ("photos: Made directory with metadata (…)") or removed ("photos: Removing directory"); null for any other line.
    /// </summary>
    public static string? ProcessedFile(string line)
    {
        var match = ProcessedLine().Match(line);
        return match.Success ? match.Groups["path"].Value : null;
    }

    /// <summary>The last error message among these log lines (see <see cref="ErrorMessage"/>), null if none.</summary>
    public static string? LastError(IEnumerable<string> lines) => lines.Select(ErrorMessage).LastOrDefault(m => m is not null);

    /// <summary>
    /// The message of an error line of rclone's log ("2026/12/10 14:05:30 ERROR : photo.jpg: permission denied" →
    /// "photo.jpg: permission denied", same for CRITICAL), or of its final "Failed to sync: …" line (NOTICE level since
    /// rclone 1.76, none before); null for any other line.
    /// </summary>
    public static string? ErrorMessage(string line)
    {
        var match = ErrorLine().Match(line);
        if (match.Success) return match.Groups["message"].Value.Trim();
        match = FailedLine().Match(line);
        return match.Success ? match.Groups["message"].Value.Trim() : null;
    }

    [GeneratedRegex(@"^\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2} (?:ERROR|CRITICAL)\s*:\s*(?<message>.+)$")]
    private static partial Regex ErrorLine();

    [GeneratedRegex(@"^\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2} INFO\s*:\s*(?<path>.+): (?:Copied \(.*\)|Deleted|Moved \(.*\)|Made directory.*|Removing directory)$")]
    private static partial Regex ProcessedLine();

    // rclone 1.76: "NOTICE: Failed to copy: …"; older versions: no level
    [GeneratedRegex(@"^\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2} (?:[A-Z]+\s*:\s*)?(?<message>Failed to .+)$")]
    private static partial Regex FailedLine();
}
