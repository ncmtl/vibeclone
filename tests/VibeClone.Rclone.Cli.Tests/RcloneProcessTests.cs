using System.Collections.Concurrent;
using System.Diagnostics;

namespace VibeClone.Rclone.Cli.Tests;

// Real processes: fake rclone batch files (FakeRcloneScripts).
public sealed class RcloneProcessTests : IDisposable
{
    private readonly FakeRcloneScripts _scripts = new();
    // Standard output and standard error
    private readonly ConcurrentQueue<string> _lines = new();
    private readonly ConcurrentQueue<string> _errors = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _scripts.Dispose();

    private RcloneProcess Start(string exe, params string[] arguments) => RcloneProcess.Start(exe, arguments, _lines.Enqueue, _errors.Enqueue);

    /// <summary>Waits until <paramref name="condition"/> holds (fails after 10 s).</summary>
    private static async Task WaitUntil(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "timed out");
            await Task.Delay(50, Token);
        }
    }

    [Fact]
    public async Task OutputAndErrorLines_Apart_ExitCode()
    {
        var process = Start(_scripts.Write("rclone", "echo sortie", "1>&2 echo erreur", "exit /b 3"));

        Assert.Equal(3, await process.Exited.WaitAsync(Token));
        Assert.Equal(["sortie"], _lines);
        Assert.Equal(["erreur"], _errors);
    }

    [Fact]
    public async Task StartedFromTheUiContext_LinesReadWithoutPostingBackToIt()
    {
        var uiContext = new RecordingSynchronizationContext();
        var script = _scripts.Write("rclone", "ping -n 2 127.0.0.1 >nul", "echo sortie", "1>&2 echo erreur", "exit /b 0");

        var exited = uiContext.Start(() => Start(script).Exited);

        Assert.Equal(0, await exited.WaitAsync(TimeSpan.FromSeconds(10), Token));
        Assert.Equal(["sortie"], _lines);
        Assert.Equal(["erreur"], _errors);
        Assert.Equal(0, uiContext.Posts);
    }

    [Fact]
    public async Task OneArgumentPerItem_SpacesKept()
    {
        var process = Start(_scripts.Write("rclone", "echo [%~1] [%~2]"), @"C:\Mes documents", "nas:docs");

        await process.Exited.WaitAsync(Token);

        Assert.Equal([@"[C:\Mes documents] [nas:docs]"], _lines);
    }

    [Fact]
    public async Task Kill_EndsItAtOnce()
    {
        // Writes a line, then waits about 30 s
        var process = Start(_scripts.Write("rclone", "echo en cours", "ping -n 30 127.0.0.1 >nul"));
        await WaitUntil(() => !_lines.IsEmpty);
        var watch = Stopwatch.StartNew();

        process.Kill();

        await process.Exited.WaitAsync(Token);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed}");
        Assert.Equal(["en cours"], _lines);
    }

    [Fact]
    public async Task Ended_KillDoesNothing()
    {
        var process = Start(_scripts.Write("rclone", "exit /b 0"));
        await process.Exited.WaitAsync(Token);

        process.Kill();

        Assert.Equal(0, await process.Exited);
    }

    [Fact]
    public void NotAnExecutable_Throws()
    {
        var path = Path.Combine(_scripts.Folder, "rclone.txt");
        File.WriteAllText(path, "pas un programme");

        Assert.Throws<System.ComponentModel.Win32Exception>(() => Start(path));
    }

    [Fact]
    public async Task Runner_StartsARealProcess()
    {
        var process = RcloneProcessRunner.Instance.Start(_scripts.Write("rclone", "exit /b 0"), [], _lines.Enqueue, _errors.Enqueue);

        Assert.IsType<RcloneProcess>(process);
        await process.Exited.WaitAsync(Token);
    }
}
