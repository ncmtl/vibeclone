using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace VibeClone.Rclone.Cli;

/// <summary>Starts real processes (<see cref="RcloneProcess"/>).</summary>
public sealed class RcloneProcessRunner : IRcloneProcessRunner
{
    public static RcloneProcessRunner Instance { get; } = new();

    public IRcloneProcess Start(string executable, IReadOnlyList<string> arguments, Action<string> onOutput, Action<string> onError) =>
        RcloneProcess.Start(executable, arguments, onOutput, onError);
}

/// <summary>
/// An rclone command run as a real process without a window, its output read line by line (UTF-8).
/// </summary>
public sealed class RcloneProcess : IRcloneProcess
{
    private readonly Process _process;
    private readonly Lock _lock = new();
    private bool _ended;

    public Task<int> Exited { get; }

    private RcloneProcess(Process process, Action<string> onOutput, Action<string> onError)
    {
        _process = process;
        Exited = WaitAsync(onOutput, onError);
    }

    /// <summary>Starts the process (see <see cref="IRcloneProcessRunner.Start"/>).</summary>
    public static RcloneProcess Start(string executable, IReadOnlyList<string> arguments, Action<string> onOutput, Action<string> onError)
    {
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            // rclone writes UTF-8 (file names with accents)
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);

        var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The process did not start.");
        process.StandardInput.Close(); // rclone never waits for input
        return new RcloneProcess(process, onOutput, onError);
    }

    private async Task<int> WaitAsync(Action<string> onOutput, Action<string> onError)
    {
        var output = ReadLinesAsync(_process.StandardOutput, onOutput);
        var error = ReadLinesAsync(_process.StandardError, onError);
        await _process.WaitForExitAsync().ConfigureAwait(false);
        await Task.WhenAll(output, error).ConfigureAwait(false);
        lock (_lock)
        {
            _ended = true;
            var code = _process.ExitCode;
            _process.Dispose();
            return code;
        }
    }

    public void Kill()
    {
        lock (_lock)
        {
            if (_ended) return;
            try { _process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { } // ended meanwhile
        }
    }

    private static async Task ReadLinesAsync(StreamReader reader, Action<string> onLine)
    {
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
            onLine(line);
    }
}
