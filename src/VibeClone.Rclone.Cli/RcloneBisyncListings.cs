using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli;

/// <summary>A file or folder of a listing "rclone bisync" kept of one side: its size and date then.</summary>
public sealed record BisyncListed(string Path, bool IsDir, long Size, DateTimeOffset ModTime);

/// <summary>The listings of both sides "rclone bisync" kept at its last run, by path (folders without their final "/").</summary>
public sealed record BisyncListings(IReadOnlyDictionary<string, BisyncListed> Left, IReadOnlyDictionary<string, BisyncListed> Right);

/// <summary>
/// The listings "rclone bisync" keeps in its working folder (<see cref="SyncRequest.BisyncWorkDir"/>): one per side,
/// "&lt;session&gt;.path1.lst" (the source) and "&lt;session&gt;.path2.lst" (the destination), the session being named
/// after both paths. Without them rclone refuses to run without "--resync" (first run); with them, compared with the
/// current listings, they tell what changed on each side since (<see cref="CompareItem.Changed"/>): what rclone bisync
/// will do, shown by the preview.
/// <para>
/// The format, "# bisync listing v1 from &lt;date&gt;" then one line per entry:
/// <c>-        2 - - 2026-12-13T01:19:30.708108100+0000 "f.txt"</c> (type: "-" file, "d" folder; size, -1 for a
/// folder; hash; id; date; path quoted like Go). The working folder holds one session: the application gives each pair
/// of paths its own folder.
/// </para>
/// </summary>
public static partial class RcloneBisyncListings
{
    private const string Header = "# bisync listing v1";
    private const string LeftSuffix = ".path1.lst";
    private const string RightSuffix = ".path2.lst";

    // Two dates of the same file within this window are the same (rclone writes nanoseconds, .NET keeps 100 ns).
    private static readonly TimeSpan DateWindow = TimeSpan.FromMilliseconds(1);

    [GeneratedRegex("""^(?<type>\S)\s+(?<size>-?\d+)\s+\S+\s+\S+\s+(?<date>\S+)\s+"(?<path>.*)"$""")]
    private static partial Regex EntryLine();

    [GeneratedRegex(@"^(?<time>\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2})(\.(?<fraction>\d+))?(?<offset>Z|[+-]\d{2}:?\d{2})$")]
    private static partial Regex DateText();

