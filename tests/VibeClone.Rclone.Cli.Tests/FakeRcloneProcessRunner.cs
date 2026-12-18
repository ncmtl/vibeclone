namespace VibeClone.Rclone.Cli.Tests;

/// <summary>
/// Fake <see cref="IRcloneProcessRunner"/>: starts nothing, hands out <see cref="FakeRcloneProcess"/>es that the test
/// drives (lines written, exit code), and remembers what it was asked to start.
/// </summary>
public sealed class FakeRcloneProcessRunner : IRcloneProcessRunner
{
    private readonly List<FakeRcloneProcess> _started = new();

    /// <summary>Thrown by <see cref="Start"/> instead of starting (the executable cannot be run…).</summary>
    public Exception? StartError { get; set; }

    /// <summary>Called with each process as soon as it is started: what it writes and when it ends, if decided then.</summary>
    public Action<FakeRcloneProcess>? OnStart { get; set; }

    public IReadOnlyList<FakeRcloneProcess> Started
    {
        get { lock (_started) return _started.ToList(); }
    }

    public IRcloneProcess Start(string executable, IReadOnlyList<string> arguments, Action<string> onOutput, Action<string> onError)
    {
        if (StartError is { } error) throw error;
        var process = new FakeRcloneProcess(executable, arguments.ToList(), onOutput, onError);
        lock (_started) _started.Add(process);
        OnStart?.Invoke(process);
        return process;
    }
}

/// <summary>
/// A fake rclone process: writes the lines the test gives (<see cref="Output"/> on its standard output, <see cref="Log"/>
/// on its standard error, where rclone logs) and ends when it says
/// (<see cref="Exit"/>); killed, it ends at once with -1, like a real one.
/// </summary>
public sealed class FakeRcloneProcess : IRcloneProcess
{
    private readonly Action<string> _onOutput;
    private readonly Action<string> _onError;
    private readonly Lock _lock = new();
    private readonly TaskCompletionSource<int> _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FakeRcloneProcess(string executable, IReadOnlyList<string> arguments, Action<string> onOutput, Action<string> onError)
    {
        Executable = executable;
        Arguments = arguments;
        _onOutput = onOutput;
        _onError = onError;
    }

    public string Executable { get; }
    public IReadOnlyList<string> Arguments { get; }
    public Task<int> Exited => _exited.Task;
    public bool HasEnded => _exited.Task.IsCompleted;

    /// <summary>Ended by <see cref="Kill"/> (not when Kill came once it had ended).</summary>
    public bool IsKilled { get; private set; }

    /// <summary>Writes these lines on its standard output now (data: lsjson's JSON…). Not once ended.</summary>
    public void Output(params string[] lines)
    {
        ThrowIfEnded();
        foreach (var line in lines) _onOutput(line);
    }

    /// <summary>Writes these lines on its standard error now (rclone's log lines). Not once ended.</summary>
    public void Log(params string[] lines)
    {
        ThrowIfEnded();
        foreach (var line in lines) _onError(line);
    }

    /// <summary>Ends with this code. Not once ended.</summary>
    public void Exit(int code)
    {
        ThrowIfEnded();
        _exited.TrySetResult(code);
    }

    public void Kill()
    {
        lock (_lock)
        {
            if (HasEnded) return;
            IsKilled = true;
            _exited.TrySetResult(-1);
        }
    }

    private void ThrowIfEnded()
    {
        if (HasEnded) throw new InvalidOperationException("The fake process has already ended.");
    }
}
