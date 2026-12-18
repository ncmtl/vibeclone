using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli;

/// <summary>
/// The real rclone executable: found and checked by <see cref="RcloneDetector"/>, started as processes
/// (<see cref="IRcloneProcessRunner"/>, real by default: <see cref="RcloneProcess"/>). The comparison lists both sides
/// ("lsjson") and compares them (<see cref="RcloneComparison"/>); a run follows a plan (one rclone command per kind of
/// action, on the plan's files) or, without one, the job's own command (<see cref="RcloneCommandLine"/>); stopped,
/// rclone is killed (resumed later from the files left).
/// </summary>
public class RcloneCli : IRclone
{
    // The kinds of action of a plan, in the order they are run: the copies, then the deletions.
    private static readonly SyncAction[] PlanSteps =
        [SyncAction.CopyToRight, SyncAction.CopyToLeft, SyncAction.DeleteRight, SyncAction.DeleteLeft];

    // The folders of a plan (FileTransfer.Folder), after all its files: created on each side, then removed.
    private static readonly SyncAction[] FolderSteps = [SyncAction.CopyToRight, SyncAction.CopyToLeft, SyncAction.DeleteRight, SyncAction.DeleteLeft];

    private static readonly RunStats NoStats = new(0, 0, 0, null);

    private readonly RcloneDetector _detector;
    private readonly IRcloneProcessRunner _runner;
    private readonly Func<DateTime> _now;
    private readonly string _tempFolder;
    private readonly Lock _lock = new();
    // Executable of the last detection started, if it found rclone ready (null otherwise, or before any detection).
    private string? _executable;
    private int _detection;

    /// <param name="runner">Starts the rclone processes (default: real processes, <see cref="RcloneProcessRunner"/>).</param>
    /// <param name="now">Clock of the log lines written by the application (default: the real one).</param>
    /// <param name="tempFolder">Where the lists of files given to rclone are written (default: the system's temporary folder).</param>
    public RcloneCli(RcloneDetector detector, IRcloneProcessRunner? runner = null, Func<DateTime>? now = null, string? tempFolder = null)
    {
        _detector = detector;
        _runner = runner ?? RcloneProcessRunner.Instance;
        _now = now ?? (() => DateTime.Now);
        _tempFolder = tempFolder ?? Path.Combine(Path.GetTempPath(), "VibeClone");
    }

    public bool IsMock => false;
    public bool CanCompare => true;
    public bool CanRun => true;

    public string CommandLine(SyncRequest job) => RcloneCommandLine.Format(job);

    /// <summary>
    /// Looks for rclone and checks its version. The runs use the executable of the last detection started (a slower,
    /// older one finishing later does not replace it), once it has found rclone ready.
    /// </summary>
    public async Task<RcloneInfo> DetectAsync(string? configuredPath, CancellationToken cancellationToken = default)
    {
        int number;
        lock (_lock) number = ++_detection;
        var info = await _detector.DetectAsync(configuredPath, cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            if (number == _detection) _executable = info.IsReady ? info.Path : null;
        }
        return info;
    }

    private string? Executable
    {
        get { lock (_lock) return _executable; }
    }

    // ------------------------------------------------------------------ Comparison

    /// <summary>
    /// Asks both sides for their date precision and hashes ("backend features"), lists their files with the job's
    /// filters ("lsjson", with a hash both sides know in checksum mode), and compares them
    /// (<see cref="RcloneComparison"/>). A destination not found is empty (first backup); a source not found, or any
    /// other failure, throws <see cref="RcloneOperationException"/> with rclone's error.
    /// </summary>
    public async Task<IReadOnlyList<CompareItem>> CompareAsync(SyncRequest job, CancellationToken cancellationToken = default)
    {
        var executable = Executable ?? throw new RcloneOperationException(RcloneCliMessages.NotDetected);
        var items = await CompareSidesAsync(executable, job, cancellationToken).ConfigureAwait(false);
        // Bidirectional: what changed on each side since the last run of rclone bisync
        return job.Mode == SyncMode.Bisync ? RcloneBisyncListings.Apply(items, RcloneBisyncListings.Load(job)) : items;
    }