    /// <summary>
    /// The path of the source listing of the session kept in the working folder (the latest written if there are
    /// several), when the destination one is there too; null otherwise: rclone bisync has not completed a run there.
    /// </summary>
    public static string? Find(string? workDir)
    {
        if (workDir is null || !Directory.Exists(workDir)) return null;
        try
        {
            return new DirectoryInfo(workDir).GetFiles("*" + LeftSuffix)
                .Where(f => File.Exists(RightOf(f.FullName)))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault()?.FullName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string RightOf(string leftListing) => leftListing[..^LeftSuffix.Length] + RightSuffix;

    /// <summary>The listings of the job's working folder; null when there are none (first run) or they cannot be read.</summary>
    public static BisyncListings? Load(SyncRequest job)
    {
        if (Find(job.BisyncWorkDir) is not { } left) return null;
        try
        {
            var leftEntries = Parse(File.ReadAllLines(left, Encoding.UTF8));
            var rightEntries = Parse(File.ReadAllLines(RightOf(left), Encoding.UTF8));
            return leftEntries is null || rightEntries is null ? null : new BisyncListings(leftEntries, rightEntries);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The entries of a listing, by path; null when it is not one (no header, a line not understood).</summary>
    public static Dictionary<string, BisyncListed>? Parse(IEnumerable<string> lines)
    {
        var entries = new Dictionary<string, BisyncListed>(StringComparer.Ordinal);
        var first = true;
        foreach (var line in lines)
        {
            if (first)
            {
                if (!line.StartsWith(Header, StringComparison.Ordinal)) return null;
                first = false;
                continue;
            }
            if (line.Length == 0) continue;
            var match = EntryLine().Match(line);
            if (!match.Success || Unquote(match.Groups["path"].Value) is not { } path || ParseDate(match.Groups["date"].Value) is not { } date)
                return null;
            entries.TryAdd(path, new BisyncListed(path, match.Groups["type"].Value == "d",
                long.Parse(match.Groups["size"].Value, CultureInfo.InvariantCulture), date));
        }
        return first ? null : entries;
    }

    /// <summary>A date as rclone writes it ("2026-12-13T01:19:30.708108100+0000"); null if it is not one.</summary>
    public static DateTimeOffset? ParseDate(string text)
    {
        var match = DateText().Match(text);
        if (!match.Success) return null;
        var fraction = match.Groups["fraction"].Value;
        var offset = match.Groups["offset"].Value;
        if (offset != "Z" && !offset.Contains(':')) offset = offset[..3] + ":" + offset[3..];
        var normalized = match.Groups["time"].Value + (fraction.Length > 0 ? "." + fraction[..Math.Min(7, fraction.Length)] : "") + offset;
        return DateTimeOffset.TryParse(normalized, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    /// <summary>A path quoted like Go does (\", \\, \t, \n, \r, \xHH, \uHHHH, \UHHHHHHHH); null if it is not.</summary>
    public static string? Unquote(string quoted)
    {
        var text = new StringBuilder(quoted.Length);
        var bytes = new List<byte>();
        for (var i = 0; i < quoted.Length; i++)
        {
            var c = quoted[i];
            if (c != '\\')
            {
                FlushBytes(text, bytes);
                text.Append(c);
                continue;
            }
            if (++i >= quoted.Length) return null;
            var escape = quoted[i];
            if (escape == 'x')
            {
                if (Hex(quoted, i + 1, 2) is not { } b) return null;
                bytes.Add((byte)b);
                i += 2;
                continue;
            }
            FlushBytes(text, bytes);
            switch (escape)
            {
                case '"' or '\\' or '\'': text.Append(escape); break;
                case 't': text.Append('\t'); break;
                case 'n': text.Append('\n'); break;
                case 'r': text.Append('\r'); break;
                case 'a': text.Append('\a'); break;
                case 'b': text.Append('\b'); break;
                case 'f': text.Append('\f'); break;
                case 'v': text.Append('\v'); break;
                case 'u' or 'U':
                    var digits = escape == 'u' ? 4 : 8;
                    if (Hex(quoted, i + 1, digits) is not { } code || code > 0x10FFFF) return null;
                    text.Append(char.ConvertFromUtf32(code));
                    i += digits;
                    break;
                default: return null;
            }
        }
        FlushBytes(text, bytes);
        return text.ToString();
    }

    // Bytes written \xHH: UTF-8 (rclone writes a byte that is not valid UTF-8 alone like that).
    private static void FlushBytes(StringBuilder text, List<byte> bytes)
    {
        if (bytes.Count == 0) return;
        text.Append(Encoding.UTF8.GetString([.. bytes]));
        bytes.Clear();
    }

    private static int? Hex(string text, int start, int count) =>
        start + count <= text.Length && int.TryParse(text.AsSpan(start, count), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
            ? value : null;

    /// <summary>
    /// The comparison with the sides where each file changed since rclone bisync's listings (<see cref="CompareItem.Changed"/>):
    /// new there, deleted from there, another size or date (a folder: only whether it is there). A file changed on both
    /// sides and still different becomes a conflict (rclone keeps both versions). Unchanged without listings.
    /// </summary>
    public static List<CompareItem> Apply(IReadOnlyList<CompareItem> items, BisyncListings? listings)
    {
        if (listings is null) return [.. items];
        return [.. items.Select(item =>
        {
            var changed = (ChangedOn(item, listings.Left, left: true) ? ChangedSides.Left : ChangedSides.None)
                | (ChangedOn(item, listings.Right, left: false) ? ChangedSides.Right : ChangedSides.None);
            var conflict = changed == ChangedSides.Both && item.OnLeft && item.OnRight && item.State != CompareState.Equal;
            return item with { Changed = changed, State = conflict ? CompareState.Conflict : item.State };
        })];
    }

    private static bool ChangedOn(CompareItem item, IReadOnlyDictionary<string, BisyncListed> listing, bool left)
    {
        var present = left ? item.OnLeft : item.OnRight;
        var listed = listing.TryGetValue(item.Path.TrimEnd('/'), out var entry);
        if (!present || !listed) return present != listed;
        if (item.IsFolder) return false;
        var (size, date) = left ? (item.LeftSize, item.LeftDate) : (item.RightSize, item.RightDate);
        return size != entry!.Size || date is null || (date.Value.ToUniversalTime() - entry.ModTime.UtcDateTime).Duration() >= DateWindow;
    }
}
