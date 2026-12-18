using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VibeClone.Rclone;
using VibeClone.Rclone.Mock.Localization;

namespace VibeClone.Rclone.Mock;

/// <summary>
/// Simulated rclone (VIBECLONE_RCLONE=mock): always found, the preview gets fake data (<see cref="RcloneMockData"/>)
/// and a run processes the files of that comparison with the default actions of the job's mode
/// (<see cref="SyncActions.Plan"/>), at a random pace over a few seconds, with log lines like rclone's. Nothing is
/// read or copied, but the simulation remembers what its runs did: the next preview of the same source and
/// destination shows those files identical (or gone, once deleted), as rclone would find them.
/// The clock, the waiting, the random source and the data are passed in so tests can drive it.
/// </summary>
public class RcloneMock : IRclone
{
    /// <summary>Version reported by the simulation.</summary>
    public static readonly Version Version = new(1, 68, 2);

    /// <summary>Time between two progress reports.</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(200);

    /// <summary>Wait of a simulated comparison.</summary>
    public static readonly TimeSpan CompareDelay = TimeSpan.FromMilliseconds(300);

    // Progress per tick: random between 0 and this (in percent of the bytes), so a run takes about 16 s.
    private const double MaxStepPercent = 2.5;

    private readonly Func<DateTime> _now;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Random _random;
    private readonly Func<DateTime, IReadOnlyList<CompareItem>> _data;
    // Per source and destination: the last action the runs did on each file (path → action).
    private readonly Dictionary<(string Source, string Destination), Dictionary<string, SyncAction>> _applied = new();

    /// <summary>Simulation used by the application: real clock and waits, <see cref="RcloneMockData.ForPreview"/> data.</summary>
    public RcloneMock() : this(() => DateTime.Now, Task.Delay, new Random())
    {
    }

    /// <param name="data">Files of every simulated source and destination, by the current time (default: <see cref="RcloneMockData.ForPreview"/>).</param>
    public RcloneMock(Func<DateTime> now, Func<TimeSpan, CancellationToken, Task> delay, Random random,
        Func<DateTime, IReadOnlyList<CompareItem>>? data = null)
    {
        _now = now;
        _delay = delay;
        _random = random;
        _data = data ?? RcloneMockData.ForPreview;
    }

    public bool IsMock => true;
    public bool CanCompare => true;
    public bool CanRun => true;

    /// <summary>Comment ending the simulated command line, in the interface language.</summary>
    public static string CommandLineNote => Strings.CommandLineNote;

    /// <summary>
    /// A look-alike of the job's rclone command (subcommand, source, destination), ended by <see cref="CommandLineNote"/>:
    /// the simulation starts none.
    /// </summary>
    public string CommandLine(SyncRequest job) =>
        $"rclone {SyncModes.Subcommand(job.Mode)} {Quote(job.Source)} {Quote(job.Destination)}  {CommandLineNote}";

    private static string Quote(string s) => s.Contains(' ') ? $"\"{s}\"" : s;

    public Task<RcloneInfo> DetectAsync(string? configuredPath, CancellationToken cancellationToken = default) =>
        Task.FromResult(new RcloneInfo(RcloneState.Ready, Version: Version));

    public async Task<IReadOnlyList<CompareItem>> CompareAsync(SyncRequest job, CancellationToken cancellationToken = default)
    {
        await _delay(CompareDelay, cancellationToken);
        return Current(job);
    }

    public async Task<RunOutcome> RunAsync(SyncRequest job, IReadOnlyList<FileTransfer>? plan, IProgress<RunProgress> progress,
        CancellationToken cancellationToken = default)
    {
        var items = Current(job).ToDictionary(i => i.Path);
        // The files fixed before the run if given (only those that still exist), otherwise the mode's default actions.
        // Folders: those of the comparison (an empty folder created or removed); the folders emptied by deletions are
        // left out, the simulation only knows the folders it lists, the others go with their last file.
        var transfers = plan is null
            ? SyncActions.Plan(items.Values, job.Mode).Where(t => items.ContainsKey(t.Path)).ToList()
            : SyncActions.ToProcess(plan.Where(t => items.ContainsKey(t.Path)));
        var total = transfers.Sum(t => SyncActions.Bytes(items[t.Path], t.Action));

        var start = new List<string> { Log(RcloneLog.Notice, "simulated run (VIBECLONE_RCLONE=mock): no file is read or copied") };
        if (plan is not null) start.Add(Log(RcloneLog.Notice, $"following the comparison made before the run: {transfers.Count} file(s) to process"));
        if (transfers.Count == 0) start.Add(Log(RcloneLog.Notice, "There was nothing to transfer"));
        progress.Report(new RunProgress(new RunStats(0, total, 0, transfers.Count == 0 ? TimeSpan.Zero : null), start));

        var applied = Applied(job);
        double percent = 0;
        long done = 0, processed = 0;
        var next = 0;
        while (next < transfers.Count)
        {
            try
            {
                await _delay(Tick, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return new RunOutcome(RunOutcomeKind.Cancelled);
            }

            percent = Math.Min(100, percent + _random.NextDouble() * MaxStepPercent);
            var reached = percent >= 100 ? total : (long)(total * percent / 100);

            // The files whose bytes are all sent by now are done; a deletion (no bytes) as soon as the files before it are.
            var files = new List<FileTransfer>();
            var lines = new List<string>();
            while (next < transfers.Count && processed + SyncActions.Bytes(items[transfers[next].Path], transfers[next].Action) <= reached)
            {
                var transfer = transfers[next++];
                var item = items[transfer.Path];
                processed += SyncActions.Bytes(item, transfer.Action);
                applied[transfer.Path] = transfer.Action;
                files.Add(transfer);
                // rclone names a folder without its final "/"
                lines.Add(Log(RcloneLog.Info, $"{transfer.Path.TrimEnd('/')}: {SyncActions.LogMessage(item, transfer.Action)}"));
            }

            // The next file, partly sent: in flight (one file at a time in the simulation)
            var transferring = new List<FileProgress>();
            if (next < transfers.Count && SyncActions.Bytes(items[transfers[next].Path], transfers[next].Action) is > 0 and var size
                && reached > processed)
                transferring.Add(new FileProgress(transfers[next].Path, reached - processed, size));

            var speed = (reached - done) / Tick.TotalSeconds;
            done = reached;
            // Time left at the simulated average pace (half the largest step per tick).
            var eta = TimeSpan.FromTicks((long)(Tick.Ticks * (100 - percent) / (MaxStepPercent / 2)));
            progress.Report(new RunProgress(new RunStats(done, total, speed, eta), lines) { Files = files, Transferring = transferring });
        }
        return new RunOutcome(RunOutcomeKind.Completed, ExitCode: 0); // as rclone would
    }

    /// <summary>The job's comparison now: the data, with what the earlier runs of the same source and destination did.</summary>
    private List<CompareItem> Current(SyncRequest job)
    {
        var items = _data(_now());
        if (!_applied.TryGetValue((job.Source, job.Destination), out var applied)) return [.. items];
        return [.. items.Select(i => applied.TryGetValue(i.Path, out var action) ? SyncActions.After(i, action) : i).OfType<CompareItem>()];
    }

    private Dictionary<string, SyncAction> Applied(SyncRequest job)
    {
        var key = (job.Source, job.Destination);
        if (!_applied.TryGetValue(key, out var applied)) _applied[key] = applied = new();
        return applied;
    }

    private string Log(string level, string message) => RcloneLog.Line(_now(), level, message);
}
