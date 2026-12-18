using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace VibeClone.Rclone.Cli;

/// <summary>
/// An entry of rclone's log with "--use-json-log": a message (shown in the log as rclone's usual text line, see
/// <see cref="RcloneJsonLog.Text"/>), or a statistics report ("--stats 1s": bytes, speed, time left, files in flight),
/// which is not shown.
/// </summary>
/// <param name="Object">The file or remote the message is about ("photos/a.jpg"), null if none.</param>
/// <param name="Stats">The statistics when the entry is a statistics report, otherwise null.</param>
public sealed record RcloneLogEntry(DateTimeOffset Time, string Level, string Message, string? Object, RcloneStats? Stats);

/// <summary>A statistics report of rclone: totals of the command so far, and the files being transferred.</summary>
public sealed record RcloneStats(RunStats Totals, IReadOnlyList<FileProgress> Transferring);

/// <summary>Reads the lines rclone writes with "--use-json-log".</summary>
public static class RcloneJsonLog
{
    /// <summary>
    /// The entry of a JSON log line, null if the line is not one (rclone writes some lines as plain text anyway, e.g. a
    /// crash; they are shown as they are). Missing fields get neutral values; an "eta" of null means unknown.
    /// </summary>
    public static RcloneLogEntry? Parse(string line)
    {
        if (!line.StartsWith('{')) return null;
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var time = root.TryGetProperty("time", out var t) && t.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(t.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                ? parsed
                : DateTimeOffset.Now;
            var stats = root.TryGetProperty("stats", out var s) && s.ValueKind == JsonValueKind.Object ? ParseStats(s) : null;
            return new RcloneLogEntry(time, String(root, "level") ?? "info", String(root, "msg") ?? "", String(root, "object"), stats);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The entry as rclone writes it without "--use-json-log", in local time:
    /// "2026/12/10 14:05:31 INFO  : photos/a.jpg: Copied (new)".
    /// </summary>
    public static string Text(RcloneLogEntry entry)
    {
        var level = entry.Level.ToUpperInvariant().PadRight(6);
        var message = entry.Object is null ? entry.Message : $"{entry.Object}: {entry.Message}";
        return RcloneLog.Line(entry.Time.LocalDateTime, level, message);
    }

    /// <summary>
    /// rclone's speed is a moving average that stays at 0 (and the time left unknown) for the first seconds of a
    /// transfer: until then, the average speed since the start (bytes / transfer time), and the time left at that speed.
    /// </summary>
    private static RcloneStats ParseStats(JsonElement stats)
    {
        long bytes = Long(stats, "bytes"), total = Long(stats, "totalBytes");
        var speed = Number(stats, "speed") ?? 0;
        var eta = Number(stats, "eta") is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;
        if (speed <= 0 && bytes > 0 && Number(stats, "transferTime") is { } transferTime && transferTime > 0)
        {
            speed = bytes / transferTime;
            eta ??= total >= bytes ? TimeSpan.FromSeconds(Math.Round((total - bytes) / speed)) : null;
        }
        var totals = new RunStats(bytes, total, speed, eta);
        var transferring = new List<FileProgress>();
        if (stats.TryGetProperty("transferring", out var files) && files.ValueKind == JsonValueKind.Array)
        {
            foreach (var file in files.EnumerateArray())
            {
                if (file.ValueKind != JsonValueKind.Object || String(file, "name") is not { } name) continue;
                transferring.Add(new FileProgress(name, Long(file, "bytes"), Long(file, "size")));
            }
        }
        return new RcloneStats(totals, transferring);
    }

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

    /// <summary>A whole number of bytes (0 when missing; rclone writes -1 for an unknown size, kept as 0).</summary>
    private static long Long(JsonElement element, string name) =>
        Number(element, name) is { } number && number > 0 ? (long)number : 0;
}
