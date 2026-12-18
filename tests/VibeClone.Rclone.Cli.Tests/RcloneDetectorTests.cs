using System.ComponentModel;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

// "rclone version" is replaced by a fake; the executable files are created in a temporary folder.
public sealed class RcloneDetectorTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));
    private readonly string _exe;
    private readonly List<string> _ran = new();

    public RcloneDetectorTests()
    {
        Directory.CreateDirectory(_folder);
        _exe = Path.Combine(_folder, RcloneLocator.ExecutableName);
        File.WriteAllText(_exe, "");
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Detector whose "rclone version" returns the given result (or throws), searching the given PATH only (none by default).</summary>
    private RcloneDetector Detector(Func<ProcessOutput> runVersion, string? pathVariable = null)
    {
        return new RcloneDetector((path, _) =>
        {
            _ran.Add(path);
            return Task.FromResult(runVersion());
        }, () => pathVariable);
    }

    private static Func<ProcessOutput> Outputs(string output, int exitCode = 0) => () => new ProcessOutput(exitCode, output);

    [Fact]
    public async Task RecentVersion_Ready()
    {
        var info = await Detector(Outputs("rclone v1.68.2\n- os/type: windows")).DetectAsync(_exe, TestContext.Current.CancellationToken);

        Assert.Equal(new RcloneInfo(RcloneState.Ready, _exe, IsConfigured: true, new Version(1, 68, 2)), info);
        Assert.True(info.IsReady);
        Assert.Equal([_exe], _ran);
    }

    [Fact]
    public async Task MinimumVersion_Ready()
    {
        var info = await Detector(Outputs("rclone v1.66.0")).DetectAsync(_exe, TestContext.Current.CancellationToken);

        Assert.Equal(RcloneState.Ready, info.State);
    }

    [Fact]
    public async Task OlderVersion_TooOld()
    {
        var info = await Detector(Outputs("rclone v1.65.2")).DetectAsync(_exe, TestContext.Current.CancellationToken);

        Assert.Equal(RcloneState.TooOld, info.State);
        Assert.Equal(new Version(1, 65, 2), info.Version);
        Assert.Equal(RcloneDetector.MinimumVersion, info.RequiredVersion);
        Assert.False(info.IsReady);
    }

    [Fact]
    public async Task FoundInPath_NotConfigured()
    {
        var info = await Detector(Outputs("rclone v1.68.2"), pathVariable: _folder).DetectAsync("", TestContext.Current.CancellationToken);

        Assert.Equal(RcloneState.Ready, info.State);
        Assert.Equal(_exe, info.Path);
        Assert.False(info.IsConfigured);
    }

    [Fact]
    public async Task NothingFound_NotFoundWithoutRunning()
    {
        var info = await Detector(Outputs("rclone v1.68.2")).DetectAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(new RcloneInfo(RcloneState.NotFound), info);
        Assert.Empty(_ran);
    }

    [Fact]
    public async Task ConfiguredFileMissing_NotFoundWithPath()
    {
        var missing = Path.Combine(_folder, "absent.exe");

        var info = await Detector(Outputs("rclone v1.68.2"), pathVariable: _folder).DetectAsync(missing, TestContext.Current.CancellationToken);

        Assert.Equal(new RcloneInfo(RcloneState.NotFound, missing, IsConfigured: true), info);
        Assert.Empty(_ran);
    }

    [Fact]
    public async Task ConfiguredFolder_NotFound()
    {
        var info = await Detector(Outputs("rclone v1.68.2")).DetectAsync(_folder, TestContext.Current.CancellationToken);

        Assert.Equal(RcloneState.NotFound, info.State);
    }

    [Fact]
    public async Task NonZeroExitCode_Unusable()
    {
        var info = await Detector(Outputs("rclone v1.68.2", exitCode: 3)).DetectAsync(_exe, TestContext.Current.CancellationToken);

        Assert.Equal(RcloneState.Unusable, info.State);
        Assert.Equal(RcloneFailure.ExitCode, info.Failure);
        Assert.Equal("3", info.Detail);
    }

    [Fact]
    public async Task OtherProgram_UnrecognizedOutputWithFirstLine()
    {
        var info = await Detector(Outputs("\n  Usage: tool [options]  \nmore")).DetectAsync(_exe, TestContext.Current.CancellationToken);

        Assert.Equal(RcloneFailure.UnrecognizedOutput, info.Failure);
        Assert.Equal("Usage: tool [options]", info.Detail);
    }

    [Fact]
    public async Task EmptyOutput_UnrecognizedWithoutDetail()
    {
        var info = await Detector(Outputs("")).DetectAsync(_exe, TestContext.Current.CancellationToken);

        Assert.Equal(RcloneFailure.UnrecognizedOutput, info.Failure);
        Assert.Null(info.Detail);
    }

    [Fact]
    public async Task StartFails_Unusable()
    {
        var info = await Detector(() => throw new Win32Exception(193, "Application Win32 non valide")).DetectAsync(_exe, TestContext.Current.CancellationToken);

        Assert.Equal(RcloneState.Unusable, info.State);
        Assert.Equal(RcloneFailure.StartFailed, info.Failure);
        Assert.Equal("Application Win32 non valide", info.Detail);
        Assert.Equal(_exe, info.Path);
    }

    [Fact]
    public async Task Timeout_Unusable()
    {
        var info = await Detector(() => throw new TimeoutException()).DetectAsync(_exe, TestContext.Current.CancellationToken);

        Assert.Equal(RcloneFailure.Timeout, info.Failure);
    }

    [Fact]
    public async Task UnexpectedException_Propagates()
    {
        await Assert.ThrowsAsync<NotSupportedException>(() => Detector(() => throw new NotSupportedException()).DetectAsync(_exe, TestContext.Current.CancellationToken));
    }

    // ------------------------------------------------------------------ Real process

    [Fact]
    public async Task RunVersion_NotAnExecutable_Throws()
    {
        File.WriteAllText(_exe, "ceci n'est pas un programme");

        await Assert.ThrowsAsync<Win32Exception>(() => RcloneDetector.RunVersionAsync(_exe, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Detect_NotAnExecutable_Unusable()
    {
        File.WriteAllText(_exe, "ceci n'est pas un programme");

        var info = await new RcloneDetector().DetectAsync(_exe, TestContext.Current.CancellationToken);

        Assert.Equal(RcloneState.Unusable, info.State);
        Assert.Equal(RcloneFailure.StartFailed, info.Failure);
    }

    [Fact]
    public async Task RunVersion_RealProgram_ReturnsExitCodeAndOutput()
    {
        if (!OperatingSystem.IsWindows()) return;
        // "where.exe version" looks for a file named "version": not found → exit code 1, nothing on standard output.
        var where = Path.Combine(Environment.SystemDirectory, "where.exe");

        var result = await RcloneDetector.RunVersionAsync(where, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(new ProcessOutput(1, ""), result);
    }
}