    /// <summary>The comparison of the two sides' listings, as they are (see <see cref="RcloneComparison"/>).</summary>
    private async Task<List<CompareItem>> CompareSidesAsync(string executable, SyncRequest job, CancellationToken cancellationToken)
    {
        var leftFeatures = FeaturesAsync(executable, job.Source, source: true, cancellationToken);
        var rightFeatures = FeaturesAsync(executable, job.Destination, source: false, cancellationToken);
        var (left, right) = (await leftFeatures.ConfigureAwait(false), await rightFeatures.ConfigureAwait(false));
        var hash = job.Compare == CompareMode.Checksum ? RcloneListing.CommonHash(left, right) : null;

        var leftFiles = ListAsync(executable, job, job.Source, hash, source: true, cancellationToken);
        var rightFiles = ListAsync(executable, job, job.Destination, hash, source: false, cancellationToken);
        return RcloneComparison.Compare(await leftFiles.ConfigureAwait(false), await rightFiles.ConfigureAwait(false), job.Compare, RcloneListing.ModifyWindow(left, right),
            folders: RcloneCommandLine.ListsFolders(job));
    }

    private async Task<RcloneFeatures> FeaturesAsync(string executable, string path, bool source, CancellationToken cancellationToken)
    {
        var arguments = RcloneCommandLine.FeaturesArguments(path);
        var result = await RunToEndAsync(executable, arguments, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0) throw new RcloneOperationException(RcloneCliMessages.CannotList(source, result.Error));
        return Parse(arguments, () => RcloneListing.ParseFeatures(result.Output));
    }

    private async Task<List<ListedFile>> ListAsync(string executable, SyncRequest job, string path, string? hash, bool source,
        CancellationToken cancellationToken)
    {
        var arguments = RcloneCommandLine.ListArguments(job, path, hash);
        var result = await RunToEndAsync(executable, arguments, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            // Nothing backed up yet: the destination folder does not exist
            if (!source && result.Errors.Any(l => l.Contains("directory not found", StringComparison.OrdinalIgnoreCase))) return [];
            throw new RcloneOperationException(RcloneCliMessages.CannotList(source, result.Error));
        }
        return Parse(arguments, () => RcloneListing.ParseLsJson(result.Output, hash));
    }

    private static T Parse<T>(IReadOnlyList<string> arguments, Func<T> parse)
    {
        try
        {
            return parse();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new RcloneOperationException(RcloneCliMessages.UnreadableOutput(RcloneCommandLine.Format(arguments.Take(2))));
        }
    }

    /// <summary>What a process wrote (standard output and error apart) and how it ended.</summary>
    private sealed record ProcessResult(int ExitCode, List<string> Output, List<string> Errors)
    {
        /// <summary>rclone's last error, otherwise the exit code.</summary>
        public string Error => RcloneCliMessages.LastError(Errors) ?? RcloneCliMessages.ExitCode(ExitCode);
    }

