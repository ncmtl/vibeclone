using System;
using System.Collections.Generic;
using System.Linq;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli;

/// <summary>Translates a job definition into rclone arguments.</summary>
public static class RcloneCommandLine
{
    /// <summary>
    /// How a run reports what it does: one log line per file copied or deleted (-v), as JSON, with the statistics
    /// every second (bytes, speed, time left, files in flight), read by <see cref="RcloneJsonLog"/>. ("--progress"
    /// would draw a terminal display, unreadable once redirected.)
    /// </summary>
    public static readonly IReadOnlyList<string> LogArguments = ["-v", "--use-json-log", "--stats", "1s"];

    /// <summary>
    /// How far apart two dates of a file may be and still count as the same, at least (rclone takes the coarser of this
    /// and both sides' precision): copies made by other tools often lose or gain the fraction of a second (GoodSync,
    /// zip archives, FAT drives), which would otherwise make identical files look modified.
    /// </summary>
    public static readonly TimeSpan DateTolerance = TimeSpan.FromSeconds(1);

    /// <summary>"--modify-window" for <see cref="DateTolerance"/>, when the job compares dates (size and date).</summary>
    private static IEnumerable<string> DateToleranceArguments(SyncRequest job) =>
        job.Compare == CompareMode.SizeAndDate ? ["--modify-window", $"{DateTolerance.TotalSeconds}s"] : [];

    /// <summary>
    /// Arguments to pass to rclone (without "rclone" itself), one per item, unquoted. <paramref name="resync"/>: the
    /// first "rclone bisync" of a pair of paths, which joins both sides (the newer version of a file wins).
    /// </summary>
    public static List<string> BuildArguments(SyncRequest job, bool resync = false)
    {
        var args = new List<string> { SyncModes.Subcommand(job.Mode), job.Source, job.Destination };
        args.AddRange(LogArguments);
        // Mirror: delete the extra files as the run goes (rclone's default waits until all transfers are done)
        if (job.Mode == SyncMode.Sync) args.Add("--delete-during");
        if (job.Mode == SyncMode.Bisync)
        {
            // A run stopped midway (stop, crash) is taken up by the next one, without a full --resync; empty folders
            // created and deleted like files; its listings where the application keeps them; no color codes in its log
            args.AddRange(["--recover", "--resilient", "--create-empty-src-dirs"]);
            if (job.BisyncWorkDir is { } workDir) args.AddRange(["--workdir", workDir]);
            if (resync) args.AddRange(["--resync", "--resync-mode", "newer"]);
            args.AddRange(["--color", "NEVER"]);
        }
        if (job.Compare == CompareMode.Checksum) args.Add("--checksum");
        if (job.Compare == CompareMode.SizeOnly) args.Add("--size-only");
        args.AddRange(DateToleranceArguments(job));
        if (job.Deletion == DeletionMode.MoveToBackupDir && job.BackupDir.Length > 0)
            args.AddRange(["--backup-dir", job.BackupDir]);
        args.AddRange(["--transfers", job.Transfers.ToString()]);
        if (job.BwLimit.Length > 0) args.AddRange(["--bwlimit", job.BwLimit]);
        args.AddRange(FilterArguments(job));
        return args;
    }

    /// <summary>"System files": Windows thumbnails and folder settings, macOS folder settings, the recycle bin and the system folder of a drive.</summary>
    public static readonly IReadOnlyList<string> SystemRules =
        ["[Tt]humbs.db", "[Ee]hthumbs.db", "[Dd]esktop.ini", ".DS_Store", "$RECYCLE.BIN/**", "System Volume Information/**"];

    /// <summary>"Fichiers temporaires": temporary files and the lock files of open Office documents.</summary>
    public static readonly IReadOnlyList<string> TempRules = ["*.tmp", "*.TMP", "~$*"];

    /// <summary>"Dossiers de dev": dependencies, build output and git history, at any depth.</summary>
    public static readonly IReadOnlyList<string> DevRules = ["node_modules/**", "bin/**", "obj/**", ".git/**"];

