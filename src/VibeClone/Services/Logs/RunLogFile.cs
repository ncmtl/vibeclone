using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace VibeClone.Services.Logs;

/// <summary>
/// The log file of one run: &lt;logs folder&gt;\&lt;job Id&gt;\&lt;yyyy-MM-dd_HH-mm-ss&gt;.log, holding the run's log as the
/// application shows it (commands, rclone's lines, outcome), written as it grows so a crash leaves what was done. The
/// job's Id names its folder: renaming the job keeps its logs together. Writing never fails the run: when the file
/// cannot be created or written, <see cref="Error"/> says why (returned once by <see cref="Write"/>) and nothing more
/// is written.
/// </summary>
public sealed class RunLogFile : IDisposable
{
    private StreamWriter? _writer;
    // Characters of the run's log already in the file.
    private int _written;
    // Error already returned by Write.
    private bool _errorReturned;

    private RunLogFile(string path) => Path = path;

    /// <summary>Path of the file.</summary>
    public string Path { get; }

    /// <summary>Why the file could not be created or written (null while it is fine).</summary>
    public string? Error { get; private set; }

    /// <summary>Folder holding the logs of a job.</summary>
    public static string JobFolder(string logsFolder, Guid jobId) => System.IO.Path.Combine(logsFolder, jobId.ToString());

    /// <summary>
    /// Creates the log file of a run started at <paramref name="startedAt"/> (folders created as needed; " (2)",
    /// " (3)"… added if a run of the job started in the same second already has one). Never throws: see <see cref="Error"/>.
    /// </summary>
    public static RunLogFile Create(string logsFolder, Guid jobId, DateTime startedAt)
    {
        var folder = JobFolder(logsFolder, jobId);
        var name = startedAt.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        var path = System.IO.Path.Combine(folder, name + ".log");
        try
        {
            Directory.CreateDirectory(folder);
            for (var n = 2; File.Exists(path); n++) path = System.IO.Path.Combine(folder, $"{name} ({n}).log");
            var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            return new RunLogFile(path) { _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new RunLogFile(path) { Error = ex.Message };
        }
    }

    /// <summary>
    /// Writes what the run's log holds beyond what is already in the file (the log only grows during a run), at once
    /// (the file can be read while the run goes). Returns <see cref="Error"/> the first time there is one (the file
    /// could not be created, or this write failed), so the caller says it once; null otherwise.
    /// </summary>
    public string? Write(string log) => Write(log.Length, start => log[start..]);

    /// <summary>
    /// <see cref="Write(string)"/> for a log held elsewhere: its <paramref name="length"/>, and
    /// <paramref name="textFrom"/> giving its end from a position (only what is not in the file yet is asked for).
    /// </summary>
    public string? Write(int length, Func<int, string> textFrom)
    {
        if (_writer is not null && length > _written)
        {
            try
            {
                _writer.Write(textFrom(_written));
                _writer.Flush();
                _written = length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Error = ex.Message;
                Close();
            }
        }
        if (Error is null || _errorReturned) return null;
        _errorReturned = true;
        return Error;
    }

    /// <summary>
    /// Reads a run's log file (even one still being written). Never throws: <see cref="RunLogRead.Missing"/> when the
    /// file no longer exists (deleted, moved, its folder too), <see cref="RunLogRead.Error"/> when it cannot be read.
    /// </summary>
    public static RunLogRead Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return new RunLogRead(reader.ReadToEnd(), null);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new RunLogRead(null, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new RunLogRead(null, ex.Message);
        }
    }

    public void Dispose() => Close();

    private void Close()
    {
        var writer = _writer;
        _writer = null;
        try
        {
            writer?.Dispose();
        }
        catch (IOException)
        {
            // Nothing more can be done for this file (disk full…): the run's log in the application keeps everything.
        }
    }
}

/// <summary>What <see cref="RunLogFile.Read"/> found: the file's text, or why there is none.</summary>
public sealed record RunLogRead(string? Text, string? Error)
{
    /// <summary>The file does not exist.</summary>
    public bool Missing => Text is null && Error is null;
}