    /// <summary>Runs an rclone command to its end (killed when cancelled: <see cref="OperationCanceledException"/>).</summary>
    private async Task<ProcessResult> RunToEndAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var output = new List<string>();
        var errors = new List<string>();
        IRcloneProcess process;
        try
        {
            process = _runner.Start(executable, arguments, l => { lock (output) output.Add(l); }, l => { lock (errors) errors.Add(l); });
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new RcloneOperationException(RcloneCliMessages.StartFailed(ex.Message));
        }
        int exitCode;
        using (cancellationToken.Register(process.Kill)) exitCode = await process.Exited.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        lock (output) lock (errors) return new ProcessResult(exitCode, [.. output], [.. errors]);
    }

    // ------------------------------------------------------------------ Run

    /// <summary>
    /// Runs the job. With a plan: one rclone command per kind of action (<see cref="RcloneCommandLine.PlanArguments"/>:
    /// copies towards the destination, towards the source, then deletions), each on its files only, then "rmdirs" on the
    /// folders the deletions left empty (<see cref="RcloneCommandLine.RmdirsArguments"/>); the files rclone
    /// reports done ("Copied", "Deleted", "Moved") are reported in <see cref="RunProgress.Files"/>, so a stopped run can
    /// be resumed with the files left. Without a plan: the job's own command
    /// (<see cref="RcloneCommandLine.BuildArguments"/>). Each command starts its log with itself, then every line rclone
    /// writes, as it comes (its JSON log turned back into text lines, see <see cref="RcloneJsonLog"/>); its statistics
    /// (every second) give the bytes, speed, time left and files in flight, added up over the commands of a plan. A
    /// command that fails ends the run: failed, with its last error; stopping kills rclone.
    /// <para>
    /// Bidirectional: always "rclone bisync" (the plan is not used: rclone decides), with its listings in
    /// <see cref="SyncRequest.BisyncWorkDir"/>; "--resync" when it has none there yet (first run: both sides joined, the
    /// newer version wins, see <see cref="RcloneBisyncListings"/>). No file is reported: rclone does not say which way it
    /// copied a file.
    /// </para>
    /// </summary>
    public async Task<RunOutcome> RunAsync(SyncRequest job, IReadOnlyList<FileTransfer>? plan, IProgress<RunProgress> progress,
        CancellationToken cancellationToken = default)
    {
        var executable = Executable;
        if (executable is null) return new RunOutcome(RunOutcomeKind.Failed, Message: RcloneCliMessages.NotDetected);
        var reporter = new RunReporter(progress);

        if (job.Mode == SyncMode.Bisync)
        {
            var resync = job.BisyncWorkDir is not null && RcloneBisyncListings.Find(job.BisyncWorkDir) is null;
            if (resync) reporter.Log(RcloneLog.Line(_now(), RcloneLog.Notice, RcloneCliMessages.BisyncFirstRun), null);
            return await LaunchAsync(executable, RcloneCommandLine.BuildArguments(job, resync), null, reporter, cancellationToken).ConfigureAwait(false);
        }
        return await RunCommandsAsync(executable, job, plan, reporter, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The commands of the run (see <see cref="RunAsync"/>).</summary>
    private async Task<RunOutcome> RunCommandsAsync(string executable, SyncRequest job, IReadOnlyList<FileTransfer>? plan,
        RunReporter reporter, CancellationToken cancellationToken)
    {
        if (plan is null) return await LaunchAsync(executable, RcloneCommandLine.BuildArguments(job), null, reporter, cancellationToken).ConfigureAwait(false);

        var steps = PlanSteps
            .Select(action => (Action: action, Paths: plan.Where(t => !t.IsFolder && t.Action == action).Select(t => t.Path).Distinct().ToList()))
            .Where(step => step.Paths.Count > 0)
            .ToList();
        var folderSteps = FolderSteps
            .Select(side => (Side: side, Folders: plan.Where(t => t.IsFolder && t.Action == side).Select(t => t.Path).Distinct().ToList()))
            .Where(step => step.Folders.Count > 0)
            .ToList();
        if (steps.Count == 0 && folderSteps.Count == 0)
        {
            reporter.Log(RcloneLog.Line(_now(), RcloneLog.Notice, "There was nothing to transfer"), null);
            return new RunOutcome(RunOutcomeKind.Completed);
        }
        foreach (var (action, paths) in steps)
        {
            var filesFrom = WriteFileList(paths);
            RunOutcome outcome;
            try
            {
                var pending = new HashSet<string>(paths, StringComparer.Ordinal);
                outcome = await LaunchAsync(executable, RcloneCommandLine.PlanArguments(job, action, filesFrom),
                    path =>
                    {
                        lock (pending) return pending.Remove(path) ? new FileTransfer(path, action) : null;
                    },
                    reporter, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                TryDelete(filesFrom);
            }
            if (outcome.Kind != RunOutcomeKind.Completed) return outcome;
        }
        // Then the folders, once all the files are done: the empty ones created, the empty or emptied ones removed
        foreach (var (side, folders) in folderSteps)
        {
            var creates = side is SyncAction.CopyToRight or SyncAction.CopyToLeft;
            var filterFrom = WriteFileList(creates ? RcloneCommandLine.FolderCreateRules(folders) : RcloneCommandLine.FolderFilterRules(folders));
            RunOutcome outcome;
            try
            {
                var arguments = creates ? RcloneCommandLine.MkdirArguments(job, side, filterFrom) : RcloneCommandLine.RmdirsArguments(job, side, filterFrom);
                // rclone names a folder without its final "/"
                var pending = new HashSet<string>(folders, StringComparer.Ordinal);
                outcome = await LaunchAsync(executable, arguments,
                    path =>
                    {
                        lock (pending) return pending.Remove(path + "/") ? FileTransfer.Folder(path, side) : null;
                    },
                    reporter, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                TryDelete(filterFrom);
            }
            if (outcome.Kind != RunOutcomeKind.Completed) return outcome;
        }
        return new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0);
    }

    /// <summary>
    /// One rclone command, to its end. <paramref name="processed"/> turns a file rclone reports done into the transfer
    /// to report (null: not one of this command's files).
    /// </summary>
    private async Task<RunOutcome> LaunchAsync(string executable, List<string> arguments, Func<string, FileTransfer?>? processed,
        RunReporter reporter, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return new RunOutcome(RunOutcomeKind.Cancelled);
        reporter.Log(RcloneLog.Line(_now(), RcloneLog.Notice, RcloneCommandLine.Format(arguments)), null);

        string? lastError = null;
        void OnLine(string output)
        {
            var entry = RcloneJsonLog.Parse(output);
            if (entry?.Stats is { } stats)
            {
                reporter.Stats(stats);
                return;
            }
            var line = entry is null ? output : RcloneJsonLog.Text(entry);
            if (RcloneCliMessages.ErrorMessage(line) is { } error) lastError = error;
            var file = processed is not null && RcloneCliMessages.ProcessedFile(line) is { } path ? processed(path) : null;
            reporter.Log(line, file);
        }

        IRcloneProcess process;
        try
        {
            process = _runner.Start(executable, arguments, OnLine, OnLine);
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new RunOutcome(RunOutcomeKind.Failed, Message: RcloneCliMessages.StartFailed(ex.Message));
        }

        int exitCode;
        using (cancellationToken.Register(process.Kill)) exitCode = await process.Exited.ConfigureAwait(false);
        reporter.EndCommand();
        if (cancellationToken.IsCancellationRequested) return new RunOutcome(RunOutcomeKind.Cancelled);
        return exitCode == 0
            ? new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0)
            : new RunOutcome(RunOutcomeKind.Failed, Message: lastError ?? RcloneCliMessages.ExitCode(exitCode), ExitCode: exitCode);
    }

    /// <summary>
    /// Reports the progress of a run, in order (rclone writes on two streams at once): log lines with the files done,
    /// and the statistics of its commands added up, each command's counted from the bytes of those before it. Every
    /// report carries the latest statistics and files in flight (a log line does not reset them).
    /// </summary>
    private sealed class RunReporter(IProgress<RunProgress> progress)
    {
        private readonly Lock _lock = new();
        // Bytes transferred by the commands already ended, and the latest statistics of the current one.
        private long _doneBefore;
        private RunStats _command = NoStats;
        private RunStats _reported = NoStats;
        // Files in flight at the latest statistics, less those reported done since (the preview shows their bars
        // until the next statistics).
        private IReadOnlyList<FileProgress> _transferring = [];

        public void Log(string line, FileTransfer? file)
        {
            lock (_lock)
            {
                if (file is not null) _transferring = _transferring.Where(t => t.Path != file.Path).ToList();
                progress.Report(new RunProgress(_reported, [line]) { Files = file is null ? [] : [file], Transferring = _transferring });
            }
        }

        public void Stats(RcloneStats stats)
        {
            lock (_lock)
            {
                _command = stats.Totals;
                _reported = new RunStats(_doneBefore + _command.BytesDone, _doneBefore + _command.BytesTotal,
                    _command.BytesPerSecond, _command.Eta);
                _transferring = stats.Transferring;
                progress.Report(new RunProgress(_reported, []) { Transferring = _transferring });
            }
        }

        /// <summary>The current command ended: the next one counts from its bytes.</summary>
        public void EndCommand()
        {
            lock (_lock)
            {
                _doneBefore += _command.BytesDone;
                _command = NoStats;
                _transferring = [];
            }
        }
    }


    /// <summary>Writes lines (paths for "--files-from-raw", rules for "--filter-from"; UTF-8 without BOM) in a new file; returns its path.</summary>
    private string WriteFileList(IEnumerable<string> paths)
    {
        Directory.CreateDirectory(_tempFolder);
        var file = Path.Combine(_tempFolder, $"files-{Guid.NewGuid():N}.txt");
        File.WriteAllLines(file, paths, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return file;
    }

    private static void TryDelete(string file)
    {
        try { File.Delete(file); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