    /// <summary>
    /// The job's filters, as rclone "--filter" rules in the order rclone applies them (the first rule a path matches
    /// decides): the exclusions first, those of the "Exclure aussi" boxes then the job's own, so an exclusion always
    /// wins over an inclusion (with "**" in the inclusions, nothing would be excluded otherwise); then the inclusions,
    /// followed by "- **" when there are any (only what they match is kept). Empty lines left out.
    /// </summary>
    public static List<string> FilterArguments(SyncRequest job)
    {
        var excluded = new List<string>();
        if (job.ExcludeSystem) excluded.AddRange(SystemRules);
        if (job.ExcludeTemp) excluded.AddRange(TempRules);
        if (job.ExcludeDev) excluded.AddRange(DevRules);
        excluded.AddRange(Rules(job.Exclude));
        var included = Rules(job.Include).ToList();

        var args = new List<string>();
        foreach (var rule in excluded) args.AddRange(["--filter", "- " + rule]);
        foreach (var rule in included) args.AddRange(["--filter", "+ " + rule]);
        if (included.Count > 0) args.AddRange(["--filter", "- **"]);
        return args;
    }

    /// <summary>
    /// Whether a listing with the job's filters tells which folders exist: true without inclusions (or with "**" only),
    /// where rclone lists every folder not excluded. With inclusions ("*.jpg" then "- **") it lists every folder, even
    /// those holding no included file: they are not part of the backup, the folders are then known from their files only.
    /// </summary>
    public static bool ListsFolders(SyncRequest job) => Rules(job.Include).All(rule => rule == "**");

