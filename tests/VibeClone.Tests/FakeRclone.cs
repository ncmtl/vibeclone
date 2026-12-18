using VibeClone.Rclone;
using VibeClone.Rclone.Mock;

namespace VibeClone.Tests;

/// <summary>
/// rclone for the UI tests: detection result, comparison and capabilities chosen by the test; each run waits until
/// the test reports progress and ends it (<see cref="FakeRun"/>), or until it is stopped (cancelled outcome).
/// </summary>
public sealed class FakeRclone : IRclone
{
    public bool IsMock { get; init; }
    public bool CanCompare { get; init; } = true;
    public bool CanRun { get; init; } = true;

    public RcloneInfo Info { get; init; } = new(RcloneState.Ready, @"C:\app\rclone.exe", Version: new Version(1, 68, 2));

    public IReadOnlyList<CompareItem> Items { get; init; } = RcloneMockData.Small(DateTime.Now);

    /// <summary>Jobs compared, in order.</summary>
    public List<SyncRequest> Compared { get; } = new();

    /// <summary>Runs started, in order.</summary>
    public List<FakeRun> Runs { get; } = new();

    /// <summary>Command line given for a job (default: "fake-rclone &lt;source&gt; &lt;destination&gt;").</summary>
    public Func<SyncRequest, string> Command { get; init; } = job => $"fake-rclone {job.Source} {job.Destination}";

    public string CommandLine(SyncRequest job) => Command(job);

    public Task<RcloneInfo> DetectAsync(string? configuredPath, CancellationToken cancellationToken = default) => Task.FromResult(Info);

    /// <summary>When set, the comparisons fail with this message (<see cref="RcloneOperationException"/>).</summary>
    public string? CompareError { get; set; }

    /// <summary>When set, the comparisons wait until it is completed (or until they are cancelled).</summary>
    public TaskCompletionSource? CompareHold { get; set; }

    public async Task<IReadOnlyList<CompareItem>> CompareAsync(SyncRequest job, CancellationToken cancellationToken = default)
    {
        Compared.Add(job);
        if (CompareHold is { } hold) await hold.Task.WaitAsync(cancellationToken);
        if (CompareError is { } error) throw new RcloneOperationException(error);
        return Items;
    }

    /// <summary>
    /// When set, the runs do not wait: each one calls it (it may report progress) and returns its outcome at once,
    /// before the reports are handled (like a run with nothing to do).
    /// </summary>
    public Func<IProgress<RunProgress>, RunOutcome>? Immediate { get; init; }

    public Task<RunOutcome> RunAsync(SyncRequest job, IReadOnlyList<FileTransfer>? plan, IProgress<RunProgress> progress,
        CancellationToken cancellationToken = default)
    {
        if (Immediate is { } immediate) return Task.FromResult(immediate(progress));
        var run = new FakeRun(job, plan, progress);
        cancellationToken.Register(() => run.End(new RunOutcome(RunOutcomeKind.Cancelled)));
        Runs.Add(run);
        return run.Outcome;
    }
}

/// <summary>A run of <see cref="FakeRclone"/>: the test reports its progress and ends it.</summary>
public sealed class FakeRun(SyncRequest job, IReadOnlyList<FileTransfer>? plan, IProgress<RunProgress> progress)
{
    private readonly TaskCompletionSource<RunOutcome> _end = new();

    public SyncRequest Job { get; } = job;

    /// <summary>Plan given by the view (the preview's choices, or the comparison made before the run), null if none.</summary>
    public IReadOnlyList<FileTransfer>? Plan { get; } = plan;

    public Task<RunOutcome> Outcome => _end.Task;

    public void Report(long bytesDone, long bytesTotal, params string[] logLines) =>
        progress.Report(new RunProgress(new RunStats(bytesDone, bytesTotal, 10_000_000, TimeSpan.FromSeconds(90)), logLines));

    /// <summary>Reports files processed (copied or deleted), with no log line.</summary>
    public void Transfer(params FileTransfer[] files) =>
        progress.Report(new RunProgress(new RunStats(0, 1, 0, null), []) { Files = files });

    public void End(RunOutcome outcome) => _end.TrySetResult(outcome);
}
