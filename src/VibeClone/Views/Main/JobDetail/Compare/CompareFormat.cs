using System;
using System.Globalization;
using System.Text.RegularExpressions;
using VibeClone.Localization;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>Texts of the preview grid cells: sizes, dates, full paths.</summary>
public static partial class CompareFormat
{
    /// <summary>Dates closer than this are shown relative to now ("il y a 2 j").</summary>
    public static readonly TimeSpan RelativeDateLimit = TimeSpan.FromDays(7);

    /// <summary>Note above a bidirectional preview (read-only), once rclone bisync has run: see <see cref="ReadOnlyNote"/>.</summary>
    public static string BisyncNote => Strings.Preview_TwoWayNote;

    /// <summary>Note above a bidirectional preview before rclone bisync's first run (no listings yet).</summary>
    public static string BisyncFirstRunNote => Strings.Preview_TwoWayFirstRunNote;

    /// <summary>Note above a read-only (bidirectional) preview: first run or not.</summary>
    public static string ReadOnlyNote(bool hasBisyncListings) => hasBisyncListings ? BisyncNote : BisyncFirstRunNote;

    /// <summary>
    /// Shown while rclone compares the source and the destination, with the time elapsed once there is a whole
    /// second ("… (12 s)", "… (2 min 05 s)").
    /// </summary>
    public static string Comparing(TimeSpan elapsed)
    {
        var text = Strings.Preview_Comparing;
        var seconds = (long)elapsed.TotalSeconds;
        if (seconds < 1) return text;
        return seconds < 60 ? $"{text} ({seconds} s)" : $"{text} ({seconds / 60} min {seconds % 60:00} s)";
    }

    /// <summary>Size column of a folder that is there without any file.</summary>
    public static string EmptyFolder => Strings.Preview_EmptyFolder;

    public static string Size(long bytes) => bytes switch
    {
        >= 1_000_000_000 => SizeText(Strings.Size_Gigabytes, bytes / 1e9),
        >= 1_000_000 => SizeText(Strings.Size_Megabytes, bytes / 1e6),
        >= 1_000 => SizeText(Strings.Size_Kilobytes, bytes / 1e3),
        _ => SizeText(Strings.Size_Bytes, bytes),
    };

    // The decimal separator of the interface's language: "1,4 Go", "1.4 GB"
    private static string SizeText(string format, double value) => string.Format(CultureInfo.CurrentUICulture, format, value);

    /// <summary>
    /// Date of the grid: relative for recent dates ("just now", "12 min ago", "3 h ago", "2 d ago"),
    /// short otherwise ("03/12/26 21:55", "2026-12-03 21:55"). A date in the future (clocks out of step) is shown short.
    /// </summary>
    public static string ShortDate(DateTime date, DateTime now)
    {
        var age = now - date;
        if (age < TimeSpan.Zero || age >= RelativeDateLimit) return Format(date, Strings.Date_Short);
        if (age < TimeSpan.FromMinutes(1)) return Strings.Ago_Now;
        if (age < TimeSpan.FromHours(1)) return string.Format(Strings.Ago_Minutes, (int)age.TotalMinutes);
        if (age < TimeSpan.FromDays(1)) return string.Format(Strings.Ago_Hours, (int)age.TotalHours);
        return string.Format(Strings.Ago_Days, (int)age.TotalDays);
    }

    /// <summary>Full date, for the tooltip ("03/12/2026 21:55:12", "2026-12-03 21:55:12").</summary>
    public static string FullDate(DateTime date) => Format(date, Strings.Date_Full);

    /// <summary>
    /// A date in the interface language's format (<c>Strings.Date_*</c>). Invariant culture: "/" and ":" are then
    /// literal, not the machine's separators ("03-12" in fr-CA), and month names stay English.
    /// </summary>
    public static string Format(DateTime date, string format) => date.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>
    /// Full path of an entry: the job's source or destination <paramref name="root"/> followed by the entry's
    /// path below it (folders separated by "/"). Local and network paths use "\", rclone remotes "/".
    /// </summary>
    public static string FullPath(string root, string relativePath)
    {
        root = root.Trim();
        var separator = IsWindowsPath(root) ? '\\' : '/';
        // Windows also accepts "D:/Backup": show one kind of separator only.
        if (separator == '\\') root = root.Replace('/', '\\');
        var relative = relativePath.Replace('/', separator).Replace('\\', separator);
        if (root.Length == 0) return relative;
        // "nas:" is the remote's root: "nas:photos", not "nas:/photos" (which is another folder for rclone).
        if (root.EndsWith(':') && !IsWindowsPath(root)) return root + relative;
        return root.TrimEnd('\\', '/') + separator + relative;
    }

    /// <summary>Drive path ("C:\…", "C:") or network path ("\\nas\…"), as opposed to an rclone remote ("nas:…").</summary>
    private static bool IsWindowsPath(string path) => DrivePathRegex().IsMatch(path) || path.StartsWith(@"\\");

    [GeneratedRegex(@"^[A-Za-z]:(\\|/|$)")]
    private static partial Regex DrivePathRegex();
}