    private static IEnumerable<string> Rules(IEnumerable<string> rules) =>
        rules.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim());

    /// <summary>"rclone backend features": the date precision and hashes of a remote or local path.</summary>
    public static List<string> FeaturesArguments(string path) => ["backend", "features", path];

    /// <summary>
    /// "rclone lsjson": the files and folders below <paramref name="path"/> (recursively), with the job's filters, and
    /// the files' <paramref name="hashType"/> hash when given.
    /// </summary>
    public static List<string> ListArguments(SyncRequest job, string path, string? hashType)
    {
        var args = new List<string> { "lsjson", path, "-R" };
        args.AddRange(FilterArguments(job));
        if (hashType is not null) args.AddRange(["--hash", "--hash-type", hashType]);
        return args;
    }

    /// <summary>
    /// The rclone command doing one kind of action of a plan, on the files listed in <paramref name="filesFrom"/> (one
    /// path per line): copy towards the destination (or the source), delete on the destination (moved to the backup
    /// folder when the job keeps the deleted files there) or on the source.
    /// </summary>
    public static List<string> PlanArguments(SyncRequest job, SyncAction action, string filesFrom)
    {
        var backup = job.Deletion == DeletionMode.MoveToBackupDir && job.BackupDir.Length > 0;
        List<string> args = action switch
        {
            SyncAction.CopyToRight => ["copy", job.Source, job.Destination],
            SyncAction.CopyToLeft => ["copy", job.Destination, job.Source],
            SyncAction.DeleteRight when backup => ["move", job.Destination, job.BackupDir],
            SyncAction.DeleteRight => ["delete", job.Destination],
            SyncAction.DeleteLeft => ["delete", job.Source],
            _ => throw new ArgumentException($"Nothing to run for {action}.", nameof(action)),
        };
        args.AddRange(["--files-from-raw", filesFrom]);
        args.AddRange(LogArguments);
        if (action is SyncAction.CopyToRight or SyncAction.CopyToLeft)
        {
            if (job.Compare == CompareMode.Checksum) args.Add("--checksum");
            if (job.Compare == CompareMode.SizeOnly) args.Add("--size-only");
            args.AddRange(DateToleranceArguments(job));
            // Replaced files kept like the deleted ones (destination side only)
            if (backup && action == SyncAction.CopyToRight) args.AddRange(["--backup-dir", job.BackupDir]);
            args.AddRange(["--transfers", job.Transfers.ToString()]);
            if (job.BwLimit.Length > 0) args.AddRange(["--bwlimit", job.BwLimit]);
        }
        return args;
    }

    /// <summary>
    /// The rclone command removing the folders a plan's deletions left empty (<see cref="FileTransfer.Folder"/>) from
    /// the destination (<see cref="SyncAction.DeleteRight"/>) or the source: "rmdirs" on that side, limited by the
    /// rules of <paramref name="filterFrom"/> (<see cref="FolderFilterRules"/>). rmdirs never removes a folder that
    /// still holds a file: a file the comparison did not see (excluded by the job's filters) keeps its folder.
    /// </summary>
    public static List<string> RmdirsArguments(SyncRequest job, SyncAction side, string filterFrom)
    {
        var root = side switch
        {
            SyncAction.DeleteRight => job.Destination,
            SyncAction.DeleteLeft => job.Source,
            _ => throw new ArgumentException($"No side to remove folders from for {side}.", nameof(side)),
        };
        List<string> args = ["rmdirs", root, "--leave-root", "--filter-from", filterFrom];
        args.AddRange(LogArguments);
        return args;
    }

    /// <summary>
    /// The filter rules for <see cref="RmdirsArguments"/>: each folder with what is in it ("+ /Photos/2020/**": rmdirs
    /// only removes a folder matched this way, not by "/Photos/2020/"), then everything else excluded. The characters
    /// rclone reads as patterns are escaped.
    /// </summary>
    public static List<string> FolderFilterRules(IEnumerable<string> folders) =>
        [.. folders.Select(folder => $"+ /{EscapeGlob(folder.Trim('/'))}/**"), "- **"];

    /// <summary>
    /// The rclone command creating the empty folders of a plan (<see cref="FileTransfer.Folder"/> with a copy) on the
    /// destination (<see cref="SyncAction.CopyToRight"/>) or the source: "copy" from the other side with
    /// "--create-empty-src-dirs", limited to those folders by the rules of <paramref name="filterFrom"/>
    /// (<see cref="FolderCreateRules"/>): no file is copied.
    /// </summary>
    public static List<string> MkdirArguments(SyncRequest job, SyncAction side, string filterFrom)
    {
        List<string> args = side switch
        {
            SyncAction.CopyToRight => ["copy", job.Source, job.Destination],
            SyncAction.CopyToLeft => ["copy", job.Destination, job.Source],
            _ => throw new ArgumentException($"No side to create folders on for {side}.", nameof(side)),
        };
        args.AddRange(["--create-empty-src-dirs", "--filter-from", filterFrom]);
        args.AddRange(LogArguments);
        return args;
    }

    /// <summary>
    /// The filter rules for <see cref="MkdirArguments"/>: each folder and the folders it is in, as folders only
    /// ("+ /Photos/", "+ /Photos/2020/": rclone goes down into them and creates them), then everything else, files
    /// included, excluded. The characters rclone reads as patterns are escaped.
    /// </summary>
    public static List<string> FolderCreateRules(IEnumerable<string> folders)
    {
        var paths = new List<string>();
        foreach (var folder in folders)
        {
            var names = folder.Trim('/').Split('/');
            for (var count = 1; count <= names.Length; count++)
            {
                var path = string.Join("/", names[..count]);
                if (!paths.Contains(path)) paths.Add(path);
            }
        }
        return [.. paths.Select(path => $"+ /{EscapeGlob(path)}/"), "- **"];
    }

    // rclone's filter patterns: \ * ? [ ] { } are special, a backslash makes them plain.
    private static string EscapeGlob(string path) => ExcludePattern.EscapeGlob(path);

    /// <summary>Command line to show or copy (arguments with spaces are quoted). Not meant to be executed through a shell.</summary>
    public static string Format(SyncRequest job) => Format(BuildArguments(job));

    /// <summary>Command line of these arguments, to show (arguments with spaces are quoted).</summary>
    public static string Format(IEnumerable<string> arguments) => string.Join(" ", new[] { "rclone" }.Concat(arguments).Select(Quote));

    private static string Quote(string s) => s.Contains(' ') ? $"\"{s}\"" : s;
}
