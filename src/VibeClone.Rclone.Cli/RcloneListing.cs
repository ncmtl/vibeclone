using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VibeClone.Rclone.Cli;

/// <summary>
/// A file listed by "rclone lsjson": path below the listed root ("a/b.txt"), size, date, and hash if asked; or a
/// folder (<paramref name="IsDir"/>: its path, no size).
/// </summary>
public sealed record ListedFile(string Path, long Size, DateTimeOffset ModTime, string? Hash = null, bool IsDir = false);

/// <summary>
/// What "rclone backend features" tells of a remote (or local path) for comparing: the precision of its file dates
/// (null when it keeps none: the dates cannot be compared), and the hashes it knows.
/// </summary>
public sealed record RcloneFeatures(TimeSpan? Precision, IReadOnlyList<string> Hashes);

/// <summary>Reads the JSON rclone writes for "lsjson" and "backend features".</summary>
public static class RcloneListing
{
    // rclone's fs.ModTimeNotSupported (100 years): a remote that keeps no dates gives that precision.
    private static readonly TimeSpan NoModTime = TimeSpan.FromDays(365);

    // Preferred hashes when both sides know several: the most common ones first.
    private static readonly string[] PreferredHashes = ["md5", "sha1", "sha256", "crc32", "quickxor", "dropbox"];

    /// <summary>
    /// The files and folders of "rclone lsjson -R" (its standard output, a JSON array, given line by line); with
    /// <paramref name="hashType"/>, the hash of that type of each file (from "--hash --hash-type"), null if missing.
    /// Throws <see cref="JsonException"/> if the output is not lsjson's.
    /// </summary>
    public static List<ListedFile> ParseLsJson(IEnumerable<string> lines, string? hashType = null)
    {
        using var json = JsonDocument.Parse(string.Join("\n", lines));
        var files = new List<ListedFile>();
        foreach (var entry in json.RootElement.EnumerateArray())
        {
            if (entry.TryGetProperty("IsDir", out var isDir) && isDir.GetBoolean())
            {
                // A folder's size and date mean nothing (-1 or the listing time on some remotes)
                files.Add(new ListedFile(entry.GetProperty("Path").GetString()!, 0, default, IsDir: true));
                continue;
            }
            string? hash = null;
            if (hashType is not null && entry.TryGetProperty("Hashes", out var hashes) && hashes.TryGetProperty(hashType, out var value))
                hash = value.GetString();
            files.Add(new ListedFile(
                entry.GetProperty("Path").GetString()!,
                entry.GetProperty("Size").GetInt64(),
                entry.GetProperty("ModTime").GetDateTimeOffset(),
                hash));
        }
        return files;
    }

    /// <summary>The date precision and hashes of "rclone backend features" (its standard output, given line by line).</summary>
    public static RcloneFeatures ParseFeatures(IEnumerable<string> lines)
    {
        using var json = JsonDocument.Parse(string.Join("\n", lines));
        var root = json.RootElement;
        // In nanoseconds
        TimeSpan? precision = root.TryGetProperty("Precision", out var p) ? TimeSpan.FromTicks(p.GetInt64() / 100) : null;
        if (precision >= NoModTime) precision = null;
        var hashes = root.TryGetProperty("Hashes", out var h) && h.ValueKind == JsonValueKind.Array
            ? h.EnumerateArray().Select(e => e.GetString()!).ToList()
            : [];
        return new RcloneFeatures(precision, hashes);
    }

    /// <summary>A hash both sides know (the most common one if several), null if none.</summary>
    public static string? CommonHash(RcloneFeatures left, RcloneFeatures right)
    {
        var common = left.Hashes.Intersect(right.Hashes, StringComparer.OrdinalIgnoreCase).ToList();
        return PreferredHashes.FirstOrDefault(h => common.Contains(h, StringComparer.OrdinalIgnoreCase)) ?? common.FirstOrDefault();
    }

    /// <summary>
    /// How close two dates must be to count as the same (rclone's rule: the coarser precision of both sides, and at least
    /// <see cref="RcloneCommandLine.DateTolerance"/>, the "--modify-window" of the runs); null when one side keeps no dates.
    /// </summary>
    public static TimeSpan? ModifyWindow(RcloneFeatures left, RcloneFeatures right) =>
        left.Precision is { } l && right.Precision is { } r
            ? new[] { l, r, RcloneCommandLine.DateTolerance }.Max()
            : null;
}
