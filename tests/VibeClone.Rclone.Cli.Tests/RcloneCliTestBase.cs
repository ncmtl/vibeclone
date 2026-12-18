using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

/// <summary>
/// Shared setup of the RcloneCli tests. No process is started: everything goes to a fake launcher
/// (FakeRcloneProcessRunner), "rclone version" is answered by a fake. The detector only needs the executables to
/// exist: empty files in a temporary folder, which also receives the lists of files given to rclone.
/// </summary>
public abstract class RcloneCliTestBase : IDisposable
{
    protected static readonly DateTime Now = new(2026, 12, 10, 14, 5, 30);
    protected static readonly SyncRequest Job = new() { Source = @"C:\Docs", Destination = "nas:docs", Mode = SyncMode.Sync };

    protected readonly string _folder = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));
    protected readonly FakeRcloneProcessRunner _runner = new();
    // "rclone version" by executable path; any other path answers a recent version at once.
    protected readonly Dictionary<string, Task<ProcessOutput>> _versions = new();

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    protected RcloneCliTestBase() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Where the rclone under test writes its lists of files.</summary>
    protected string ListsFolder => Path.Combine(_folder, "lists");

    protected RcloneCli Rclone() => new(
        new RcloneDetector((path, _) => _versions.GetValueOrDefault(path, Task.FromResult(new ProcessOutput(0, "rclone v1.70.0"))),
            () => _folder),
        _runner,
        () => Now,
        ListsFolder);

    /// <summary>An (empty) executable file in the temporary folder: enough for the detector.</summary>
    protected string Executable(string name = "rclone.exe")
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, "");
        return path;
    }

    /// <summary>Collects the reports as they come.</summary>
    protected sealed class Reports : IProgress<RunProgress>
    {
        private readonly List<RunProgress> _reports = new();

        public void Report(RunProgress value)
        {
            lock (_reports) _reports.Add(value);
        }

        public List<string> Lines
        {
            get { lock (_reports) return _reports.SelectMany(r => r.LogLines).ToList(); }
        }

        public List<FileTransfer> Files
        {
            get { lock (_reports) return _reports.SelectMany(r => r.Files).ToList(); }
        }

        public List<RunProgress> All
        {
            get { lock (_reports) return [.. _reports]; }
        }
    }

    /// <summary>An rclone found ready at a fake executable.</summary>
    protected async Task<RcloneCli> Ready()
    {
        var rclone = Rclone();
        Assert.True((await rclone.DetectAsync(Executable(), Token)).IsReady);
        return rclone;
    }

    /// <summary>The process started by the run (the only one).</summary>
    protected FakeRcloneProcess Process => Assert.Single(_runner.Started);

    /// <summary>Waits until <paramref name="condition"/> holds: the run goes on in the background (fails after 10 s).</summary>
    protected static async Task WaitUntil(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }

    /// <summary>The <paramref name="number"/>th launch of rclone (from 1), once started.</summary>
    protected async Task<FakeRcloneProcess> Launch(int number)
    {
        await WaitUntil(() => _runner.Started.Count >= number);
        return _runner.Started[number - 1];
    }

    /// <summary>The log line of a command started, as the run reports it (at <see cref="Now"/>).</summary>
    protected static string CommandLogLine(IEnumerable<string> arguments) =>
        $"2026/12/10 14:05:30 NOTICE: {RcloneCommandLine.Format(arguments)}";
}
